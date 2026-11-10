namespace Traxxer2.Controls
{
    /// <summary>
    /// Shows the speed in large outlined digits in the middle of the track-up compass (see
    /// <see cref="CompassSpeedDrawable"/>). Lay it over <see cref="CompassRingView"/> in the same cell; it is centred on
    /// the same map circle. Bind <see cref="SpeedText"/> to the whole-number speed; an empty text shows nothing. Set
    /// <see cref="VisualElement.Opacity"/> to let the map show through the digits.
    /// </summary>
    public sealed class CompassSpeedView : GraphicsView
    {
        public static readonly BindableProperty SpeedTextProperty = BindableProperty.Create(
            nameof(SpeedText), typeof(string), typeof(CompassSpeedView), string.Empty,
            propertyChanged: (bindable, _, _) => ((CompassSpeedView)bindable).Refresh());

        readonly CompassSpeedDrawable _drawable = new();

        public CompassSpeedView()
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

        /// <summary>The speed to draw, e.g. "3"; empty to draw nothing.</summary>
        public string SpeedText
        {
            get => (string)GetValue(SpeedTextProperty);
            set => SetValue(SpeedTextProperty, value);
        }

        void OnRequestedThemeChanged(object? sender, AppThemeChangedEventArgs e) => Refresh();

        void Refresh()
        {
            _drawable.SpeedText = SpeedText ?? string.Empty;
            _drawable.IsDark = Application.Current?.RequestedTheme == AppTheme.Dark;
            Invalidate();
        }
    }
}
