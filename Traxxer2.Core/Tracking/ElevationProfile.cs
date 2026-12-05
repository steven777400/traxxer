using Microsoft.Maui.Devices.Sensors;

namespace Traxxer2.Core.Tracking;

/// <summary>Recent direction of elevation change over the latest stretch of a walk.</summary>
public enum ElevationTrend
{
    /// <summary>No trend is available (the profile has no elevation data).</summary>
    None,

    /// <summary>Elevation has stayed roughly level over the recent window.</summary>
    Steady,

    /// <summary>Elevation has been climbing over the recent window.</summary>
    Up,

    /// <summary>Elevation has been descending over the recent window.</summary>
    Down,
}

/// <summary>One point of an <see cref="ElevationProfile"/>: how far along the walk it is and how high it is.</summary>
/// <param name="DistanceMeters">Distance walked since the first sample, in meters.</param>
/// <param name="ElevationMeters">Smoothed elevation in meters, as reported by the device.</param>
public readonly record struct ElevationSample(double DistanceMeters, double ElevationMeters);

/// <summary>
/// The elevation of a walk plotted against the distance walked: the first sample is the start of the walk and the
/// last is its end (or the current position while it is still being recorded).
/// </summary>
/// <remarks>
/// <para>
/// GPS altitude is noisy, so the elevations are smoothed with a short moving average, and
/// <see cref="MinMeters"/> and <see cref="MaxMeters"/> are taken from the smoothed values.
/// Very long walks are thinned to at most <see cref="MaxSamples"/> samples to keep drawing cheap; the first and last
/// samples are always kept.
/// </para>
/// <para>
/// Elevations are exactly what the device reports. On some platforms (notably Android) that is the height above the
/// WGS84 ellipsoid rather than above sea level, so absolute values can be offset by tens of meters while the
/// ups and downs along the walk are still right.
/// </para>
/// </remarks>
/// <param name="Samples">The plotted samples, in walking order.</param>
/// <param name="MinMeters">The lowest smoothed elevation, in meters.</param>
/// <param name="MaxMeters">The highest smoothed elevation, in meters.</param>
/// <param name="TotalDistanceMeters">The distance walked between the first and the last sample, in meters.</param>
/// <param name="GainMeters">The total smoothed ascent across the walked stretches, in meters.</param>
/// <param name="LossMeters">The total smoothed descent across the walked stretches, in meters (non-negative).</param>
/// <param name="RecentTrend">Whether the walk has recently been climbing, descending or steady over <see cref="TrendWindowMeters"/>.</param>
public sealed record ElevationProfile(
    IReadOnlyList<ElevationSample> Samples,
    double MinMeters,
    double MaxMeters,
    double TotalDistanceMeters,
    double GainMeters = 0,
    double LossMeters = 0,
    ElevationTrend RecentTrend = ElevationTrend.None)
{
    /// <summary>The fewest altitude readings needed to draw a profile.</summary>
    public const int MinSamples = 2;

    /// <summary>The most samples a profile keeps.</summary>
    public const int MaxSamples = 300;

    /// <summary>How far back (in meters walked) <see cref="RecentTrend"/> compares the current elevation.</summary>
    public const double TrendWindowMeters = 50;

    /// <summary>Minimum smoothed elevation change (in meters) over <see cref="TrendWindowMeters"/> to report up or down instead of steady.</summary>
    public const double TrendThresholdMeters = 2;

    /// <summary>How many neighbours on each side are averaged into a sample when smoothing.</summary>
    const int SmoothingRadius = 2;

    /// <summary>The profile of a walk with no usable altitude data.</summary>
    public static ElevationProfile Empty { get; } = new([], 0, 0, 0);

    /// <summary>True when there are enough readings to draw a profile.</summary>
    public bool HasData => Samples.Count >= MinSamples;

    /// <summary>The net elevation change across the walked stretches (<see cref="GainMeters"/> minus <see cref="LossMeters"/>), in meters.</summary>
    public double NetChangeMeters => GainMeters - LossMeters;

    /// <summary>
    /// Builds the profile of a track. Points without an altitude (or with a non-finite one) are skipped, but the
    /// distance they cover still counts. The gaps of a resumed walk (see <see cref="WalkSummary.ResumeIndexes"/>) cover
    /// no distance and contribute no gain or loss: the elevation just steps where the walk picks up again, and neither
    /// side of a gap is smoothed into the other. Returns <see cref="Empty"/> when fewer than <see cref="MinSamples"/>
    /// points have an altitude.
    /// </summary>
    public static ElevationProfile From(IReadOnlyList<Location> points, IReadOnlyList<int>? resumeIndexes = null)
    {
        ArgumentNullException.ThrowIfNull(points);

        var distances = new List<double>();
        var smoothed = new List<double>();
        var traveled = 0.0;
        var gain = 0.0;
        var loss = 0.0;
        List<double>? lastSectionDistances = null;
        double[]? lastSectionSmoothed = null;

        foreach (var section in TrackSections.Split(points, resumeIndexes).Walked)
        {
            var sectionDistances = new List<double>();
            var sectionElevations = new List<double>();
            Location? previous = null;

            foreach (var point in section)
            {
                if (previous is not null)
                    traveled += previous.DistanceMetersTo(point);

                previous = point;

                if (point.Altitude is { } altitude && double.IsFinite(altitude))
                {
                    distances.Add(traveled);
                    sectionDistances.Add(traveled);
                    sectionElevations.Add(altitude);
                }
            }

            var sectionSmoothed = Smooth(sectionElevations);
            for (var i = 1; i < sectionSmoothed.Length; i++)
            {
                var delta = sectionSmoothed[i] - sectionSmoothed[i - 1];
                if (delta > 0)
                    gain += delta;
                else if (delta < 0)
                    loss -= delta;
            }

            if (sectionSmoothed.Length > 0)
            {
                lastSectionDistances = sectionDistances;
                lastSectionSmoothed = sectionSmoothed;
            }

            smoothed.AddRange(sectionSmoothed);
        }

        if (smoothed.Count < MinSamples)
            return Empty;

        var originDistance = distances[0];

        var indices = SampleIndices(smoothed.Count);
        var samples = new ElevationSample[indices.Length];
        var min = double.PositiveInfinity;
        var max = double.NegativeInfinity;

        for (var i = 0; i < indices.Length; i++)
        {
            var index = indices[i];
            var elevation = smoothed[index];

            samples[i] = new ElevationSample(distances[index] - originDistance, elevation);
            min = Math.Min(min, elevation);
            max = Math.Max(max, elevation);
        }

        var trend = ComputeRecentTrend(lastSectionDistances!, lastSectionSmoothed!);

        return new ElevationProfile(samples, min, max, samples[^1].DistanceMeters, gain, loss, trend);
    }

    /// <summary>
    /// Compares the latest smoothed elevation in the final walked stretch against the smoothed elevation
    /// <see cref="TrendWindowMeters"/> earlier in that same stretch (linearly interpolated when needed), so resume
    /// gaps never manufacture a climb or descent.
    /// </summary>
    static ElevationTrend ComputeRecentTrend(List<double> sectionDistances, double[] sectionSmoothed)
    {
        if (sectionSmoothed.Length < 2)
            return ElevationTrend.Steady;

        var currentDistance = sectionDistances[^1];
        var currentElevation = sectionSmoothed[^1];
        var targetDistance = currentDistance - TrendWindowMeters;

        double referenceElevation;
        if (sectionDistances[0] >= targetDistance)
        {
            referenceElevation = sectionSmoothed[0];
        }
        else
        {
            var i = sectionDistances.Count - 2;
            while (i > 0 && sectionDistances[i] > targetDistance)
                i--;

            var d0 = sectionDistances[i];
            var d1 = sectionDistances[i + 1];
            var span = d1 - d0;
            var t = span > 0 ? (targetDistance - d0) / span : 0;
            referenceElevation = sectionSmoothed[i] + t * (sectionSmoothed[i + 1] - sectionSmoothed[i]);
        }

        var delta = currentElevation - referenceElevation;
        if (delta >= TrendThresholdMeters)
            return ElevationTrend.Up;
        if (delta <= -TrendThresholdMeters)
            return ElevationTrend.Down;

        return ElevationTrend.Steady;
    }

    /// <summary>A centered moving average; the window shrinks at both ends so the first and last samples stay anchored.</summary>
    static double[] Smooth(List<double> values)
    {
        var smoothed = new double[values.Count];

        for (var i = 0; i < values.Count; i++)
        {
            var from = Math.Max(0, i - SmoothingRadius);
            var to = Math.Min(values.Count - 1, i + SmoothingRadius);

            var sum = 0.0;
            for (var j = from; j <= to; j++)
                sum += values[j];

            smoothed[i] = sum / (to - from + 1);
        }

        return smoothed;
    }

    /// <summary>The indices to keep: all of them, or <see cref="MaxSamples"/> evenly spread ones including the first and last.</summary>
    static int[] SampleIndices(int count)
    {
        if (count <= MaxSamples)
            return [.. Enumerable.Range(0, count)];

        var indices = new int[MaxSamples];
        for (var i = 0; i < MaxSamples; i++)
            indices[i] = (int)Math.Round(i * (count - 1.0) / (MaxSamples - 1));

        return indices;
    }
}
