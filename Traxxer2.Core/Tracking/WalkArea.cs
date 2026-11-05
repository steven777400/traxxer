using Microsoft.Maui.Devices.Sensors;

namespace Traxxer2.Core.Tracking;

/// <summary>
/// Where a walk happened: its start point and the bounding box of every recorded point, in degrees. Small enough to
/// keep in the history index, so walks can be sorted by distance and grouped by overlap without loading their tracks.
/// </summary>
/// <remarks>Routes crossing the antimeridian are not handled specially; their box spans the whole longitude range between.</remarks>
public sealed record WalkArea(
    double StartLatitude,
    double StartLongitude,
    double MinLatitude,
    double MinLongitude,
    double MaxLatitude,
    double MaxLongitude)
{
    /// <summary>Boxes are padded to at least this size (meters per side) before comparing them, so straight or tiny walks still overlap.</summary>
    public const double MinOverlapSideMeters = 100;

    /// <summary>Two walks overlap when their boxes share at least this fraction of the smaller box's area.</summary>
    public const double MinOverlapFraction = 0.5;

    const int CoordinateCount = 6;
    const int Decimals = 5;
    const double MetersPerDegree = 111_320;

    /// <summary>The walk's starting point.</summary>
    public Location Start => new(StartLatitude, StartLongitude);

    /// <summary>The area of a track, or null when it has no points or any coordinate is not finite or out of range.</summary>
    public static WalkArea? From(IReadOnlyList<Location> points)
    {
        ArgumentNullException.ThrowIfNull(points);

        if (points.Count == 0)
            return null;

        double minLat = double.MaxValue, minLon = double.MaxValue, maxLat = double.MinValue, maxLon = double.MinValue;
        foreach (var point in points)
        {
            if (!IsValid(point.Latitude, point.Longitude))
                return null;

            minLat = Math.Min(minLat, point.Latitude);
            minLon = Math.Min(minLon, point.Longitude);
            maxLat = Math.Max(maxLat, point.Latitude);
            maxLon = Math.Max(maxLon, point.Longitude);
        }

        return new WalkArea(
            Round(points[0].Latitude), Round(points[0].Longitude),
            Round(minLat), Round(minLon), Round(maxLat), Round(maxLon));
    }

    /// <summary>
    /// Rebuilds an area from the flat form made by <see cref="ToCoordinates"/>. Returns null for anything that is not a
    /// valid area, so a damaged cache entry just has no location.
    /// </summary>
    public static WalkArea? FromCoordinates(IReadOnlyList<double>? coordinates)
    {
        if (coordinates is null || coordinates.Count != CoordinateCount)
            return null;

        var area = new WalkArea(coordinates[0], coordinates[1], coordinates[2], coordinates[3], coordinates[4], coordinates[5]);

        if (!IsValid(area.StartLatitude, area.StartLongitude)
            || !IsValid(area.MinLatitude, area.MinLongitude)
            || !IsValid(area.MaxLatitude, area.MaxLongitude)
            || area.MinLatitude > area.MaxLatitude
            || area.MinLongitude > area.MaxLongitude)
            return null;

        return area;
    }

    /// <summary>The area as one flat list, <c>startLat, startLon, minLat, minLon, maxLat, maxLon</c>, for storing.</summary>
    public double[] ToCoordinates() =>
        [StartLatitude, StartLongitude, MinLatitude, MinLongitude, MaxLatitude, MaxLongitude];

    /// <summary>Meters from <paramref name="location"/> to the nearest point of the box; 0 when it is inside.</summary>
    public double DistanceMetersTo(Location location)
    {
        ArgumentNullException.ThrowIfNull(location);

        var nearest = new Location(
            Math.Clamp(location.Latitude, MinLatitude, MaxLatitude),
            Math.Clamp(location.Longitude, MinLongitude, MaxLongitude));

        return nearest.Latitude == location.Latitude && nearest.Longitude == location.Longitude
            ? 0
            : location.DistanceMetersTo(nearest);
    }

    /// <summary>
    /// True when the two boxes, each padded to at least <see cref="MinOverlapSideMeters"/> per side, share at least
    /// <see cref="MinOverlapFraction"/> of the smaller one's area.
    /// </summary>
    public bool Overlaps(WalkArea other)
    {
        ArgumentNullException.ThrowIfNull(other);

        var referenceLatitude = (MinLatitude + MaxLatitude + other.MinLatitude + other.MaxLatitude) / 4;
        var longitudeScale = Math.Max(Math.Cos(referenceLatitude * Math.PI / 180), 1e-6) * MetersPerDegree;

        var a = ToMeters(this, longitudeScale);
        var b = ToMeters(other, longitudeScale);

        var width = Math.Min(a.MaxX, b.MaxX) - Math.Max(a.MinX, b.MinX);
        var height = Math.Min(a.MaxY, b.MaxY) - Math.Max(a.MinY, b.MinY);
        if (width <= 0 || height <= 0)
            return false;

        var smaller = Math.Min(a.Area, b.Area);
        return width * height >= smaller * MinOverlapFraction;
    }

    static Box ToMeters(WalkArea area, double longitudeScale)
    {
        var minX = area.MinLongitude * longitudeScale;
        var maxX = area.MaxLongitude * longitudeScale;
        var minY = area.MinLatitude * MetersPerDegree;
        var maxY = area.MaxLatitude * MetersPerDegree;

        var padX = Math.Max(0, MinOverlapSideMeters - (maxX - minX)) / 2;
        var padY = Math.Max(0, MinOverlapSideMeters - (maxY - minY)) / 2;

        return new Box(minX - padX, minY - padY, maxX + padX, maxY + padY);
    }

    static bool IsValid(double latitude, double longitude) =>
        double.IsFinite(latitude) && double.IsFinite(longitude)
        && latitude is >= -90 and <= 90
        && longitude is >= -180 and <= 180;

    static double Round(double value) => Math.Round(value, Decimals);

    readonly record struct Box(double MinX, double MinY, double MaxX, double MaxY)
    {
        public double Area => (MaxX - MinX) * (MaxY - MinY);
    }
}
