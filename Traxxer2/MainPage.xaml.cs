using System.Diagnostics;
using Mapsui;
using Mapsui.Layers;
using Mapsui.Nts;
using Mapsui.Projections;
using Mapsui.Tiling;
using Coordinate = NetTopologySuite.Geometries.Coordinate;
using LineString = NetTopologySuite.Geometries.LineString;
using MapColor = Mapsui.Styles.Color;
using Pen = Mapsui.Styles.Pen;
using VectorStyle = Mapsui.Styles.VectorStyle;

namespace Traxxer2
{
    public partial class MainPage : ContentPage
    {
        const double InitialMapResolution = 2;
        const double TrackLineWidth = 6;
        const double MaxAccuracyMeters = 25;
        const double MinMovementMeters = 3;
        const double MetersPerMile = 1609.344;
        const double MinMovementMiles = MinMovementMeters / MetersPerMile;
        static readonly TimeSpan ConfirmedLocationTimeout = TimeSpan.FromSeconds(20);
        static readonly TimeSpan ConfirmedLocationAttemptTimeout = TimeSpan.FromSeconds(5);
        static readonly TimeSpan ConfirmedLocationRetryDelay = TimeSpan.FromMilliseconds(500);

        static readonly Color StartButtonColor = Color.FromArgb("#2E7D32");
        static readonly Color StopButtonColor = Colors.Firebrick;

        readonly List<MPoint> _routePoints = [];
        readonly MemoryLayer _trackLayer = new("Track")
        {
            Style = new VectorStyle { Line = new Pen(MapColor.FromArgb(255, 33, 150, 243), TrackLineWidth) },
        };

        MyLocationLayer? _myLocationLayer;
        bool _isLocationInitialized;
        bool _isTracking;
        MPoint? _currentPoint;
        double _totalMiles;
        Location? _lastAcceptedLocation;
        IDispatcherTimer? _uiTimer;
        readonly Stopwatch _stopwatch = new();

        public MainPage()
        {
            InitializeComponent();

            mapControl.Map.Layers.Add(OpenStreetMap.CreateTileLayer("Traxxer2"));
            mapControl.Map.Layers.Add(_trackLayer);

            Unloaded += (_, _) =>
            {
                if (_isTracking)
                    StopTracking();
            };
        }

        protected override async void OnAppearing()
        {
            base.OnAppearing();

            if (_isLocationInitialized)
                return;

            await InitializeLocationAsync();
        }

        async Task InitializeLocationAsync()
        {
            try
            {
                var status = await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>();
                if (status != PermissionStatus.Granted)
                    status = await Permissions.RequestAsync<Permissions.LocationWhenInUse>();

                if (status != PermissionStatus.Granted)
                {
                    await DisplayAlertAsync("Location needed", "Location permission is required to track your walk.", "OK");
                    return;
                }

                var location = await GetCurrentLocationAsync();
                if (location is null)
                {
                    await DisplayAlertAsync("Location unavailable", "Your current location could not be determined.", "OK");
                    return;
                }

                var center = ToMapPoint(location);

                _myLocationLayer = new MyLocationLayer(mapControl.Map);
                _myLocationLayer.IsCentered = false;
                mapControl.Map.Layers.Add(_myLocationLayer);
                _myLocationLayer.UpdateMyLocation(center, false);

                mapControl.Map.Navigator.CenterOnAndZoomTo(center, InitialMapResolution);

                _currentPoint = center;
                _isLocationInitialized = true;
                startStopButton.IsEnabled = true;
                recenterButton.IsEnabled = true;
            }
            catch (FeatureNotSupportedException)
            {
                await DisplayAlertAsync("Location not supported", "This device does not support location services.", "OK");
            }
            catch (FeatureNotEnabledException)
            {
                await DisplayAlertAsync("Location is off", "Turn on location services and reopen the app.", "OK");
            }
            catch (PermissionException)
            {
                await DisplayAlertAsync("Location needed", "Location permission is required to track your walk.", "OK");
            }
        }

        static async Task<Location?> GetCurrentLocationAsync()
        {
            var location = await Geolocation.Default.GetLocationAsync(
                new GeolocationRequest(GeolocationAccuracy.Best, TimeSpan.FromSeconds(10)));

            return location ?? await Geolocation.Default.GetLastKnownLocationAsync();
        }

        static async Task<Location?> GetConfirmedLocationAsync()
        {
            var deadline = DateTime.UtcNow + ConfirmedLocationTimeout;

            while (DateTime.UtcNow < deadline)
            {
                var location = await Geolocation.Default.GetLocationAsync(
                    new GeolocationRequest(GeolocationAccuracy.Best, ConfirmedLocationAttemptTimeout));

                if (location is not null && (location.Accuracy is not { } accuracy || accuracy <= MaxAccuracyMeters))
                    return location;

                await Task.Delay(ConfirmedLocationRetryDelay);
            }

            return null;
        }

        static MPoint ToMapPoint(Location location)
        {
            var (x, y) = SphericalMercator.FromLonLat(location.Longitude, location.Latitude);
            return new MPoint(x, y);
        }

        void CenterMapOn(MPoint point) => mapControl.Map.Navigator.CenterOn(point);

        async void OnRecenterClicked(object? sender, EventArgs e)
        {
            recenterButton.IsEnabled = false;
            try
            {
                if (_isTracking && _currentPoint is { } trackedPoint)
                {
                    CenterMapOn(trackedPoint);
                    return;
                }

                var location = await GetCurrentLocationAsync();
                if (location is null)
                    return;

                var point = ToMapPoint(location);
                _currentPoint = point;
                _myLocationLayer?.UpdateMyLocation(point, false);
                CenterMapOn(point);
            }
            catch (Exception ex) when (ex is FeatureNotSupportedException or FeatureNotEnabledException or PermissionException)
            {
                var message = ex switch
                {
                    FeatureNotSupportedException => "This device does not support location services.",
                    FeatureNotEnabledException => "Turn on location services and try again.",
                    _ => "Location permission is required to find your position.",
                };
                await DisplayAlertAsync("Location unavailable", message, "OK");
            }
            finally
            {
                recenterButton.IsEnabled = true;
            }
        }

        void ResetTrack()
        {
            _routePoints.Clear();
            _trackLayer.Features = [];
            _trackLayer.DataHasChanged();
        }

        void UpdateTrackLine()
        {
            if (_routePoints.Count < 2)
                return;

            var line = new LineString(_routePoints.Select(p => new Coordinate(p.X, p.Y)).ToArray());
            _trackLayer.Features = [new GeometryFeature(line)];
            _trackLayer.DataHasChanged();
        }

        async void OnStartStopClicked(object? sender, EventArgs e)
        {
            startStopButton.IsEnabled = false;
            try
            {
                if (_isTracking)
                    StopTracking();
                else
                    await StartTrackingAsync();
            }
            catch (Exception ex) when (ex is FeatureNotSupportedException or FeatureNotEnabledException or PermissionException)
            {
                StopTracking();

                var message = ex switch
                {
                    FeatureNotSupportedException => "This device does not support location services.",
                    FeatureNotEnabledException => "Turn on location services and try again.",
                    _ => "Location permission is required to track your walk.",
                };
                await DisplayAlertAsync("Tracking failed", message, "OK");
            }
            finally
            {
                startStopButton.IsEnabled = true;
            }
        }

        async Task StartTrackingAsync()
        {
            startStopButton.Text = "Locating...";

            var startLocation = await GetConfirmedLocationAsync();
            if (startLocation is null)
            {
                startStopButton.Text = "Start";
                await DisplayAlertAsync("Waiting for GPS", "An accurate location could not be confirmed. Move to an open area and try again.", "OK");
                return;
            }

            var startPoint = ToMapPoint(startLocation);
            _currentPoint = startPoint;
            _myLocationLayer?.UpdateMyLocation(startPoint, false);
            CenterMapOn(startPoint);

            ResetTrack();
            _totalMiles = 0;
            _lastAcceptedLocation = null;
            _stopwatch.Reset();
            UpdateStatsLabels();

            Geolocation.Default.LocationChanged += OnLocationChanged;
            Geolocation.Default.ListeningFailed += OnListeningFailed;

            var request = new GeolocationListeningRequest(GeolocationAccuracy.Best, TimeSpan.FromSeconds(1));
            var started = await Geolocation.Default.StartListeningForegroundAsync(request);
            if (!started)
            {
                Geolocation.Default.LocationChanged -= OnLocationChanged;
                Geolocation.Default.ListeningFailed -= OnListeningFailed;
                startStopButton.Text = "Start";
                await DisplayAlertAsync("Tracking failed", "Location updates could not be started.", "OK");
                return;
            }

            _isTracking = true;
            DeviceDisplay.Current.KeepScreenOn = true;

            _lastAcceptedLocation = startLocation;
            _routePoints.Add(startPoint);

            _stopwatch.Start();
            _uiTimer ??= CreateUiTimer();
            _uiTimer.Start();

            startStopButton.Text = "Stop";
            startStopButton.BackgroundColor = StopButtonColor;
        }

        IDispatcherTimer CreateUiTimer()
        {
            var timer = Dispatcher.CreateTimer();
            timer.Interval = TimeSpan.FromSeconds(1);
            timer.Tick += (_, _) => UpdateStatsLabels();
            return timer;
        }

        void UpdateStatsLabels()
        {
            timeLabel.Text = _stopwatch.Elapsed.ToString(@"hh\:mm\:ss");
            distanceLabel.Text = $"{_totalMiles:0.00} mi";
        }

        void OnLocationChanged(object? sender, GeolocationLocationChangedEventArgs e)
        {
            var location = e.Location;
            MainThread.BeginInvokeOnMainThread(() => HandleLocation(location));
        }

        void HandleLocation(Location location)
        {
            if (!_isTracking)
                return;

            if (location.Accuracy is { } accuracy && accuracy > MaxAccuracyMeters)
                return;

            var point = ToMapPoint(location);
            _currentPoint = point;
            _myLocationLayer?.UpdateMyLocation(point, false);

            if (_lastAcceptedLocation is null)
            {
                _lastAcceptedLocation = location;
                _routePoints.Add(point);
                return;
            }

            var segmentMiles = Location.CalculateDistance(_lastAcceptedLocation, location, DistanceUnits.Miles);
            if (segmentMiles < MinMovementMiles)
                return;

            _totalMiles += segmentMiles;
            _lastAcceptedLocation = location;
            _routePoints.Add(point);

            UpdateTrackLine();
            UpdateStatsLabels();
        }

        void OnListeningFailed(object? sender, GeolocationListeningFailedEventArgs e)
        {
            var error = e.Error;
            MainThread.BeginInvokeOnMainThread(async () =>
            {
                if (!_isTracking)
                    return;

                StopTracking();
                await DisplayAlertAsync("Tracking stopped", $"Location updates failed: {error}.", "OK");
            });
        }

        void StopTracking()
        {
            Geolocation.Default.LocationChanged -= OnLocationChanged;
            Geolocation.Default.ListeningFailed -= OnListeningFailed;

            if (Geolocation.Default.IsListeningForeground)
                Geolocation.Default.StopListeningForeground();

            _isTracking = false;
            _stopwatch.Stop();
            _uiTimer?.Stop();
            DeviceDisplay.Current.KeepScreenOn = false;

            UpdateStatsLabels();
            startStopButton.Text = "Start";
            startStopButton.BackgroundColor = StartButtonColor;
        }
    }
}
