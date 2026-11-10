using System.ComponentModel;
using Traxxer2.Core.Menu;
using Traxxer2.Core.ViewModels;

namespace Traxxer2.Controls
{
    /// <summary>
    /// The hamburger button and its slide-in drawer, drawn over the page. The drawer shows the action entries as icon
    /// buttons above the saved-walk history list. Set <see cref="BindableObject.BindingContext"/>
    /// to a <see cref="MenuViewModel"/>; the view model decides when the drawer is open and this control animates it.
    /// </summary>
    public partial class MenuOverlay : Grid
    {
        const double DrawerWidth = 320;
        const double ScrimOpacity = 0.4;
        const uint AnimationMilliseconds = 250;

        MenuViewModel? _viewModel;
        HistoryGroupHeader? _pendingScroll;
        bool _isLoaded;

        public MenuOverlay()
        {
            InitializeComponent();

            titleLabel.Text = AppInfo.Current.Name;
            drawer.WidthRequest = DrawerWidth;
            drawer.TranslationX = -DrawerWidth;

            Loaded += (_, _) =>
            {
                _isLoaded = true;
                Attach();
            };
            Unloaded += (_, _) =>
            {
                _isLoaded = false;
                Detach();
            };
        }

        protected override void OnBindingContextChanged()
        {
            base.OnBindingContextChanged();

            if (_isLoaded)
                Attach();
        }

        /// <summary>Starts following the view model, jumping straight to its current state without animating.</summary>
        void Attach()
        {
            Detach();

            _viewModel = BindingContext as MenuViewModel;
            if (_viewModel is null)
                return;

            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            _viewModel.History.ScrollToRequested += OnScrollToRequested;
            _ = SetOpenAsync(_viewModel.IsOpen, animate: false);
        }

        void Detach()
        {
            if (_viewModel is null)
                return;

            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _viewModel.History.ScrollToRequested -= OnScrollToRequested;
            _viewModel = null;
        }

        async void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MenuViewModel.IsOpen) && _viewModel is not null)
                await SetOpenAsync(_viewModel.IsOpen, animate: true);
        }

        void OnItemClicked(object? sender, EventArgs e)
        {
            if ((sender as BindableObject)?.BindingContext is AppMenuItem item)
                _viewModel?.SelectCommand.Execute(item);
        }

        void OnWalkTapped(object? sender, TappedEventArgs e)
        {
            if (e.Parameter is WalkHistoryRow row)
                _viewModel?.History.OpenWalkCommand.Execute(row);
        }

        void OnGroupTapped(object? sender, TappedEventArgs e)
        {
            if (e.Parameter is HistoryGroupHeader header)
                _viewModel?.History.ToggleGroupCommand.Execute(header);
        }

        // A day opened on the calendar page asks for its heading while the drawer is still hidden (the list cannot scroll
        // then), so remember it and scroll once the drawer is showing.
        void OnScrollToRequested(object? sender, HistoryGroupHeader header)
        {
            _pendingScroll = header;

            if (drawer.IsVisible)
                ScrollToPending();
        }

        // The list has just been made visible and refilled, so wait for it to lay out before scrolling.
        void ScrollToPending()
        {
            if (_pendingScroll is not { } header)
                return;

            _pendingScroll = null;
            Dispatcher.Dispatch(() => historyList.ScrollTo(header, position: ScrollToPosition.Start, animate: false));
        }

        async Task SetOpenAsync(bool isOpen, bool animate)
        {
            drawer.CancelAnimations();
            scrim.CancelAnimations();

            if (isOpen)
            {
                scrim.IsVisible = true;
                drawer.IsVisible = true;
                ScrollToPending();

                if (!animate)
                {
                    drawer.TranslationX = 0;
                    scrim.Opacity = ScrimOpacity;
                    return;
                }

                await Task.WhenAll(
                    drawer.TranslateToAsync(0, 0, AnimationMilliseconds, Easing.CubicOut),
                    scrim.FadeToAsync(ScrimOpacity, AnimationMilliseconds));
                return;
            }

            if (animate && drawer.IsVisible)
            {
                var cancelled = await Task.WhenAll(
                    drawer.TranslateToAsync(-DrawerWidth, 0, AnimationMilliseconds, Easing.CubicIn),
                    scrim.FadeToAsync(0, AnimationMilliseconds));

                // MAUI returns true when an animation was cancelled, i.e. the menu was reopened meanwhile; leave it showing.
                if (cancelled.Any(wasCancelled => wasCancelled))
                    return;
            }

            drawer.TranslationX = -DrawerWidth;
            scrim.Opacity = 0;
            drawer.IsVisible = false;
            scrim.IsVisible = false;
        }
    }
}
