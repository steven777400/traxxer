using Microsoft.Maui.Devices.Sensors;

namespace Traxxer2.Core.Tracking;

/// <summary>A place on a <see cref="LocalPlane"/>: meters east (X) and north (Y) of the plane's origin.</summary>
internal readonly record struct PlanePoint(double X, double Y)
{
    public double DistanceTo(PlanePoint other)
    {
        var dx = X - other.X;
        var dy = Y - other.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>The point <paramref name="t"/> of the way from <paramref name="from"/> to <paramref name="to"/>.</summary>
    public static PlanePoint Lerp(PlanePoint from, PlanePoint to, double t) =>
        new(from.X + (to.X - from.X) * t, from.Y + (to.Y - from.Y) * t);

    /// <summary>The distance from <paramref name="point"/> to the nearest place on the segment from <paramref name="a"/> to <paramref name="b"/>.</summary>
    public static double DistanceToSegment(PlanePoint point, PlanePoint a, PlanePoint b)
    {
        var dx = b.X - a.X;
        var dy = b.Y - a.Y;
        var lengthSquared = dx * dx + dy * dy;
        if (lengthSquared == 0)
            return point.DistanceTo(a);

        var t = Math.Clamp(((point.X - a.X) * dx + (point.Y - a.Y) * dy) / lengthSquared, 0, 1);
        return point.DistanceTo(new PlanePoint(a.X + t * dx, a.Y + t * dy));
    }
}

/// <summary>
/// A flat map of a walk in meters east and north of its first point, so lengths, angles and crossings can be worked
/// out with plain geometry. It is accurate for the size of a walk, and is built for one track: the scale of east-west
/// distances comes from the mean latitude of its points.
/// </summary>
internal sealed class LocalPlane
{
    // Length of one degree of latitude on a sphere of radius 6371 km, as Location.CalculateDistance uses.
    public const double MetersPerDegree = 111_194.93;

    readonly Location _origin;
    readonly double _metersPerDegreeLongitude;

    /// <param name="points">The track the plane is made for; the first point is the origin. Must not be empty.</param>
    public LocalPlane(IReadOnlyList<Location> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (points.Count == 0)
            throw new ArgumentException("The plane needs at least one point.", nameof(points));

        _origin = points[0];
        var meanLatitude = points.Average(point => point.Latitude);
        _metersPerDegreeLongitude = MetersPerDegree * Math.Cos(meanLatitude * Math.PI / 180);
    }

    /// <summary>The place on the plane that <paramref name="location"/> is at.</summary>
    public PlanePoint ToPlane(Location location) =>
        new(
            NormalizeLongitude(location.Longitude - _origin.Longitude) * _metersPerDegreeLongitude,
            (location.Latitude - _origin.Latitude) * MetersPerDegree);

    /// <summary>Every location as a place on the plane.</summary>
    public PlanePoint[] Project(IReadOnlyList<Location> points)
    {
        ArgumentNullException.ThrowIfNull(points);

        var plane = new PlanePoint[points.Count];
        for (var i = 0; i < plane.Length; i++)
            plane[i] = ToPlane(points[i]);

        return plane;
    }

    /// <summary>The location that <paramref name="point"/> on the plane stands for.</summary>
    public Location ToLocation(PlanePoint point) =>
        new(
            _origin.Latitude + point.Y / MetersPerDegree,
            NormalizeLongitude(_origin.Longitude + point.X / _metersPerDegreeLongitude));

    static double NormalizeLongitude(double degrees) => ((degrees + 540) % 360 + 360) % 360 - 180;
}
