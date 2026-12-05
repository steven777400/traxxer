using Traxxer2.Core.Tracking;

namespace Traxxer2.Controls
{
    /// <summary>
    /// A theme-aware elevation graph (see <see cref="ElevationDrawable"/>). Bind <see cref="Profile"/> to the elevation to
    /// plot and the three text properties to the already formatted elevations; the control only adds the "Min", "Max" and
    /// "Now" captions. Leave <see cref="CurrentText"/> empty to leave out the current elevation, as for a finished walk.
    /// </summary>
    public sealed class ElevationGraphView : GraphicsView
    {
        const double DefaultHeight = 120;

        public static readonly BindableProperty ProfileProperty = BindableProperty.Create(
            nameof(Profile), typeof(ElevationProfile), typeof(ElevationGraphView), ElevationProfile.Empty,
            propertyChanged: OnContentChanged);

        public static readonly BindableProperty MinTextProperty = BindableProperty.Create(
            nameof(MinText), typeof(string), typeof(ElevationGraphView), string.Empty,
            propertyChanged: OnContentChanged);

        public static readonly BindableProperty MaxTextProperty = BindableProperty.Create(
            nameof(MaxText), typeof(string), typeof(ElevationGraphView), string.Empty,
            propertyChanged: OnContentChanged);

        public static readonly BindableProperty CurrentTextProperty = BindableProperty.Create(
            nameof(CurrentText), typeof(string), typeof(ElevationGraphView), string.Empty,
            propertyChanged: OnContentChanged);

        public static readonly BindableProperty ShowCurrentLabelProperty = BindableProperty.Create(
            nameof(ShowCurrentLabel), typeof(bool), typeof(ElevationGraphView), true,
            propertyChanged: OnContentChanged);

        public static readonly BindableProperty PlaceholderTextProperty = BindableProperty.Create(
            nameof(PlaceholderText), typeof(string), typeof(ElevationGraphView), string.Empty,
            propertyChanged: OnContentChanged);

        readonly ElevationDrawable _drawable = new();

        public ElevationGraphView()
        {
            HeightRequest = DefaultHeight;
            Drawable = _drawable;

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

        /// <summary>The elevation to plot; the graph shows <see cref="PlaceholderText"/> instead while it has no data.</summary>
        public ElevationProfile Profile
        {
            get => (ElevationProfile)GetValue(ProfileProperty);
            set => SetValue(ProfileProperty, value);
        }

        /// <summary>The lowest elevation, e.g. "305 ft".</summary>
        public string MinText
        {
            get => (string)GetValue(MinTextProperty);
            set => SetValue(MinTextProperty, value);
        }

        /// <summary>The highest elevation, e.g. "412 ft".</summary>
        public string MaxText
        {
            get => (string)GetValue(MaxTextProperty);
            set => SetValue(MaxTextProperty, value);
        }

        /// <summary>The elevation right now, e.g. "380 ft". Not shown when empty.</summary>
        public string CurrentText
        {
            get => (string)GetValue(CurrentTextProperty);
            set => SetValue(CurrentTextProperty, value);
        }

        /// <summary>When false, hides the small "Now" pill (for example while compass mode shows the large elevation overlay).</summary>
        public bool ShowCurrentLabel
        {
            get => (bool)GetValue(ShowCurrentLabelProperty);
            set => SetValue(ShowCurrentLabelProperty, value);
        }

        /// <summary>Shown in place of the graph while there is no elevation data.</summary>
        public string PlaceholderText
        {
            get => (string)GetValue(PlaceholderTextProperty);
            set => SetValue(PlaceholderTextProperty, value);
        }

        static void OnContentChanged(BindableObject bindable, object oldValue, object newValue) =>
            ((ElevationGraphView)bindable).Refresh();

        void OnRequestedThemeChanged(object? sender, AppThemeChangedEventArgs e) => Refresh();

        void Refresh()
        {
            // A binding through a null source (e.g. no walk is shown) can hand over null despite the property's type.
            var profile = Profile ?? ElevationProfile.Empty;
            var hasData = profile.HasData;
            var current = CurrentText;

            _drawable.Profile = profile;
            _drawable.MinLabel = hasData ? $"Min {MinText}" : string.Empty;
            _drawable.MaxLabel = hasData ? $"Max {MaxText}" : string.Empty;
            _drawable.CurrentLabel = hasData && ShowCurrentLabel && !string.IsNullOrEmpty(current) ? $"Now {current}" : null;
            _drawable.PlaceholderText = PlaceholderText;
            _drawable.IsDark = Application.Current?.RequestedTheme == AppTheme.Dark;

            SemanticProperties.SetDescription(this, Describe(hasData, current));

            Invalidate();
        }

        string Describe(bool hasData, string current)
        {
            if (!hasData)
                return string.IsNullOrEmpty(PlaceholderText) ? "Elevation graph, no data." : $"Elevation graph. {PlaceholderText}";

            var description = $"Elevation graph from start to {(string.IsNullOrEmpty(current) ? "end" : "now")}. Lowest {MinText}, highest {MaxText}";

            return string.IsNullOrEmpty(current) ? description + "." : description + $", current {current}.";
        }
    }
}
