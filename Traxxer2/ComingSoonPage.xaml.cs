namespace Traxxer2
{
    /// <summary>
    /// Stand-in for menu entries whose feature is not built yet. The feature name arrives as the <c>title</c> query
    /// parameter (see <see cref="Core.Navigation.AppRoutes.ComingSoonFor"/>) and becomes the page title.
    /// </summary>
    [QueryProperty(nameof(Title), "title")]
    public partial class ComingSoonPage : ContentPage
    {
        public ComingSoonPage()
        {
            InitializeComponent();

            BindingContext = this;
        }
    }
}
