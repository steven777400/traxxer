using Microsoft.Maui.Devices.Sensors;

namespace Traxxer2.Core.Tracking;

/// <summary>
/// Detects a single outlier fix that sticks out between its two neighbours: with points A, B and C in
/// order, B is a spike when A and C are closer together than A–B and B–C.
/// </summary>
public static class SpikeDetector
{
    /// <param name="a">The point before the candidate.</param>
    /// <param name="b">The candidate outlier.</param>
    /// <param name="c">The point after the candidate.</param>
    /// <param name="minLegMeters">
    /// Both A–B and B–C must be at least this long, so small jitter and tight turns are not treated as spikes.
    /// </param>
    public static bool IsSpike(Location a, Location b, Location c, double minLegMeters)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        ArgumentNullException.ThrowIfNull(c);

        var ab = a.DistanceMetersTo(b);
        var bc = b.DistanceMetersTo(c);
        if (ab < minLegMeters || bc < minLegMeters)
            return false;

        var ac = a.DistanceMetersTo(c);
        return ac < ab && ac < bc;
    }
}
