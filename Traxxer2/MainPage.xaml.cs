using Mapsui.Tiling;

namespace Traxxer2
{
    public partial class MainPage : ContentPage
    {
        public MainPage()
        {
            InitializeComponent();

            mapControl.Map.Layers.Add(OpenStreetMap.CreateTileLayer("Traxxer2"));
        }
    }
}
