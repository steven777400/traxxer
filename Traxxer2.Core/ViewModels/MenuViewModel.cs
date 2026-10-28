using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Traxxer2.Core.Abstractions;
using Traxxer2.Core.Menu;

namespace Traxxer2.Core.ViewModels;

/// <summary>
/// View model for the hamburger menu: whether the drawer is open, the entries it lists, and what happens when one is
/// chosen. Knows nothing about MAUI controls; navigation goes through <see cref="INavigationService"/>.
/// Must be used from the UI thread.
/// </summary>
public sealed partial class MenuViewModel : ObservableObject
{
    readonly INavigationService _navigation;

    bool _isNavigating;

    [ObservableProperty]
    bool _isOpen;

    public MenuViewModel(INavigationService navigation, IReadOnlyList<AppMenuItem> items)
    {
        ArgumentNullException.ThrowIfNull(navigation);
        ArgumentNullException.ThrowIfNull(items);

        _navigation = navigation;
        Items = items;
    }

    /// <summary>The entries to list, in display order.</summary>
    public IReadOnlyList<AppMenuItem> Items { get; }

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
