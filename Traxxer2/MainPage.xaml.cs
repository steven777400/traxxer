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
        Window? _attachedWindow;

        public MainPage(MainViewModel viewModel, MenuViewModel menu, MapsuiMapService mapService)
        {
            InitializeComponent();

            _viewModel = viewModel;
            _menu = menu;

            // The overlay has its own binding context, set before the page's so it never briefly sees MainViewModel.
            menuOverlay.BindingContext = menu;
            BindingContext = viewModel;

            mapService.Attach(mapControl.Map);

           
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

            // Hiding walkNameEntry after a hardware-keyboard rename (or starting outside touch mode) leaves focus on
            // Shell's full-screen ViewPager2 RecyclerView, whose default focus highlight tints the whole app.
            Loaded += (_, _) => DisableShellAncestorFocusHighlight();
        }

        void DisableShellAncestorFocusHighlight()
        {
            if (Handler?.PlatformView is not Android.Views.View pageView)
                return;

            Android.Views.View? focusedAncestor = null;
            for (var parent = pageView.Parent; parent is Android.Views.View ancestor; parent = ancestor.Parent)
            {
                ancestor.DefaultFocusHighlightEnabled = false;
                if (ancestor.IsFocused)
                    focusedAncestor = ancestor;
            }

            if (focusedAncestor is not null)
            {
                focusedAncestor.ClearFocus();
                focusedAncestor.Invalidate();
            }
        }


        static void OnMapPointCardTouch(object? sender, Android.Views.View.TouchEventArgs e) => e.Handled = true;
        

        protected override async void OnAppearing()
        {
            base.OnAppearing();

            AttachWindowLifecycle();
            await _viewModel.OnPageVisibleAsync();
        }

        protected override void OnDisappearing()
        {
            base.OnDisappearing();

            DetachWindowLifecycle();
            _viewModel.OnPageHidden();
        }

        void AttachWindowLifecycle()
        {
            if (ReferenceEquals(_attachedWindow, Window))
                return;

            DetachWindowLifecycle();

            if (Window is not { } window)
                return;

            _attachedWindow = window;
            window.Resumed += OnWindowResumed;
            window.Stopped += OnWindowStopped;
        }

        void DetachWindowLifecycle()
        {
            if (_attachedWindow is null)
                return;

            _attachedWindow.Resumed -= OnWindowResumed;
            _attachedWindow.Stopped -= OnWindowStopped;
            _attachedWindow = null;
        }

        async void OnWindowResumed(object? sender, EventArgs e) =>
            await _viewModel.OnPageVisibleAsync();

        void OnWindowStopped(object? sender, EventArgs e) =>
            _viewModel.OnPageHidden();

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
