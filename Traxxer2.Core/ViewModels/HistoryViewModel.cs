using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Abstractions;
using Traxxer2.Core.Formatting;
using Traxxer2.Core.History;
using Traxxer2.Core.Messaging;
using Traxxer2.Core.Naming;
using Traxxer2.Core.Persistence;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.ViewModels;

/// <summary>
/// View model for the history list shown in the menu drawer: the saved walks, newest first. The list is loaded once (and again after a failed
/// load) and from then on kept current by listening for newly saved walks, so a walk that cannot be read is reported
/// once per app run. Failures to read walks are reported through <see cref="IDialogService"/>. Opening a walk shows it on
/// the main page through <see cref="IWalkDetailPresenter"/> and then raises <see cref="WalkOpened"/>, so the host can
/// dismiss the list. The walks are shown through <see cref="Items"/>, grouped by date (year, month, day) or by location
/// (see <see cref="WalkLocationGrouper"/>, nearest the map center first), in collapsible sections. Must be used from the UI thread.
/// </summary>
public sealed partial class HistoryViewModel : ObservableObject, IDisposable
{
    readonly IWalkRepository _repository;
    readonly IWalkSavedSource _walkSaved;
    readonly IDialogService _dialogs;
    readonly IWalkDetailPresenter _presenter;
    readonly IWalkNamedSource? _walkNamed;
    readonly IMapService? _map;

    // Sections the user expanded or collapsed, by grouping and section key; others use their default state.
    readonly Dictionary<(HistoryGrouping Grouping, string Key), bool> _expanded = [];

    // Where the map was centered when last looked at; location sections are ordered by their distance from it.
    Location? _reference;

    // Walks saved while a load is running. The load's result may predate them, so they are merged in when it ends.
    readonly List<WalkListEntry> _savedDuringLoad = [];

    bool _isOpening;

    // Key of the day opened from the calendar ("yyyy-MM-dd"). While set, only that day's year, month and day start expanded.
    string? _dateFocus;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    bool _isLoaded;

    [ObservableProperty]
    bool _isLoading;

    /// <summary>How <see cref="Items"/> is organized; always starts as <see cref="HistoryGrouping.Date"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDateGrouping))]
    [NotifyPropertyChangedFor(nameof(IsLocationGrouping))]
    [NotifyPropertyChangedFor(nameof(IsCalendarGrouping))]
    [NotifyPropertyChangedFor(nameof(IsListGrouping))]
    HistoryGrouping _grouping = HistoryGrouping.Date;

    public HistoryViewModel(
        IWalkRepository repository,
        IWalkSavedSource walkSaved,
        IDialogService dialogs,
        IWalkDetailPresenter presenter,
        IWalkNamedSource? walkNamed = null,
        IMapService? map = null,
        TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(walkSaved);
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(presenter);

        _repository = repository;
        _walkSaved = walkSaved;
        _dialogs = dialogs;
        _presenter = presenter;
        _map = map;
        Calendar = new CalendarViewModel(() => Walks, timeProvider);

        Walks.CollectionChanged += (_, _) => OnPropertyChanged(nameof(IsEmpty));
        _walkSaved.WalkSaved += OnWalkSaved;

        // A renamed walk is stored again, so it updates its row just like a newly saved one.
        _walkNamed = walkNamed;
        if (_walkNamed is not null)
            _walkNamed.WalkNamed += OnWalkSaved;
    }

    /// <summary>Raised after a walk from the list has been shown on the main page.</summary>
    public event EventHandler? WalkOpened;

    /// <summary>Raised after a day was opened from the calendar, with its heading in <see cref="Items"/>, so the host can scroll to it.</summary>
    public event EventHandler<HistoryGroupHeader>? ScrollToRequested;

    /// <summary>The monthly calendar shown for <see cref="HistoryGrouping.Calendar"/>.</summary>
    public CalendarViewModel Calendar { get; }

    /// <summary>The saved walks, newest first.</summary>
    public ObservableCollection<WalkHistoryRow> Walks { get; } = [];

    /// <summary>
    /// What the list shows: section headings and the walks inside expanded sections, in display order. Expanding or
    /// collapsing a section inserts or removes only its contents, so the list keeps its scroll position.
    /// </summary>
    public ObservableCollection<HistoryListItem> Items { get; } = [];

    public bool IsDateGrouping => Grouping == HistoryGrouping.Date;

    public bool IsLocationGrouping => Grouping == HistoryGrouping.Location;

    public bool IsCalendarGrouping => Grouping == HistoryGrouping.Calendar;

    /// <summary>True when the walks are shown as a list (by date or location) rather than as a calendar.</summary>
    public bool IsListGrouping => Grouping != HistoryGrouping.Calendar;

    /// <summary>True once the walks have loaded and there are none, so the list can invite the user to record one.</summary>
    public bool IsEmpty => IsLoaded && Walks.Count == 0;

    /// <summary>
    /// Loads the saved walks. Safe to call repeatedly (e.g. every time the drawer opens): it does nothing once a load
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

    // LoadAsync is started without being awaited (when the drawer opens), so a failing dialog must not escape and crash the app.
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
    /// Notes where the map is centered now; location sections are ordered by their distance from it. Call when the list
    /// is about to be shown (the map cannot move while the list covers it).
    /// </summary>
    public void RefreshMapCenter()
    {
        _reference = _map?.Center;

        if (Grouping == HistoryGrouping.Location)
            RebuildItems();
    }

    [RelayCommand]
    void SetGrouping(HistoryGrouping grouping)
    {
        if (grouping == Grouping)
            return;

        Grouping = grouping;
        _dateFocus = null;

        if (grouping == HistoryGrouping.Location)
            _reference = _map?.Center;
        else if (grouping == HistoryGrouping.Calendar)
            Calendar.ShowCurrentMonth();

        RebuildItems();
    }

    /// <summary>
    /// Shows a calendar day in the date list: switches to <see cref="HistoryGrouping.Date"/> with only that day's year,
    /// month and day expanded, then raises <see cref="ScrollToRequested"/>. Days without walks are ignored.
    /// </summary>
    [RelayCommand]
    void OpenDay(CalendarDayCell day)
    {
        ArgumentNullException.ThrowIfNull(day);

        if (!day.HasWalks)
            return;

        foreach (var key in _expanded.Keys.Where(key => key.Grouping == HistoryGrouping.Date).ToList())
            _expanded.Remove(key);

        _dateFocus = day.Date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        Grouping = HistoryGrouping.Date;
        RebuildItems();

        var header = Items.OfType<HistoryGroupHeader>().FirstOrDefault(item => item.Key == _dateFocus);
        if (header is not null)
            ScrollToRequested?.Invoke(this, header);
    }

    /// <summary>Expands or collapses a section, inserting or removing only the items inside it.</summary>
    [RelayCommand]
    void ToggleGroup(HistoryGroupHeader header)
    {
        ArgumentNullException.ThrowIfNull(header);

        var index = Items.IndexOf(header);
        if (index < 0)
            return;

        var expand = !header.IsExpanded;
        _expanded[(Grouping, header.Key)] = expand;
        header.IsExpanded = expand;

        if (!expand)
        {
            while (index + 1 < Items.Count && Items[index + 1].Level > header.Level)
                Items.RemoveAt(index + 1);
            return;
        }

        // Build the list as it should now look, and copy across what lies inside this section.
        var target = BuildItems();
        var start = target.FindIndex(item => item is HistoryGroupHeader other && other.Level == header.Level && other.Key == header.Key);
        if (start < 0)
            return;

        var insertAt = index + 1;
        for (var i = start + 1; i < target.Count && target[i].Level > header.Level; i++)
            Items.Insert(insertAt++, target[i]);
    }

    /// <summary>
    /// Shows a walk on the main page
    /// opened, so a double tap cannot open the walk twice. The user is told instead (and the list stays open) when a walk
    /// is being recorded or the saved walk cannot be read.
    /// </summary>
    [RelayCommand]
    async Task OpenWalkAsync(WalkHistoryRow row)
    {
        ArgumentNullException.ThrowIfNull(row);

        if (_isOpening)
            return;

        _isOpening = true;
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

            _presenter.ShowWalk(walk);
            WalkOpened?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            _isOpening = false;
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

        RebuildItems();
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

        RebuildItems();
    }

    /// <summary>Replaces <see cref="Items"/> with the sections for the current grouping.</summary>
    void RebuildItems()
    {
        var items = BuildItems();

        Items.Clear();
        foreach (var item in items)
            Items.Add(item);

        if (Grouping == HistoryGrouping.Calendar)
            Calendar.Refresh();
    }

    /// <summary>The visible items for the current grouping: every heading whose parents are expanded, and the walks of expanded sections.</summary>
    List<HistoryListItem> BuildItems() => Grouping switch
    {
        HistoryGrouping.Location => BuildLocationItems(),
        HistoryGrouping.Calendar => [],
        _ => BuildDateItems(),
    };

    List<HistoryListItem> BuildDateItems()
    {
        var items = new List<HistoryListItem>();
        var years = WalkDateGrouper.Group(Walks);
        if (years.Count == 0)
            return items;

        // The newest walk's year and month start expanded, with that month's days; everything else starts collapsed.
        var newest = years[0].Months[0];

        foreach (var year in years)
        {
            var yearHeader = Header(
                year.Year.ToString("D4", System.Globalization.CultureInfo.InvariantCulture),
                WalkHistoryFormatter.FormatYear(year.Year),
                year.Walks.ToArray(),
                level: 0,
                defaultExpanded: year.Year == newest.Year,
                suffix: null);
            items.Add(yearHeader);
            if (!yearHeader.IsExpanded)
                continue;

            foreach (var month in year.Months)
            {
                var isNewestMonth = month.Year == newest.Year && month.Month == newest.Month;
                var monthHeader = Header(
                    $"{yearHeader.Key}-{month.Month:D2}",
                    WalkHistoryFormatter.FormatMonth(month.Year, month.Month),
                    month.Walks.ToArray(),
                    level: 1,
                    defaultExpanded: isNewestMonth,
                    suffix: null);
                items.Add(monthHeader);
                if (!monthHeader.IsExpanded)
                    continue;

                foreach (var day in month.Days)
                {
                    var dayHeader = Header(
                        $"{monthHeader.Key}-{day.Day:D2}",
                        WalkHistoryFormatter.FormatDay(day.Year, day.Month, day.Day),
                        day.Walks,
                        level: 2,
                        defaultExpanded: isNewestMonth,
                        suffix: null);
                    items.Add(dayHeader);
                    if (dayHeader.IsExpanded)
                        items.AddRange(day.Walks.Select(row => new HistoryWalkItem(row, 3)));
                }
            }
        }

        return items;
    }

    List<HistoryListItem> BuildLocationItems()
    {
        var items = new List<HistoryListItem>();
        var groups = WalkLocationGrouper.Group(Walks, _reference);

        for (var i = 0; i < groups.Count; i++)
        {
            var group = groups[i];
            var header = Header(
                group.Key,
                group.Title,
                group.Walks,
                level: 0,
                defaultExpanded: i == 0,
                suffix: group.DistanceMeters is { } meters ? WalkHistoryFormatter.FormatDistanceAway(meters) : null);
            items.Add(header);
            if (header.IsExpanded)
                items.AddRange(group.Walks.Select(row => new HistoryWalkItem(row, 1)));
        }

        return items;
    }

    HistoryGroupHeader Header(
        string key, string title, IReadOnlyList<WalkHistoryRow> walks, int level, bool defaultExpanded, string? suffix)
    {
        var summary = WalkHistoryFormatter.FormatGroupSummary(walks.Count, walks.Sum(row => row.DistanceMeters));
        if (suffix is not null)
            summary += $" · {suffix}";

        if (Grouping == HistoryGrouping.Date && _dateFocus is { } focus)
            defaultExpanded = focus == key || focus.StartsWith(key + "-", StringComparison.Ordinal);

        var isExpanded = _expanded.TryGetValue((Grouping, key), out var stored) ? stored : defaultExpanded;
        return new HistoryGroupHeader(key, title, summary, level, isExpanded);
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
