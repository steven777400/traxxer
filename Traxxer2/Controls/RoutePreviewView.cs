using Traxxer2.Core.Tracking;

namespace Traxxer2.Controls
{
    /// <summary>
    /// A small, theme-aware thumbnail of a walk's route (see <see cref="RoutePreviewDrawable"/>). Bind
    /// <see cref="Route"/> to the <see cref="RoutePreview"/> to draw; with none, the thumbnail stays empty.
    /// </summary>
    public sealed class RoutePreviewView : GraphicsView
    {
        const double DefaultSize = 64;

        public static readonly BindableProperty RouteProperty = BindableProperty.Create(
            nameof(Route), typeof(RoutePreview), typeof(RoutePreviewView), null,
            propertyChanged: OnRouteChanged);

        readonly RoutePreviewDrawable _drawable = new();

        public RoutePreviewView()
        {
            WidthRequest = DefaultSize;
            HeightRequest = DefaultSize;
            Drawable = _drawable;

            // A GraphicsView consumes touches on Android, which would stop the tap reaching the row this thumbnail sits in.
            InputTransparent = true;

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

        /// <summary>The route to draw; nothing is drawn while it is null.</summary>
        public RoutePreview? Route
        {
            get => (RoutePreview?)GetValue(RouteProperty);
            set => SetValue(RouteProperty, value);
        }

        static void OnRouteChanged(BindableObject bindable, object oldValue, object newValue) =>
            ((RoutePreviewView)bindable).Refresh();

        void OnRequestedThemeChanged(object? sender, AppThemeChangedEventArgs e) => Refresh();

        void Refresh()
        {
            _drawable.Route = Route;
            _drawable.IsDark = Application.Current?.RequestedTheme == AppTheme.Dark;

            Invalidate();
        }
    }
}
