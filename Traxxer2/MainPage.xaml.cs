using Traxxer2.Core.ViewModels;
using Traxxer2.Services;

namespace Traxxer2
{
    /// <summary>
    /// Thin view: all behavior lives in <see cref="MainViewModel"/> and <see cref="MenuViewModel"/>. The page only hands
    /// its map control to the map service and forwards lifecycle events.
    /// </summary>
    public partial class MainPage : ContentPage
    {
        readonly MainViewModel _viewModel;
        readonly MenuViewModel _menu;

        public MainPage(MainViewModel viewModel, MenuViewModel menu, MapsuiMapService mapService)
        {
            InitializeComponent();

            _viewModel = viewModel;
            _menu = menu;

            // The overlay has its own binding context, set before the page's so it never briefly sees MainViewModel.
            menuOverlay.BindingContext = menu;
            BindingContext = viewModel;

            mapService.Attach(mapControl.Map);

            #if ANDROID
                        // An Android view that handles no touch of its own lets them through to the map beneath, where a tap on
                        // the card would count as a tap outside it and close it.
                        mapPointCard.HandlerChanged += (_, _) =>
                        {
                            if (mapPointCard.Handler?.PlatformView is Android.Views.View cardView)
                            {
                                cardView.Touch -= OnMapPointCardTouch;
                                cardView.Touch += OnMapPointCardTouch;
                            }
                        };
            #endif

            #if !ANDROID
                        // On Android the walk keeps running in a foreground service after the UI closes, and ends only when the
                        // user taps Stop. Elsewhere, closing the page ends the walk so location updates are released.
                        Unloaded += (_, _) => _viewModel.OnUnloaded();
            #endif
        }

        #if ANDROID
        static void OnMapPointCardTouch(object? sender, Android.Views.View.TouchEventArgs e) => e.Handled = true;
        #endif

        protected override async void OnAppearing()
        {
            base.OnAppearing();

            await _viewModel.InitializeAsync();
        }

        void OnWalkTitleTapped(object? sender, TappedEventArgs e)
        {
            _viewModel.BeginRenameWalkCommand.Execute(null);
            Dispatcher.Dispatch(() =>
            {
                walkNameEntry.Focus();
                walkNameEntry.CursorPosition = 0;
                walkNameEntry.SelectionLength = walkNameEntry.Text?.Length ?? 0;
            });
        }

        async void OnWalkNameUnfocused(object? sender, EventArgs e) =>
            await _viewModel.CommitWalkNameCommand.ExecuteAsync(null);

        /// <summary>Lets the back button dismiss an open menu, then a shown saved walk, before it leaves the page.</summary>
        protected override bool OnBackButtonPressed()
        {
            if (_menu.IsOpen)
            {
                _menu.CloseCommand.Execute(null);
                return true;
            }

            if (_viewModel.IsViewingWalk)
            {
                _viewModel.CloseWalkCommand.Execute(null);
                return true;
            }

            return base.OnBackButtonPressed();
        }
    }
}
