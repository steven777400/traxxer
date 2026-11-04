using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Naming;

/// <summary>Geometry helpers for picking representative points along a recorded route.</summary>
public static class RouteSampler
{
    /// <summary>
    /// Returns points roughly <paramref name="intervalMeters"/> apart along <paramref name="points"/>, always including
    /// the first and last point. When more than <paramref name="maxPoints"/> would be returned, an evenly spaced subset
    /// (still including both ends) is returned instead.
    /// </summary>
    public static IReadOnlyList<Location> Resample(IReadOnlyList<Location> points, double intervalMeters, int maxPoints = int.MaxValue)
    {
        ArgumentNullException.ThrowIfNull(points);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(intervalMeters);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxPoints, 2);

        if (points.Count <= 2)
            return points.ToArray();

        var samples = new List<Location> { points[0] };
        var sinceLast = 0.0;

        for (var i = 1; i < points.Count; i++)
        {
            sinceLast += points[i - 1].DistanceMetersTo(points[i]);
            if (sinceLast >= intervalMeters)
            {
                samples.Add(points[i]);
                sinceLast = 0;
            }
        }

        if (!ReferenceEquals(samples[^1], points[^1]))
            samples.Add(points[^1]);

        return samples.Count <= maxPoints ? samples : Thin(samples, maxPoints);
    }

    /// <summary>The index of the point farthest (in a straight line) from the first point.</summary>
    public static int FarthestFromStartIndex(IReadOnlyList<Location> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (points.Count == 0)
            return -1;

        var best = 0;
        var bestDistance = 0.0;
        for (var i = 1; i < points.Count; i++)
        {
            var distance = points[0].DistanceMetersTo(points[i]);
            if (distance > bestDistance)
            {
                bestDistance = distance;
                best = i;
            }
        }

        return best;
    }

    static Location[] Thin(List<Location> samples, int maxPoints)
    {
        var result = new Location[maxPoints];
        var step = (samples.Count - 1) / (double)(maxPoints - 1);
        for (var i = 0; i < maxPoints; i++)
            result[i] = samples[(int)Math.Round(i * step)];

        return result;
    }
}
