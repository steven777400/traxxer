using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Traxxer2.Core.Abstractions;
using Traxxer2.Core.Menu;

namespace Traxxer2.Core.ViewModels;

/// <summary>
/// View model for the hamburger menu: whether the drawer is open, the action entries it lists (e.g. settings and about),
/// the saved-walk history list shown below them, and what happens when one is chosen. Opening the drawer starts loading
/// the history, and opening a walk from it closes the drawer. Knows nothing about MAUI controls; navigation goes through
/// <see cref="INavigationService"/>. Must be used from the UI thread.
/// </summary>
public sealed partial class MenuViewModel : ObservableObject
{
    readonly INavigationService _navigation;

    bool _isNavigating;

    [ObservableProperty]
    bool _isOpen;

    public MenuViewModel(INavigationService navigation, IReadOnlyList<AppMenuItem> items, HistoryViewModel history)
    {
        ArgumentNullException.ThrowIfNull(navigation);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(history);

        _navigation = navigation;
        Items = items;
        History = history;

        History.WalkOpened += (_, _) => IsOpen = false;
    }

    /// <summary>The action entries to list at the top of the drawer, in display order.</summary>
    public IReadOnlyList<AppMenuItem> Items { get; }

    /// <summary>The saved walks listed below the entries.</summary>
    public HistoryViewModel History { get; }

    // The history loads the first time the drawer opens (and retries after a failed load); LoadAsync reports its own
    // failures, so it is safe to start without awaiting. The map center is noted first, so places are listed nearest the
    // part of the map the user was looking at.
    partial void OnIsOpenChanged(bool value)
    {
        if (!value)
            return;

        History.RefreshMapCenter();
        _ = History.LoadAsync();
    }

    [RelayCommand]
    void Open() => IsOpen = true;

    [RelayCommand]
    void Close() => IsOpen = false;

    [RelayCommand]
    void Toggle() => IsOpen = !IsOpen;

    /// <summary>
    /// Closes the drawer and navigates to the entry's route. A selection made while a navigation is already in
    /// progress is ignored, so a double tap cannot push the same page twice (even for callers that do not check
    /// <c>CanExecute</c> first).
    /// </summary>
    [RelayCommand]
    async Task SelectAsync(AppMenuItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (_isNavigating)
            return;

        _isNavigating = true;
        try
        {
            IsOpen = false;
            await _navigation.NavigateToAsync(item.Route);
        }
        finally
        {
            _isNavigating = false;
        }
    }
}
