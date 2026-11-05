using Mapsui;
using Mapsui.Layers;
using Mapsui.Nts;
using Mapsui.Projections;
using Mapsui.Tiling;
using Traxxer2.Core.Abstractions;
using Coordinate = NetTopologySuite.Geometries.Coordinate;
using LineString = NetTopologySuite.Geometries.LineString;
using MapColor = Mapsui.Styles.Color;
using MapsuiMap = Mapsui.Map;
using Pen = Mapsui.Styles.Pen;
using VectorStyle = Mapsui.Styles.VectorStyle;

namespace Traxxer2.Services;

/// <summary>
/// <see cref="IMapService"/> implemented with Mapsui. Every call is a no-op until <see cref="Attach"/> has been
/// given the page's map. Must be used from the UI thread.
/// </summary>
public sealed class MapsuiMapService : IMapService
{
    const double InitialMapResolution = 2;
    const double FitMarginFraction = 0.15;
    const double MinFitExtentMeters = 50;
    const double TrackLineWidth = 6;
    const double MinPanPixels = 0.1;
    const double ChangeTolerance = 1e-9;

    readonly MemoryLayer _trackLayer = new("Track")
    {
        Style = new VectorStyle { Line = new Pen(MapColor.FromArgb(255, 33, 150, 243), TrackLineWidth) },
    };

    MapsuiMap? _map;
    MyLocationLayer? _myLocationLayer;
    Location? _lastLocation;
    double? _heading;
    ViewState _lastView;
    bool _isMovingProgrammatically;

    public event EventHandler? UserMovedMap;

    public Location? Center
    {
        get
        {
            if (_map is null)
                return null;

            // Before the map has a size its viewport is still at 0,0, which would be a real but meaningless place.
            var viewport = _map.Navigator.Viewport;
            if (viewport.Width <= 0 || viewport.Height <= 0)
                return null;

            var (longitude, latitude) = SphericalMercator.ToLonLat(viewport.CenterX, viewport.CenterY);
            return double.IsFinite(latitude) && double.IsFinite(longitude) ? new Location(latitude, longitude) : null;
        }
    }

    /// <summary>
    /// Adds the base tiles and track layer to <paramref name="map"/> and starts driving it. When a different map
    /// replaces an earlier one (the page was recreated while a walk kept running), the last known position is shown
    /// and centered again; the track layer is shared, so the recorded track is already there.
    /// </summary>
    public void Attach(MapsuiMap map)
    {
        ArgumentNullException.ThrowIfNull(map);

        if (ReferenceEquals(_map, map))
            return;

        if (_map is not null)
            _map.Navigator.ViewportChanged -= OnViewportChanged;

        _map = map;
        _myLocationLayer = null;

        map.Layers.Add(OpenStreetMap.CreateTileLayer("Traxxer2"));
        map.Layers.Add(_trackLayer);

        // The map stays north-up: a two-finger twist must not rotate it.
        map.Navigator.RotationLock = true;

        _lastView = CaptureView(map);
        map.Navigator.ViewportChanged += OnViewportChanged;

        if (_lastLocation is { } location)
        {
            ShowMyLocation(location);
            CenterAndZoomTo(location);
        }
    }

    public void ShowMyLocation(Location location)
    {
        _lastLocation = location;

        if (_map is null)
            return;

        var point = ToMapPoint(location);

        if (_myLocationLayer is null)
        {
            _myLocationLayer = new MyLocationLayer(_map) { IsCentered = false };
            _map.Layers.Add(_myLocationLayer);
            ApplyHeading();
        }

        _myLocationLayer.UpdateMyLocation(point, false);
    }

    public void ShowHeading(double degrees)
    {
        _heading = degrees;
        ApplyHeading();
    }

    public void ClearHeading()
    {
        _heading = null;
        ApplyHeading();
    }

    /// <summary>Draws the location marker as the direction arrow when a heading is known, otherwise as the dot.</summary>
    void ApplyHeading()
    {
        if (_map is null || _myLocationLayer is null)
            return;

        _myLocationLayer.IsMoving = _heading is not null;
        // MyLocationLayer subtracts the rotation it is given, but Mapsui turns the map clockwise by its viewport
        // rotation, so pass the negated rotation to keep the arrow on the device heading on a rotated map.
        if (_heading is { } heading)
            _myLocationLayer.UpdateMyDirection(heading, -_map.Navigator.Viewport.Rotation, false);
    }

    public void CenterOn(Location location)
    {
        var point = ToMapPoint(location);
        MoveProgrammatically(navigator => navigator.CenterOn(point));
    }

    public void CenterAndZoomTo(Location location)
    {
        var point = ToMapPoint(location);
        MoveProgrammatically(navigator => navigator.CenterOnAndZoomTo(point, InitialMapResolution));
    }

    public void ZoomToFit(IReadOnlyList<Location> points)
    {
        ArgumentNullException.ThrowIfNull(points);

        if (points.Count == 0)
            return;

        var first = ToMapPoint(points[0]);
        double minX = first.X, maxX = first.X, minY = first.Y, maxY = first.Y;

        for (var i = 1; i < points.Count; i++)
        {
            var point = ToMapPoint(points[i]);
            minX = Math.Min(minX, point.X);
            maxX = Math.Max(maxX, point.X);
            minY = Math.Min(minY, point.Y);
            maxY = Math.Max(maxY, point.Y);
        }

        var width = maxX - minX;
        var height = maxY - minY;

        // Every point in (nearly) the same place: a box around them would zoom in as far as the map allows.
        if (Math.Max(width, height) < MinFitExtentMeters)
        {
            CenterAndZoomTo(points[0]);
            return;
        }

        var marginX = Math.Max(width, MinFitExtentMeters) * FitMarginFraction;
        var marginY = Math.Max(height, MinFitExtentMeters) * FitMarginFraction;
        var box = new MRect(minX - marginX, minY - marginY, maxX + marginX, maxY + marginY);

        MoveProgrammatically(navigator => navigator.ZoomToBox(box, MBoxFit.Fit, duration: 0));
    }

    public void SetTrack(IReadOnlyList<Location> points)
    {
        ArgumentNullException.ThrowIfNull(points);

        if (points.Count < 2)
        {
            ClearTrack();
            return;
        }

        var coordinates = new Coordinate[points.Count];
        for (var i = 0; i < coordinates.Length; i++)
        {
            var point = ToMapPoint(points[i]);
            coordinates[i] = new Coordinate(point.X, point.Y);
        }

        _trackLayer.Features = [new GeometryFeature(new LineString(coordinates))];
        _trackLayer.DataHasChanged();
    }

    public void ClearTrack()
    {
        _trackLayer.Features = [];
        _trackLayer.DataHasChanged();
    }

    // Mapsui turns the map clockwise by its viewport rotation, so the bearing that should end up at the top is the
    // negative of the rotation.
    public void SetRotation(double bearingDegrees) => RotateTo(((-bearingDegrees % 360) + 360) % 360);

    public void ResetRotation() => RotateTo(0);

    /// <summary>
    /// Rotates the map about its center, so a locked location stays centered. The "my location" arrow is redrawn
    /// against the new viewport rotation so it keeps pointing at the device heading. Twist gestures stay locked: the
    /// lock is only lifted for this call.
    /// </summary>
    void RotateTo(double rotation)
    {
        if (_map is null || Math.Abs(_map.Navigator.Viewport.Rotation - rotation) < ChangeTolerance)
            return;

        MoveProgrammatically(navigator =>
        {
            navigator.RotationLock = false;
            try
            {
                navigator.RotateTo(rotation, duration: 0);
            }
            finally
            {
                navigator.RotationLock = true;
            }
        });

        ApplyHeading();
    }

    /// <summary>
    /// Runs a navigator move made by this service. These must stay non-animated so the viewport change is raised
    /// inside the call, otherwise they would be mistaken for user pans.
    /// </summary>
    void MoveProgrammatically(Action<Navigator> move)
    {
        if (_map is null)
            return;

        _isMovingProgrammatically = true;
        try
        {
            move(_map.Navigator);
        }
        finally
        {
            _isMovingProgrammatically = false;
            _lastView = CaptureView(_map);
        }
    }

    void OnViewportChanged(object? sender, EventArgs e)
    {
        if (_map is null)
            return;

        var previous = _lastView;
        var current = CaptureView(_map);
        _lastView = current;

        if (_heading is not null)
            ApplyHeading();

        if (!_isMovingProgrammatically && IsUserPan(previous, current))
            UserMovedMap?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// A pan moves the center without changing zoom or rotation. Resizes (center unchanged) and pinch-zoom or
    /// rotation gestures (resolution or rotation changed) are not pans.
    /// </summary>
    static bool IsUserPan(ViewState previous, ViewState current)
    {
        var resolutionChanged = Math.Abs(current.Resolution - previous.Resolution) > previous.Resolution * ChangeTolerance;
        var rotationChanged = Math.Abs(current.Rotation - previous.Rotation) > ChangeTolerance;
        if (resolutionChanged || rotationChanged)
            return false;

        var minPan = MinPanPixels * current.Resolution;
        return Math.Abs(current.CenterX - previous.CenterX) > minPan
            || Math.Abs(current.CenterY - previous.CenterY) > minPan;
    }

    static ViewState CaptureView(MapsuiMap map)
    {
        var viewport = map.Navigator.Viewport;
        return new ViewState(viewport.CenterX, viewport.CenterY, viewport.Resolution, viewport.Rotation);
    }

    static MPoint ToMapPoint(Location location)
    {
        var (x, y) = SphericalMercator.FromLonLat(location.Longitude, location.Latitude);
        return new MPoint(x, y);
    }

    readonly record struct ViewState(double CenterX, double CenterY, double Resolution, double Rotation);
}
