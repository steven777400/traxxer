using Traxxer2.Core.ViewModels;
using Traxxer2.Services;

namespace Traxxer2
{
    /// <summary>
    /// Thin view: all behavior lives in <see cref="MainViewModel"/>. The page only hands its map control to the
    /// map service and forwards lifecycle events.
    /// </summary>
    public partial class MainPage : ContentPage
    {
        readonly MainViewModel _viewModel;

        public MainPage(MainViewModel viewModel, MapsuiMapService mapService)
        {
            InitializeComponent();

            _viewModel = viewModel;
            BindingContext = viewModel;

            mapService.Attach(mapControl.Map);

            #if !ANDROID
                        // On Android the walk keeps running in a foreground service after the UI closes, and ends only when the
                        // user taps Stop. Elsewhere, closing the page ends the walk so location updates are released.
                        Unloaded += (_, _) => _viewModel.OnUnloaded();
            #endif
        }

        protected override async void OnAppearing()
        {
            base.OnAppearing();

            await _viewModel.InitializeAsync();
        }
    }
}
