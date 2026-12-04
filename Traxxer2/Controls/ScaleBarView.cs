using Traxxer2.Core.Mapping;

namespace Traxxer2.Controls
{
    /// <summary>
    /// A theme-aware map distance legend (see <see cref="ScaleBarDrawable"/>). Lay it over the bottom-left of the map
    /// and bind <see cref="ScaleBar"/> to the current <see cref="MapScaleBar"/>. Ignores touch input so map gestures
    /// pass straight through.
    /// </summary>
    public sealed class ScaleBarView : GraphicsView
    {
        const double DefaultWidth = 160;
        const double DefaultHeight = 36;

        public static readonly BindableProperty ScaleBarProperty = BindableProperty.Create(
            nameof(ScaleBar), typeof(MapScaleBar), typeof(ScaleBarView), MapScaleBar.Empty,
            propertyChanged: (bindable, _, _) => ((ScaleBarView)bindable).Refresh());

        readonly ScaleBarDrawable _drawable = new();

        public ScaleBarView()
        {
            WidthRequest = DefaultWidth;
            HeightRequest = DefaultHeight;
            Drawable = _drawable;
            InputTransparent = true;
            BackgroundColor = Colors.Transparent;

            Loaded += (_, _) =>
            {
                if (Application.Current is { } app)
                {
                    app.RequestedThemeChanged -= OnRequestedThemeChanged;
                    app.RequestedThemeChanged += OnRequestedThemeChanged;
                }

                Refresh();
            };
            Unloaded += (_, _) =>
            {
                if (Application.Current is { } app)
                    app.RequestedThemeChanged -= OnRequestedThemeChanged;
            };

            Refresh();
        }

        /// <summary>The scale bar to draw; nothing is drawn when empty.</summary>
        public MapScaleBar ScaleBar
        {
            get => (MapScaleBar)GetValue(ScaleBarProperty);
            set => SetValue(ScaleBarProperty, value);
        }

        void OnRequestedThemeChanged(object? sender, AppThemeChangedEventArgs e) => Refresh();

        void Refresh()
        {
            // A binding through a null source can hand over null despite the property's type.
            var scaleBar = ScaleBar ?? MapScaleBar.Empty;
            _drawable.ScaleBar = scaleBar;
            _drawable.IsDark = Application.Current?.RequestedTheme == AppTheme.Dark;

            SemanticProperties.SetDescription(this, scaleBar.HasData ? $"Map scale: {scaleBar.Label}" : string.Empty);

            Invalidate();
        }
    }
}
