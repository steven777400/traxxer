using Traxxer2.Core.Tracking;

namespace Traxxer2.Controls
{
    /// <summary>
    /// Shows the current elevation and recent trend arrow in large outlined style over the elevation graph while in
    /// track-up compass mode (see <see cref="CompassElevationDrawable"/>). Lay it over <see cref="ElevationGraphView"/>
    /// in the same grid cell and set <see cref="VisualElement.Opacity"/> so the graph shows through.
    /// </summary>
    public sealed class CompassElevationView : GraphicsView
    {
        public static readonly BindableProperty ElevationTextProperty = BindableProperty.Create(
            nameof(ElevationText), typeof(string), typeof(CompassElevationView), string.Empty,
            propertyChanged: OnContentChanged);

        public static readonly BindableProperty TrendProperty = BindableProperty.Create(
            nameof(Trend), typeof(ElevationTrend), typeof(CompassElevationView), ElevationTrend.None,
            propertyChanged: OnContentChanged);

        readonly CompassElevationDrawable _drawable = new();

        public CompassElevationView()
        {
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
        }

        /// <summary>The formatted current elevation to draw, e.g. "380 ft"; empty to draw nothing.</summary>
        public string ElevationText
        {
            get => (string)GetValue(ElevationTextProperty);
            set => SetValue(ElevationTextProperty, value);
        }

        /// <summary>The recent elevation trend shown beside the elevation.</summary>
        public ElevationTrend Trend
        {
            get => (ElevationTrend)GetValue(TrendProperty);
            set => SetValue(TrendProperty, value);
        }

        static void OnContentChanged(BindableObject bindable, object oldValue, object newValue) =>
            ((CompassElevationView)bindable).Refresh();

        void OnRequestedThemeChanged(object? sender, AppThemeChangedEventArgs e) => Refresh();

        void Refresh()
        {
            var text = ElevationText ?? string.Empty;

            _drawable.ElevationText = text;
            _drawable.Trend = Trend;
            _drawable.IsDark = Application.Current?.RequestedTheme == AppTheme.Dark;

            SemanticProperties.SetDescription(this, Describe(text, Trend));

            Invalidate();
        }

        static string Describe(string elevationText, ElevationTrend trend)
        {
            if (string.IsNullOrEmpty(elevationText))
                return string.Empty;

            return trend switch
            {
                ElevationTrend.Up => $"Current elevation {elevationText}, rising.",
                ElevationTrend.Down => $"Current elevation {elevationText}, falling.",
                ElevationTrend.Steady => $"Current elevation {elevationText}, steady.",
                _ => $"Current elevation {elevationText}.",
            };
        }
    }
}
