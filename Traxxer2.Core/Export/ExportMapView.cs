using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Mapping;

namespace Traxxer2.Core.Export;

/// <summary>
/// A Web Mercator view of a walk for off-screen image export: world coordinates are normalized to 0..1, and
/// <see cref="WorldPixels"/> is the width of the whole world in output image pixels at the fractional zoom chosen to
/// fit the route.
/// </summary>
/// <remarks>
/// On screen, Mapsui sizes its viewport in device-independent pixels (roughly 400 DIPs wide on a phone), picks the
/// OpenStreetMap tile zoom whose native resolution is nearest to that logical viewport resolution, and scales the
/// 256 px raster tiles up by the display density. Choosing <see cref="TileZoom"/> against the same logical scale
/// (<see cref="DefaultTileScale"/> = 2.7, i.e. 1080 px / 400 DIPs) keeps the map's baked-in labels comparable in size
/// and readability to the on-screen map for the same geographic extent.
/// </remarks>
public sealed class ExportMapView
{
    public const int DefaultTileSize = 256;
    public const int DefaultMaxZoom = 18;
    public const double DefaultFitMarginFraction = 0.15;

    /// <summary>
    /// Output pixels per logical DIP when choosing the OpenStreetMap tile zoom (1080 px / 400 DIPs = 2.7), matching a
    /// typical phone screen so map labels appear at a readable size similar to the live Mapsui view.
    /// </summary>
    public const double DefaultTileScale = 2.7;

    const double EarthCircumferenceMeters = 2 * Math.PI * 6_378_137.0;

    readonly double _left;
    readonly double _top;
    readonly int _width;
    readonly int _height;

    ExportMapView(double worldPixels, int tileZoom, double left, double top, int width, int height)
    {
        WorldPixels = worldPixels;
        TileZoom = tileZoom;
        _left = left;
        _top = top;
        _width = width;
        _height = height;

        var centerY = Math.Clamp(top + height / 2.0 / worldPixels, 0, 1);
        var centerLatitude = Math.Atan(Math.Sinh(Math.PI * (1 - 2 * centerY))) * 180.0 / Math.PI;
        MetersPerPixel = MapScaleBar.GroundMetersPerPixel(EarthCircumferenceMeters / worldPixels, centerLatitude);
    }

    public double WorldPixels { get; }
    public int TileZoom { get; }

    /// <summary>
    /// True ground meters per output image pixel at the center of the map, accounting for Web Mercator latitude
    /// distortion.
    /// </summary>
    public double MetersPerPixel { get; }

    public static ExportMapView Fit(
        IReadOnlyList<Location> points,
        int width,
        int height,
        double tileScale = DefaultTileScale,
        double fitMarginFraction = DefaultFitMarginFraction,
        int tileSize = DefaultTileSize,
        int maxZoom = DefaultMaxZoom)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (width <= 0)
            throw new ArgumentOutOfRangeException(nameof(width), width, "Width must be positive.");
        if (height <= 0)
            throw new ArgumentOutOfRangeException(nameof(height), height, "Height must be positive.");
        if (double.IsNaN(tileScale) || double.IsInfinity(tileScale) || tileScale <= 0)
            throw new ArgumentOutOfRangeException(nameof(tileScale), tileScale, "Tile scale must be positive and finite.");
        if (double.IsNaN(fitMarginFraction) || double.IsInfinity(fitMarginFraction) || fitMarginFraction < 0)
            throw new ArgumentOutOfRangeException(nameof(fitMarginFraction), fitMarginFraction, "Fit margin must be non-negative and finite.");
        if (tileSize <= 0)
            throw new ArgumentOutOfRangeException(nameof(tileSize), tileSize, "Tile size must be positive.");
        if (maxZoom is < 0 or > 30)
            throw new ArgumentOutOfRangeException(nameof(maxZoom), maxZoom, "Max zoom must be between 0 and 30.");

        double minX = 0.5, maxX = 0.5, minY = 0.5, maxY = 0.5;
        if (points.Count > 0)
        {
            (minX, minY) = Normalize(points[0]);
            (maxX, maxY) = (minX, minY);
            for (var i = 1; i < points.Count; i++)
            {
                var (x, y) = Normalize(points[i]);
                minX = Math.Min(minX, x);
                maxX = Math.Max(maxX, x);
                minY = Math.Min(minY, y);
                maxY = Math.Max(maxY, y);
            }
        }

        var spanX = (maxX - minX) * (1 + 2 * fitMarginFraction);
        var spanY = (maxY - minY) * (1 + 2 * fitMarginFraction);
        var effectiveTileSize = tileSize * tileScale;
        var maxWorld = effectiveTileSize * Math.Pow(2, maxZoom);
        var world = Math.Min(
            spanX > 0 ? width / spanX : maxWorld,
            spanY > 0 ? height / spanY : maxWorld);
        world = Math.Clamp(world, tileSize, maxWorld);

        var centerX = (minX + maxX) / 2;
        var centerY = (minY + maxY) / 2;

        return new ExportMapView(
            worldPixels: world,
            tileZoom: NearestTileZoom(world, effectiveTileSize, maxZoom),
            left: centerX - width / 2.0 / world,
            top: centerY - height / 2.0 / world,
            width: width,
            height: height);
    }

    public IEnumerable<(int X, int Y)> VisibleTiles()
    {
        var count = 1 << TileZoom;
        var firstX = (int)Math.Floor(_left * count);
        var lastX = (int)Math.Floor((_left + _width / WorldPixels) * count);
        var firstY = Math.Max(0, (int)Math.Floor(_top * count));
        var lastY = Math.Min(count - 1, (int)Math.Floor((_top + _height / WorldPixels) * count));

        for (var y = firstY; y <= lastY; y++)
            for (var x = firstX; x <= lastX; x++)
                yield return (x, y);
    }

    /// <summary>
    /// Output pixel rectangle for tile (<paramref name="x"/>, <paramref name="y"/>), with edges snapped to integer
    /// pixels from shared grid coordinates so adjacent tiles meet without hairline seams.
    /// </summary>
    public (float Left, float Top, float Right, float Bottom) TileBounds(int x, int y)
    {
        var count = (double)(1 << TileZoom);
        var left = MathF.Round((float)((x / count - _left) * WorldPixels));
        var top = MathF.Round((float)((y / count - _top) * WorldPixels));
        var right = MathF.Round((float)(((x + 1) / count - _left) * WorldPixels));
        var bottom = MathF.Round((float)(((y + 1) / count - _top) * WorldPixels));
        return (left, top, right, bottom);
    }

    public (float X, float Y) ToPixel(Location location)
    {
        ArgumentNullException.ThrowIfNull(location);

        var (x, y) = Normalize(location);
        return ((float)((x - _left) * WorldPixels), (float)((y - _top) * WorldPixels));
    }

    /// <summary>
    /// Picks the integer zoom level in <c>[0, maxZoom]</c> whose resolution (in world units per logical pixel) is
    /// nearest to the viewport's logical resolution, matching BruTile's <c>GetNearestLevel</c> used by Mapsui.
    /// </summary>
    static int NearestTileZoom(double worldPixels, double effectiveTileSize, int maxZoom)
    {
        var target = effectiveTileSize / worldPixels;
        var bestZoom = 0;
        var bestDistance = double.PositiveInfinity;
        var levelResolution = 1.0;

        for (var z = 0; z <= maxZoom; z++)
        {
            var distance = Math.Abs(levelResolution - target);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestZoom = z;
            }

            levelResolution *= 0.5;
        }

        return bestZoom;
    }

    static (double X, double Y) Normalize(Location location)
    {
        var latitude = Math.Clamp(location.Latitude, -85.05112878, 85.05112878) * Math.PI / 180;
        var x = (location.Longitude + 180) / 360;
        var y = (1 - Math.Log(Math.Tan(latitude) + 1 / Math.Cos(latitude)) / Math.PI) / 2;
        return (x, y);
    }
}
