using Traxxer2.Core.ViewModels;

namespace Traxxer2
{
    /// <summary>
    /// Thin view: all behavior lives in <see cref="AboutPageViewModel"/>.
    /// </summary>
    public partial class AboutPage : ContentPage
    {
        public AboutPage(AboutPageViewModel viewModel)
        {
            InitializeComponent();

            BindingContext = viewModel;
        }
    }
}
