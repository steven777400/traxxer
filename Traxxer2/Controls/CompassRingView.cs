namespace Traxxer2.Controls
{
    /// <summary>
    /// The track-up compass display (see <see cref="CompassRingDrawable"/>). Lay it over the map; it hides everything
    /// outside the map circle. Bind <see cref="Bearing"/> to the direction of travel.
    /// </summary>
    public sealed class CompassRingView : GraphicsView
    {
        public static readonly BindableProperty BearingProperty = BindableProperty.Create(
            nameof(Bearing), typeof(double), typeof(CompassRingView), 0d,
            propertyChanged: (bindable, _, _) => ((CompassRingView)bindable).Refresh());

        readonly CompassRingDrawable _drawable = new();

        public CompassRingView()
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

        /// <summary>The direction of travel, degrees clockwise from north; this compass point is drawn at the top.</summary>
        public double Bearing
        {
            get => (double)GetValue(BearingProperty);
            set => SetValue(BearingProperty, value);
        }

        void OnRequestedThemeChanged(object? sender, AppThemeChangedEventArgs e) => Refresh();

        void Refresh()
        {
            _drawable.Bearing = Bearing;
            _drawable.IsDark = Application.Current?.RequestedTheme == AppTheme.Dark;
            Invalidate();
        }
    }
}
