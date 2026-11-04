using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Traxxer2.Core.Abstractions;
using Traxxer2.Core.Messaging;
using Traxxer2.Core.Naming;
using Traxxer2.Core.Navigation;
using Traxxer2.Core.Persistence;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.ViewModels;

/// <summary>
/// View model for the history page: the saved walks, newest first. The list is loaded once (and again after a failed
/// load) and from then on kept current by listening for newly saved walks, so a walk that cannot be read is reported
/// once per app run. Failures to read walks are reported through <see cref="IDialogService"/>. Opening a walk goes back
/// to the main page and shows it there through <see cref="IWalkDetailPresenter"/>. Must be used from the UI thread.
/// </summary>
public sealed partial class HistoryViewModel : ObservableObject, IDisposable
{
    readonly IWalkRepository _repository;
    readonly IWalkSavedSource _walkSaved;
    readonly IDialogService _dialogs;
    readonly INavigationService _navigation;
    readonly IWalkDetailPresenter _presenter;
    readonly IWalkNamedSource? _walkNamed;

    // Walks saved while a load is running. The load's result may predate them, so they are merged in when it ends.
    readonly List<WalkListEntry> _savedDuringLoad = [];

    bool _isNavigating;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    bool _isLoaded;

    [ObservableProperty]
    bool _isLoading;

    public HistoryViewModel(
        IWalkRepository repository,
        IWalkSavedSource walkSaved,
        IDialogService dialogs,
        INavigationService navigation,
        IWalkDetailPresenter presenter,
        IWalkNamedSource? walkNamed = null)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(walkSaved);
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(navigation);
        ArgumentNullException.ThrowIfNull(presenter);

        _repository = repository;
        _walkSaved = walkSaved;
        _dialogs = dialogs;
        _navigation = navigation;
        _presenter = presenter;

        Walks.CollectionChanged += (_, _) => OnPropertyChanged(nameof(IsEmpty));
        _walkSaved.WalkSaved += OnWalkSaved;

        // A renamed walk is stored again, so it updates its row just like a newly saved one.
        _walkNamed = walkNamed;
        if (_walkNamed is not null)
            _walkNamed.WalkNamed += OnWalkSaved;
    }

    /// <summary>The saved walks, newest first.</summary>
    public ObservableCollection<WalkHistoryRow> Walks { get; } = [];

    /// <summary>True once the walks have loaded and there are none, so the page can invite the user to record one.</summary>
    public bool IsEmpty => IsLoaded && Walks.Count == 0;

    /// <summary>
    /// Loads the saved walks. Safe to call repeatedly (e.g. every time the page appears): it does nothing once a load
    /// has succeeded or while one is running, and retries if the previous attempt failed.
    /// </summary>
    public async Task LoadAsync()
    {
        if (IsLoaded || IsLoading)
            return;

        IsLoading = true;
        _savedDuringLoad.Clear();

        UserMessage? message = null;
        try
        {
            var result = await _repository.ListAsync();

            Replace(result.Walks.Concat(_savedDuringLoad));
            IsLoaded = true;

            if (result.UnreadableCount > 0)
                message = HistoryMessages.UnreadableWalks(result.UnreadableCount);
        }
        catch (Exception)
        {
            message = HistoryMessages.LoadFailed;
        }
        finally
        {
            _savedDuringLoad.Clear();
            IsLoading = false;
        }

        // Shown only after loading has ended: the alert waits for the user, and walks saved meanwhile must not be buffered.
        if (message is not null)
            await TryShowAlertAsync(message);
    }

    // LoadAsync runs from an async void page event, so a failing dialog must not escape and crash the app.
    async Task TryShowAlertAsync(UserMessage message)
    {
        try
        {
            await _dialogs.ShowAlertAsync(message.Title, message.Body);
        }
        catch (Exception)
        {
            // Nothing more can be reported to the user.
        }
    }

    /// <summary>
    /// Shows a walk on the main page. Ignored while a navigation is already in progress, so a double tap cannot open the
    /// walk twice. The user is told instead (and stays here) when a walk is being recorded or the saved walk cannot be
    /// read.
    /// </summary>
    [RelayCommand]
    async Task OpenWalkAsync(WalkHistoryRow row)
    {
        ArgumentNullException.ThrowIfNull(row);

        if (_isNavigating)
            return;

        _isNavigating = true;
        try
        {
            if (!_presenter.CanShowWalk)
            {
                await TryShowAlertAsync(HistoryMessages.WalkInProgress);
                return;
            }

            var walk = await TryLoadWalkAsync(row.Id);
            if (walk is null)
            {
                await TryShowAlertAsync(HistoryMessages.WalkUnavailable);
                return;
            }

            // Leave first, so the main page is back on screen (and its map sized) when the walk is shown on it.
            await _navigation.NavigateToAsync(AppRoutes.Back);
            _presenter.ShowWalk(walk);
        }
        finally
        {
            _isNavigating = false;
        }
    }

    async Task<WalkSummary?> TryLoadWalkAsync(Guid id)
    {
        try
        {
            return await _repository.GetAsync(id);
        }
        catch (Exception)
        {
            return null;
        }
    }

    void OnWalkSaved(object? sender, WalkSummary walk)
    {
        var entry = WalkListEntry.From(walk);

        if (IsLoading)
            _savedDuringLoad.Add(entry);
        else if (IsLoaded)
            Upsert(entry);

        // Otherwise nothing has loaded yet, and the walk will be found on disk when it does.
    }

    /// <summary>Replaces the list with <paramref name="walks"/>; when an id appears more than once the last one wins.</summary>
    void Replace(IEnumerable<WalkListEntry> walks)
    {
        var rows = walks
            .GroupBy(walk => walk.Id)
            .Select(group => WalkHistoryRow.From(group.Last()))
            .OrderByDescending(row => row.StartedAt)
            .ThenBy(row => row.Id)
            .ToList();

        Walks.Clear();
        foreach (var row in rows)
            Walks.Add(row);
    }

    /// <summary>Adds the walk at its newest-first position, replacing any row already showing the same walk.</summary>
    void Upsert(WalkListEntry entry)
    {
        var row = WalkHistoryRow.From(entry);

        for (var i = 0; i < Walks.Count; i++)
        {
            if (Walks[i].Id == row.Id)
            {
                Walks.RemoveAt(i);
                break;
            }
        }

        var index = 0;
        while (index < Walks.Count && CompareNewestFirst(Walks[index], row) < 0)
            index++;

        Walks.Insert(index, row);
    }

    static int CompareNewestFirst(WalkHistoryRow a, WalkHistoryRow b)
    {
        var byDate = b.StartedAt.CompareTo(a.StartedAt);
        return byDate != 0 ? byDate : a.Id.CompareTo(b.Id);
    }

    public void Dispose()
    {
        _walkSaved.WalkSaved -= OnWalkSaved;
        if (_walkNamed is not null)
            _walkNamed.WalkNamed -= OnWalkSaved;
    }
}
