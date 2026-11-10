using Traxxer2.Core.ViewModels;

namespace Traxxer2
{
    /// <summary>
    /// Thin view: all behavior lives in <see cref="CalendarPageViewModel"/>. The page only starts it when it appears and
    /// forwards taps on a calendar day.
    /// </summary>
    public partial class CalendarPage : ContentPage
    {
        readonly CalendarPageViewModel _viewModel;

        public CalendarPage(CalendarPageViewModel viewModel)
        {
            InitializeComponent();

            _viewModel = viewModel;
            BindingContext = viewModel;
        }

        protected override async void OnAppearing()
        {
            base.OnAppearing();

            await _viewModel.InitializeAsync();
        }

        void OnCalendarDayTapped(object? sender, TappedEventArgs e)
        {
            if (e.Parameter is CalendarDayCell day)
                _viewModel.OpenDayCommand.Execute(day);
        }
    }
}
