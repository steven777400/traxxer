using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Naming;

/// <summary>Decides whether a route is a loop, an out-and-back or a point-to-point walk.</summary>
public static class RouteShapeClassifier
{
    /// <summary>A route ending within this distance of its start is treated as returning to it.</summary>
    public const double ReturnedToStartMeters = 50;

    /// <summary>A return point within this distance of the outbound route counts as retracing it.</summary>
    public const double RetraceToleranceMeters = 25;

    /// <summary>The share of the return leg that must retrace the outbound leg for an out-and-back.</summary>
    public const double RetraceFraction = 0.7;

    const double SampleIntervalMeters = 20;

    public static RouteShape Classify(IReadOnlyList<Location> points)
    {
        ArgumentNullException.ThrowIfNull(points);

        if (points.Count < 2 || points[0].DistanceMetersTo(points[^1]) > ReturnedToStartMeters)
            return RouteShape.PointToPoint;

        var samples = RouteSampler.Resample(points, SampleIntervalMeters);
        var turnaround = RouteSampler.FarthestFromStartIndex(samples);
        if (turnaround <= 0 || turnaround >= samples.Count - 1)
            return RouteShape.Loop;

        var outbound = samples.Take(turnaround + 1).ToArray();
        var inbound = samples.Skip(turnaround + 1).ToArray();

        var retraced = inbound.Count(point => outbound.Any(o => o.DistanceMetersTo(point) <= RetraceToleranceMeters));

        return retraced >= inbound.Length * RetraceFraction ? RouteShape.OutAndBack : RouteShape.Loop;
    }
}
