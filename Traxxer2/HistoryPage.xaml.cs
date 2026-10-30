using Traxxer2.Core.ViewModels;

namespace Traxxer2
{
    /// <summary>
    /// Thin view over <see cref="HistoryViewModel"/>: it asks the view model to load when the page appears and
    /// forwards row taps. The list keeps itself current, so nothing is reloaded on later appearances.
    /// </summary>
    public partial class HistoryPage : ContentPage
    {
        readonly HistoryViewModel _viewModel;

        public HistoryPage(HistoryViewModel viewModel)
        {
            InitializeComponent();

            _viewModel = viewModel;
            BindingContext = viewModel;
        }

        protected override async void OnAppearing()
        {
            base.OnAppearing();

            await _viewModel.LoadAsync();
        }

        void OnWalkTapped(object? sender, TappedEventArgs e)
        {
            if (e.Parameter is WalkHistoryRow row)
                _viewModel.OpenWalkCommand.Execute(row);
        }
    }
}
