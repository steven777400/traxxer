using BruTile.Cache;
using Mapsui;
using Mapsui.Extensions;
using Mapsui.Layers;
using Mapsui.Manipulations;
using Mapsui.Nts;
using Mapsui.Projections;
using Mapsui.Tiling;
using Mapsui.Tiling.Layers;
using Traxxer2.Core.Abstractions;
using Traxxer2.Core.Mapping;
using Traxxer2.Core.Tracking;
using Coordinate = NetTopologySuite.Geometries.Coordinate;
using ImageStyle = Mapsui.Styles.ImageStyle;
using RelativeOffset = Mapsui.Styles.RelativeOffset;
using LineString = NetTopologySuite.Geometries.LineString;
using MapColor = Mapsui.Styles.Color;
using MapsuiMap = Mapsui.Map;
using Pen = Mapsui.Styles.Pen;
using PenStyle = Mapsui.Styles.PenStyle;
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
    const double GapLineWidth = 4;
    const double ReturnRouteLineWidth = 6;
    const double ReturnRouteOutlineWidth = 10;
    const double MinPanPixels = 0.1;
    const double ChangeTolerance = 1e-9;
    const double ScaleChangeTolerance = 1e-4;

    // What inverted OpenStreetMap land looks like, shown where dark tiles have not loaded yet.
    static readonly MapColor DarkMapBackground = MapColor.FromArgb(255, 30, 27, 21);

    readonly IPersistentCache<byte[]> _tileCache;
    readonly MemoryLayer _trackLayer = new("Track") { Style = null };
    readonly VectorStyle _trackStyle = new() { Line = new Pen(MapColor.FromArgb(255, 33, 150, 243), TrackLineWidth) };

    // Where a resumed walk jumps from where it ended to where it started again: not walked, so a thinner, dashed gray line
    // that reads on light and dark maps alike.
    readonly VectorStyle _gapStyle = new()
    {
        Outline = null,
        Line = new Pen(MapColor.FromArgb(255, 128, 128, 128), GapLineWidth) { PenStyle = PenStyle.Dash },
    };

    readonly MemoryLayer _returnRouteLayer = new("Return route") { Style = null };

    // A white outline under an amber line, so the way back stands out from the blue track on light and dark maps.
    readonly VectorStyle _returnRouteOutlineStyle = new() { Line = new Pen(MapColor.FromArgb(255, 255, 255, 255), ReturnRouteOutlineWidth) };
    readonly VectorStyle _returnRouteStyle = new() { Line = new Pen(MapColor.FromArgb(255, 255, 152, 0), ReturnRouteLineWidth) };

    readonly MemoryLayer _stopLayer = new("Stops") { Style = null };
    readonly ImageStyle _stopStyle = new() { Image = $"embedded://{FlagIcons.StopResource}" };

    readonly MemoryLayer _uTurnLayer = new("U-turns") { Style = null };
    readonly ImageStyle _uTurnStyle = new() { Image = $"embedded://{FlagIcons.UTurnResource}" };

    readonly MemoryLayer _flagLayer = new("Flags") { Style = null };
    readonly ImageStyle _startFlagStyle = FlagStyle(FlagIcons.StartResource);
    readonly ImageStyle _finishFlagStyle = FlagStyle(FlagIcons.FinishResource);
    readonly ImageStyle _hangingFinishFlagStyle = FlagStyle(FlagIcons.HangingFinishResource, hanging: true);

    MapsuiMap? _map;
    ILayer? _baseLayer;
    bool _baseLayerIsDark;
    MapColor _lightMapBackground;
    MyLocationLayer? _myLocationLayer;
    MPoint? _startFlagPoint;
    MPoint? _finishFlagPoint;
    bool _finishFlagHanging;
    Location? _lastLocation;
    double? _heading;
    ViewState _lastView;
    double? _lastMetersPerPixel;
    MRect? _fitBox;
    bool _isMovingProgrammatically;

    public MapsuiMapService(IPersistentCache<byte[]> tileCache) => _tileCache = tileCache;

    public event EventHandler? UserMovedMap;
    public event EventHandler<MapMarker>? MarkerTapped;
    public event EventHandler? MapTapped;
    public event EventHandler<double?>? ScaleChanged;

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

    public double? MetersPerPixel => _map is null ? null : ComputeMetersPerPixel(_map.Navigator.Viewport);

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
        {
            _map.Navigator.ViewportChanged -= OnViewportChanged;
            _map.Tapped -= OnMapTapped;
        }

        _map = map;
        _myLocationLayer = null;
        _baseLayer = null;
        _lightMapBackground = map.BackColor;

        UpdateBaseLayer();
        map.Layers.Add(_trackLayer);
        map.Layers.Add(_returnRouteLayer);
        map.Layers.Add(_stopLayer);
        map.Layers.Add(_uTurnLayer);
        map.Layers.Add(_flagLayer);

        // The map stays north-up: a two-finger twist must not rotate it.
        map.Navigator.RotationLock = true;

        _lastView = CaptureView(map);
        NotifyScaleChanged();
        map.Navigator.ViewportChanged += OnViewportChanged;
        map.Tapped += OnMapTapped;

        if (Application.Current is { } app)
        {
            app.RequestedThemeChanged -= OnRequestedThemeChanged;
            app.RequestedThemeChanged += OnRequestedThemeChanged;
        }

        if (_lastLocation is { } location)
        {
            ShowMyLocation(location);
            CenterAndZoomTo(location);
        }
    }

    void OnRequestedThemeChanged(object? sender, AppThemeChangedEventArgs e) => UpdateBaseLayer();

    /// <summary>
    /// Makes the base tiles match the app theme: the standard OpenStreetMap tiles, or the same tiles recolored dark.
    /// The base layer is always the bottom layer, and is replaced only when the theme actually changes.
    /// </summary>
    void UpdateBaseLayer()
    {
        if (_map is null)
            return;

        var dark = Application.Current?.RequestedTheme == AppTheme.Dark;
        if (_baseLayer is not null && dark == _baseLayerIsDark)
            return;

        var replacing = _baseLayer is not null;
        if (_baseLayer is { } previous)
            _map.Layers.Remove(previous);

        _baseLayer = dark
            ? new TileLayer(new DarkTileSource(OsmTilePolicy.UserAgent, _tileCache)) { Name = "OpenStreetMap (dark)" }
            : OpenStreetMap.CreateTileLayer(OsmTilePolicy.UserAgent);
        _baseLayerIsDark = dark;

        _map.Layers.Insert(0, _baseLayer);
        _map.BackColor = dark ? DarkMapBackground : _lightMapBackground;

        // On the first call the map has no size yet and loads its tiles once it does; later the new tiles are fetched now.
        if (replacing)
            _map.RefreshData();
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

        ZoomToBox(points[0], minX, minY, maxX, maxY);
    }

    public void ZoomToFitCenteredOn(IReadOnlyList<Location> points, Location center)
    {
        ArgumentNullException.ThrowIfNull(points);
        ArgumentNullException.ThrowIfNull(center);

        if (points.Count == 0)
            return;

        var centerPoint = ToMapPoint(center);
        double maxDistanceX = 0, maxDistanceY = 0;
        foreach (var location in points)
        {
            var point = ToMapPoint(location);
            maxDistanceX = Math.Max(maxDistanceX, Math.Abs(point.X - centerPoint.X));
            maxDistanceY = Math.Max(maxDistanceY, Math.Abs(point.Y - centerPoint.Y));
        }

        ZoomToBox(
            center,
            centerPoint.X - maxDistanceX,
            centerPoint.Y - maxDistanceY,
            centerPoint.X + maxDistanceX,
            centerPoint.Y + maxDistanceY);
    }

    void ZoomToBox(Location fallbackCenter, double minX, double minY, double maxX, double maxY)
    {
        var width = maxX - minX;
        var height = maxY - minY;

        // Every point in (nearly) the same place: a box around them would zoom in as far as the map allows.
        if (Math.Max(width, height) < MinFitExtentMeters)
        {
            CenterAndZoomTo(fallbackCenter);
            return;
        }

        var marginX = Math.Max(width, MinFitExtentMeters) * FitMarginFraction;
        var marginY = Math.Max(height, MinFitExtentMeters) * FitMarginFraction;
        var box = new MRect(minX - marginX, minY - marginY, maxX + marginX, maxY + marginY);

        FitBox(box);
    }

    void FitBox(MRect box)
    {
        if (_map is null)
            return;

        _fitBox = box;
        MoveProgrammatically(navigator => navigator.ZoomToBox(box, MBoxFit.Fit, duration: 0), retainFitBox: true);
    }

    public void SetTrack(IReadOnlyList<Location> points, IReadOnlyList<int> resumeIndexes, bool showFinish)
    {
        ArgumentNullException.ThrowIfNull(points);
        ArgumentNullException.ThrowIfNull(resumeIndexes);

        if (points.Count < 2)
        {
            ClearTrack();
            return;
        }

        var sections = TrackSections.Split(points, resumeIndexes);
        var features = new List<IFeature>(sections.Walked.Count + sections.Gaps.Count);
        foreach (var walked in sections.Walked)
        {
            // A stretch of a single point (the walk was stopped right after being resumed) has no line to draw.
            if (walked.Count >= 2)
                features.Add(new GeometryFeature(ToLineString(walked)) { Styles = [_trackStyle] });
        }

        foreach (var gap in sections.Gaps)
            features.Add(new GeometryFeature(ToLineString(gap)) { Styles = [_gapStyle] });

        _trackLayer.Features = features;
        _trackLayer.DataHasChanged();

        _startFlagPoint = ToMapPoint(points[0]);
        _finishFlagPoint = showFinish ? ToMapPoint(points[^1]) : null;
        UpdateFlags(force: true);
    }

    static LineString ToLineString(IReadOnlyList<Location> points)
    {
        var coordinates = new Coordinate[points.Count];
        for (var i = 0; i < coordinates.Length; i++)
        {
            var point = ToMapPoint(points[i]);
            coordinates[i] = new Coordinate(point.X, point.Y);
        }

        return new LineString(coordinates);
    }

    public void SetStops(IReadOnlyList<WalkStop> stops)
    {
        ArgumentNullException.ThrowIfNull(stops);

        var features = new List<IFeature>(stops.Count);
        foreach (var stop in stops)
        {
            var feature = new PointFeature(ToMapPoint(stop.Location)) { Styles = [_stopStyle] };
            feature["TraxxerMarker"] = new MapMarker(MapMarkerKind.Stop, stop.Location, stop.StartedAt, stop.Duration);
            features.Add(feature);
        }

        _stopLayer.Features = features;
        _stopLayer.DataHasChanged();
    }

    public void SetUTurns(IReadOnlyList<Location> uTurns)
    {
        ArgumentNullException.ThrowIfNull(uTurns);

        var features = new List<IFeature>(uTurns.Count);
        foreach (var uTurn in uTurns)
        {
            var feature = new PointFeature(ToMapPoint(uTurn)) { Styles = [_uTurnStyle] };
            feature["TraxxerMarker"] = new MapMarker(MapMarkerKind.UTurn, uTurn, uTurn.Timestamp);
            features.Add(feature);
        }

        _uTurnLayer.Features = features;
        _uTurnLayer.DataHasChanged();
    }

    public void SetReturnRoute(IReadOnlyList<Location> route)
    {
        ArgumentNullException.ThrowIfNull(route);

        if (route.Count < 2)
        {
            ClearReturnRoute();
            return;
        }

        var coordinates = new Coordinate[route.Count];
        for (var i = 0; i < coordinates.Length; i++)
        {
            var point = ToMapPoint(route[i]);
            coordinates[i] = new Coordinate(point.X, point.Y);
        }

        _returnRouteLayer.Features =
        [
            new GeometryFeature(new LineString(coordinates)) { Styles = [_returnRouteOutlineStyle, _returnRouteStyle] },
        ];
        _returnRouteLayer.DataHasChanged();
    }

    public void ClearReturnRoute()
    {
        _returnRouteLayer.Features = [];
        _returnRouteLayer.DataHasChanged();
    }

    public void ClearTrack()
    {
        _trackLayer.Features = [];
        _trackLayer.DataHasChanged();

        _stopLayer.Features = [];
        _stopLayer.DataHasChanged();

        _uTurnLayer.Features = [];
        _uTurnLayer.DataHasChanged();

        _startFlagPoint = null;
        _finishFlagPoint = null;
        UpdateFlags(force: true);
    }

    void OnMapTapped(object? sender, MapEventArgs e)
    {
        if (e.GestureType != GestureType.SingleTap)
            return;

        foreach (var layer in new[] { _stopLayer, _uTurnLayer })
        {
            var feature = e.GetMapInfo([layer]).Feature;
            if (feature?["TraxxerMarker"] is not MapMarker marker)
                continue;

            e.Handled = true;
            MarkerTapped?.Invoke(this, marker);
            return;
        }

        MapTapped?.Invoke(this, EventArgs.Empty);
    }

    static ImageStyle FlagStyle(string resource, bool hanging = false) => new()
    {
        Image = $"embedded://{resource}",
        // Puts the foot of the pole, not the middle of the icon, on the point: the bottom of an upright flag, the top
        // of a hanging one.
        RelativeOffset = new RelativeOffset(0.5 - FlagIcons.PoleX / FlagIcons.Size, hanging ? -0.5 : 0.5),
    };

    /// <summary>
    /// Redraws the flags. The finish flag hangs upside down from the end of the walk when it would overlap the start
    /// flag at the current zoom, so the flags are only rebuilt when that changes, unless <paramref name="force"/>.
    /// </summary>
    void UpdateFlags(bool force)
    {
        var hang = false;
        if (_map is not null && _startFlagPoint is { } startFlag && _finishFlagPoint is { } finishFlag)
        {
            var viewport = _map.Navigator.Viewport;
            if (viewport.Width > 0 && viewport.Height > 0)
            {
                var startPx = viewport.WorldToScreen(startFlag.X, startFlag.Y);
                var finishPx = viewport.WorldToScreen(finishFlag.X, finishFlag.Y);
                hang = FlagPlacement.Overlaps((startPx.X, startPx.Y), (finishPx.X, finishPx.Y), FlagIcons.Size, FlagIcons.Size);
            }
        }

        if (!force && hang == _finishFlagHanging)
            return;

        _finishFlagHanging = hang;

        var features = new List<IFeature>(2);
        if (_startFlagPoint is { } startPoint)
            features.Add(new PointFeature(startPoint) { Styles = [_startFlagStyle] });
        if (_finishFlagPoint is { } finishPoint)
            features.Add(new PointFeature(finishPoint) { Styles = [hang ? _hangingFinishFlagStyle : _finishFlagStyle] });

        _flagLayer.Features = features;
        _flagLayer.DataHasChanged();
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
    void MoveProgrammatically(Action<Navigator> move, bool retainFitBox = false)
    {
        if (_map is null)
            return;

        if (!retainFitBox)
            _fitBox = null;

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

        if (!_isMovingProgrammatically && previous.Size != current.Size
            && _fitBox is { } box && current.Width > 0 && current.Height > 0)
        {
            FitBox(box);
            return;
        }

        if (!_isMovingProgrammatically && current != previous)
            _fitBox = null;

        if (_heading is not null)
            ApplyHeading();

        UpdateFlags(force: false);
        NotifyScaleChanged();

        if (!_isMovingProgrammatically && IsUserPan(previous, current))
            UserMovedMap?.Invoke(this, EventArgs.Empty);
    }

    void NotifyScaleChanged()
    {
        var current = MetersPerPixel;
        if (current is null && _lastMetersPerPixel is null)
            return;

        if (current is { } curr && _lastMetersPerPixel is { } prev
            && Math.Abs(curr - prev) <= prev * ScaleChangeTolerance)
        {
            return;
        }

        _lastMetersPerPixel = current;
        ScaleChanged?.Invoke(this, current);
    }

    static double? ComputeMetersPerPixel(Viewport viewport)
    {
        if (viewport.Width <= 0 || viewport.Height <= 0 || !double.IsFinite(viewport.Resolution) || viewport.Resolution <= 0)
            return null;

        var (_, latitude) = SphericalMercator.ToLonLat(viewport.CenterX, viewport.CenterY);
        if (!double.IsFinite(latitude))
            return null;

        var metersPerPixel = MapScaleBar.GroundMetersPerPixel(viewport.Resolution, latitude);
        return metersPerPixel > 0 ? metersPerPixel : null;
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
        return new ViewState(viewport.CenterX, viewport.CenterY, viewport.Resolution, viewport.Rotation, viewport.Width, viewport.Height);
    }

    static MPoint ToMapPoint(Location location)
    {
        var (x, y) = SphericalMercator.FromLonLat(location.Longitude, location.Latitude);
        return new MPoint(x, y);
    }

    readonly record struct ViewState(double CenterX, double CenterY, double Resolution, double Rotation, double Width, double Height)
    {
        public (double Width, double Height) Size => (Width, Height);
    }
}
