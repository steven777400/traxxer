using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Traxxer2.Core.Abstractions;
using Traxxer2.Core.Navigation;

namespace Traxxer2.Core.ViewModels;

/// <summary>
/// View model for the full-page walk calendar, opened from the menu. It shows the same <see cref="CalendarViewModel"/> the
/// history keeps current. Tapping a day with walks goes back to the main page and opens the menu on the date list showing
/// only that day. Knows nothing about MAUI controls; navigation goes through <see cref="INavigationService"/>.
/// Must be used from the UI thread.
/// </summary>
public sealed partial class CalendarPageViewModel : ObservableObject
{
    readonly INavigationService _navigation;
    readonly MenuViewModel _menu;

    bool _isNavigating;

    public CalendarPageViewModel(INavigationService navigation, HistoryViewModel history, MenuViewModel menu)
    {
        ArgumentNullException.ThrowIfNull(navigation);
        ArgumentNullException.ThrowIfNull(history);
        ArgumentNullException.ThrowIfNull(menu);

        _navigation = navigation;
        _menu = menu;
        History = history;
    }

    /// <summary>The saved walks the calendar summarizes.</summary>
    public HistoryViewModel History { get; }

    /// <summary>The monthly calendar to show.</summary>
    public CalendarViewModel Calendar => History.Calendar;

    /// <summary>
    /// Shows the current month and makes sure the walks are loaded (the menu may never have been opened). Call each time
    /// the page appears; loading does nothing once it has succeeded, and the calendar updates itself when the walks arrive.
    /// </summary>
    public async Task InitializeAsync()
    {
        Calendar.ShowCurrentMonth();

        await History.LoadAsync();
    }

    /// <summary>Closes the page, returning to the page it was opened from.</summary>
    [RelayCommand]
    async Task CloseAsync() => await _navigation.NavigateToAsync(AppRoutes.Back);

    /// <summary>
    /// Shows a day's walks: focuses the date list on that day, goes back to the main page, then opens the menu so the list
    /// slides in over the map. Days without walks are ignored, as is a tap made while this one is still being handled, so
    /// a double tap cannot navigate back twice.
    /// </summary>
    [RelayCommand]
    async Task OpenDayAsync(CalendarDayCell day)
    {
        ArgumentNullException.ThrowIfNull(day);

        if (!day.HasWalks || _isNavigating)
            return;

        _isNavigating = true;
        try
        {
            History.OpenDayCommand.Execute(day);

            await _navigation.NavigateToAsync(AppRoutes.Back);

            _menu.OpenCommand.Execute(null);
        }
        finally
        {
            _isNavigating = false;
        }
    }
}
