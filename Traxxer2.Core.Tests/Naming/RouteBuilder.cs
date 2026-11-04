using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Tests.TestData;

namespace Traxxer2.Core.Tests.Naming;

/// <summary>Builds simple routes for the naming tests.</summary>
static class RouteBuilder
{
    const double MetersPerDegreeLatitude = 111_194.93;

    public static Location Start => LocationBuilder.At(47.0, -122.9);

    public static Location MetersEastOf(this Location origin, double meters) =>
        LocationBuilder.At(
            origin.Latitude,
            origin.Longitude + meters / (MetersPerDegreeLatitude * Math.Cos(origin.Latitude * Math.PI / 180)));

    /// <summary>Walks from <paramref name="from"/> in <paramref name="steps"/> equal steps, applying <paramref name="move"/> each time.</summary>
    public static IEnumerable<Location> Leg(Location from, int steps, Func<Location, Location> move)
    {
        var current = from;
        for (var i = 0; i < steps; i++)
        {
            current = move(current);
            yield return current;
        }
    }

    public static IReadOnlyList<Location> Straight(double meters, double stepMeters = 10)
    {
        var points = new List<Location> { Start };
        points.AddRange(Leg(Start, (int)(meters / stepMeters), p => p.MetersNorthOf(stepMeters)));
        return points;
    }

    public static IReadOnlyList<Location> OutAndBack(double meters, double stepMeters = 10)
    {
        var points = Straight(meters, stepMeters).ToList();
        points.AddRange(Leg(points[^1], (int)(meters / stepMeters), p => p.MetersNorthOf(-stepMeters)));
        return points;
    }

    public static IReadOnlyList<Location> Square(double side, double stepMeters = 10)
    {
        var steps = (int)(side / stepMeters);
        var points = new List<Location> { Start };
        points.AddRange(Leg(points[^1], steps, p => p.MetersNorthOf(stepMeters)));
        points.AddRange(Leg(points[^1], steps, p => p.MetersEastOf(stepMeters)));
        points.AddRange(Leg(points[^1], steps, p => p.MetersNorthOf(-stepMeters)));
        points.AddRange(Leg(points[^1], steps, p => p.MetersEastOf(-stepMeters)));
        return points;
    }
}
