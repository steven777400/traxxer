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
/// GPS altitude is noisy, so the plotted elevations are smoothed with a short moving average, and
/// <see cref="MinMeters"/> and <see cref="MaxMeters"/> are taken from the smoothed values.
/// Very long walks are thinned to at most <see cref="MaxSamples"/> samples to keep drawing cheap; the first and last
/// samples are always kept.
/// </para>
/// <para>
/// <see cref="GainMeters"/> and <see cref="LossMeters"/> use a dedicated noise-resistant pipeline per walked stretch:
/// low-confidence vertical readings are dropped, stationary clusters are collapsed to their median elevation,
/// post-pause GPS reacquisition transients and Hampel outliers are discarded, the elevation is smoothed by distance
/// walked (so the result does not inflate with denser sampling), and peak-valley hysteresis ignores ripples smaller
/// than <see cref="GainLossThresholdMeters"/>.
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
/// <param name="GainMeters">The total filtered ascent across the walked stretches, in meters.</param>
/// <param name="LossMeters">The total filtered descent across the walked stretches, in meters (non-negative).</param>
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

    /// <summary>
    /// Minimum smoothed elevation change (in meters) needed to commit a climb or reversal when accumulating
    /// <see cref="GainMeters"/> and <see cref="LossMeters"/>. Smaller ripples are treated as GPS jitter.
    /// </summary>
    public const double GainLossThresholdMeters = 6;

    /// <summary>
    /// Worst vertical accuracy (in meters) accepted into the <see cref="GainMeters"/>/<see cref="LossMeters"/>
    /// calculation when the device reports <see cref="Location.VerticalAccuracy"/>. Readings without a vertical
    /// accuracy are kept.
    /// </summary>
    public const double MaxVerticalAccuracyMeters = 50;

    /// <summary>How many neighbours on each side are averaged into a sample when smoothing the plotted line.</summary>
    const int SmoothingRadius = 2;

    // Gain/loss pipeline parameters (all distance-based so results stay stable across sampling densities).
    const double StationaryRadiusMeters = 2.5;
    const double DuplicatePositionEpsilonMeters = 1e-6;
    const double PauseMinSeconds = 60;
    const double PauseMaxSpeedMetersPerSecond = 0.3;
    const double PostPausePreBaselineDistanceMeters = 15;
    const int PostPausePreBaselineMaxPoints = 3;
    const double PostPauseJumpMeters = 8;
    const double PostPauseSettleDistanceMeters = 45;
    const double OutlierWindowRadiusMeters = 25;
    const double OutlierSigmaThreshold = 3.0;
    const double OutlierMinScaleMeters = 1.5;
    const double MadToSigmaFactor = 1.4826;
    const double GainLossSmoothingSigmaMeters = 25;
    const double GainLossSmoothingCutoffSigmas = 3.0;

    readonly record struct TrackReading(double DistanceMeters, double ElevationMeters, Location Location, DateTimeOffset Timestamp);

    /// <summary>The profile of a walk with no usable altitude data.</summary>
    public static ElevationProfile Empty { get; } = new([], 0, 0, 0);

    /// <summary>True when there are enough readings to draw a profile.</summary>
    public bool HasData => Samples.Count >= MinSamples;

    /// <summary>The vertical difference between the highest and lowest smoothed elevation (<see cref="MaxMeters"/> minus <see cref="MinMeters"/>), in meters.</summary>
    public double RangeMeters => MaxMeters - MinMeters;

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
            var sectionReadings = new List<TrackReading>();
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

                    if (HasAcceptableVerticalAccuracy(point))
                        sectionReadings.Add(new TrackReading(traveled, altitude, point, point.Timestamp));
                }
            }

            var sectionSmoothed = Smooth(sectionElevations);
            var (sectionGain, sectionLoss) = ComputeGainAndLoss(sectionReadings);
            gain += sectionGain;
            loss += sectionLoss;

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

    static bool HasAcceptableVerticalAccuracy(Location point) =>
        point.VerticalAccuracy is not { } accuracy
        || !double.IsFinite(accuracy)
        || accuracy <= MaxVerticalAccuracyMeters;

    /// <summary>
    /// Computes filtered elevation gain and loss for a single continuous walked stretch.
    /// </summary>
    static (double Gain, double Loss) ComputeGainAndLoss(List<TrackReading> readings)
    {
        if (readings.Count < MinSamples)
            return (0, 0);

        var collapsed = CollapseStationary(readings);
        if (collapsed.Count < MinSamples)
            return (0, 0);

        var settled = DiscardPostPauseTransients(collapsed);
        if (settled.Count < MinSamples)
            return (0, 0);

        var cleaned = DiscardOutliers(settled);
        if (cleaned.Count < MinSamples)
            return (0, 0);

        var smoothed = SmoothByDistance(cleaned);
        return AccumulateWithHysteresis(smoothed, GainLossThresholdMeters);
    }

    /// <summary>
    /// Collapses repeated fixes at the same spot and stationary loitering clusters into a single reading with their
    /// median elevation, keeping the cluster's start timestamp so post-pause checks see the full pause duration.
    /// </summary>
    static List<TrackReading> CollapseStationary(List<TrackReading> readings)
    {
        var result = new List<TrackReading>(readings.Count) { readings[0] };
        var clusterAnchor = readings[0].Location;
        var clusterElevations = new List<double> { readings[0].ElevationMeters };
        var previousDistance = readings[0].DistanceMeters;
        var previousTimestamp = readings[0].Timestamp;
        var collapsedDistance = readings[0].DistanceMeters;

        for (var i = 1; i < readings.Count; i++)
        {
            var current = readings[i];
            var stepDistance = current.DistanceMeters - previousDistance;
            var elapsedSeconds = (current.Timestamp - previousTimestamp).TotalSeconds;
            var anchorDistance = clusterAnchor.DistanceMetersTo(current.Location);

            if (stepDistance <= DuplicatePositionEpsilonMeters
                || (anchorDistance < StationaryRadiusMeters && elapsedSeconds > 0))
            {
                clusterElevations.Add(current.ElevationMeters);
                var head = result[^1];
                result[^1] = head with { ElevationMeters = Median(clusterElevations) };
            }
            else
            {
                collapsedDistance += clusterElevations.Count > 1
                    ? clusterAnchor.DistanceMetersTo(current.Location)
                    : stepDistance;

                clusterAnchor = current.Location;
                clusterElevations.Clear();
                clusterElevations.Add(current.ElevationMeters);
                result.Add(current with { DistanceMeters = collapsedDistance });
            }

            previousDistance = current.DistanceMeters;
            previousTimestamp = current.Timestamp;
        }

        return result;
    }

    /// <summary>
    /// Suppresses short GPS altitude jumps immediately after an in-walk pause when the altitude settles back toward
    /// the pre-pause level within <see cref="PostPauseSettleDistanceMeters"/>. True climbs or descents that continue
    /// away from the pre-pause level are preserved.
    /// </summary>
    static List<TrackReading> DiscardPostPauseTransients(List<TrackReading> readings)
    {
        if (readings.Count < 3)
            return readings;

        bool[]? skipped = null;
        var preWindow = new List<double>(PostPausePreBaselineMaxPoints);

        for (var i = 1; i < readings.Count; i++)
        {
            var elapsedSeconds = (readings[i].Timestamp - readings[i - 1].Timestamp).TotalSeconds;
            if (elapsedSeconds < PauseMinSeconds)
                continue;

            var displacement = readings[i - 1].Location.DistanceMetersTo(readings[i].Location);
            if (displacement / elapsedSeconds >= PauseMaxSpeedMetersPerSecond)
                continue;

            preWindow.Clear();
            preWindow.Add(readings[i - 1].ElevationMeters);
            for (var k = i - 2;
                 k >= 0 && preWindow.Count < PostPausePreBaselineMaxPoints
                 && readings[i - 1].DistanceMeters - readings[k].DistanceMeters <= PostPausePreBaselineDistanceMeters;
                 k--)
            {
                preWindow.Add(readings[k].ElevationMeters);
            }

            var preElevation = Median(preWindow);
            var jump = Math.Abs(readings[i].ElevationMeters - preElevation);
            if (jump < PostPauseJumpMeters)
                continue;

            var settledIndex = -1;
            for (var j = i + 1;
                 j < readings.Count
                 && readings[j].DistanceMeters - readings[i].DistanceMeters <= PostPauseSettleDistanceMeters;
                 j++)
            {
                if (Math.Abs(readings[j].ElevationMeters - preElevation) <= 0.5 * jump)
                {
                    settledIndex = j;
                    break;
                }
            }

            if (settledIndex > i)
            {
                skipped ??= new bool[readings.Count];
                for (var m = i; m < settledIndex; m++)
                    skipped[m] = true;
            }
        }

        if (skipped is null)
            return readings;

        var kept = new List<TrackReading>(readings.Count);
        for (var i = 0; i < readings.Count; i++)
        {
            if (!skipped[i])
                kept.Add(readings[i]);
        }

        return kept.Count >= MinSamples ? kept : readings;
    }

    /// <summary>
    /// Distance-windowed Hampel filter (local median + MAD) that discards altitude spikes without distorting steady
    /// slopes of any grade.
    /// </summary>
    /// <remarks>
    /// For each reading at distance <c>d_i</c>, we gather all neighbors within <c>±OutlierWindowRadiusMeters</c> and
    /// compare the reading against robust statistics of that neighborhood:
    /// <list type="number">
    ///   <item>Center: <c>median = median(y_j)</c> (unaffected by a few extreme spikes, unlike the mean).</item>
    ///   <item>Spread: <c>MAD = median(|y_j - median|)</c>, scaled by <c>1.4826 = 1 / Φ⁻¹(0.75)</c> so it estimates the
    ///   standard deviation <c>σ</c> of normally distributed noise, floored at <see cref="OutlierMinScaleMeters"/> so
    ///   flat stretches with zero MAD do not reject ordinary 1 m GPS quantization.</item>
    ///   <item>Acceptance test: keep the point if <c>|y_i - median| ≤ OutlierSigmaThreshold * σ</c>.</item>
    /// </list>
    /// </remarks>
    static List<TrackReading> DiscardOutliers(List<TrackReading> readings)
    {
        if (readings.Count < 3)
            return readings;

        var kept = new List<TrackReading>(readings.Count);
        var window = new List<double>();
        var deviations = new List<double>();
        var left = 0;
        var right = 0;

        for (var i = 0; i < readings.Count; i++)
        {
            // Advance the sliding distance window [left..right] so it covers [d_i - R, d_i + R] in O(n) total time.
            var di = readings[i].DistanceMeters;
            while (left < i && di - readings[left].DistanceMeters > OutlierWindowRadiusMeters)
                left++;
            while (right + 1 < readings.Count && readings[right + 1].DistanceMeters - di <= OutlierWindowRadiusMeters)
                right++;

            // Need at least 3 points in the neighborhood to distinguish an outlier from its peers.
            var count = right - left + 1;
            if (count < 3)
            {
                kept.Add(readings[i]);
                continue;
            }

            window.Clear();
            for (var j = left; j <= right; j++)
                window.Add(readings[j].ElevationMeters);

            var median = Median(window);

            // Compute the Median Absolute Deviation (MAD) around the local median.
            deviations.Clear();
            for (var j = 0; j < window.Count; j++)
                deviations.Add(Math.Abs(window[j] - median));

            var mad = Median(deviations);

            // Convert MAD to a Gaussian-equivalent standard deviation (1.4826 * MAD), floored so a flat
            // section (MAD == 0) still tolerates normal GPS noise.
            var scale = Math.Max(MadToSigmaFactor * mad, OutlierMinScaleMeters);

            // Reject points further than OutlierSigmaThreshold (3σ) from the local median.
            if (Math.Abs(readings[i].ElevationMeters - median) <= OutlierSigmaThreshold * scale)
                kept.Add(readings[i]);
        }

        return kept.Count >= MinSamples ? kept : readings;
    }

    /// <summary>
    /// Distance-weighted Gaussian local linear regression (degree-1 LOESS): eliminates GPS altitude jitter
    /// independently of fix spacing while preserving linear climbs and descents right up to both endpoints without
    /// boundary flattening.
    /// </summary>
    /// <remarks>
    /// A plain moving average or Gaussian kernel pulls the start and end of a steady climb toward the middle of the
    /// window, systematically losing elevation. Fitting a local straight line <c>y(u) ≈ a + b·u</c> around each
    /// point (where <c>u = (d_j - d_i) / σ</c>) and taking its intercept <c>a = y(0)</c> reproduces any linear slope
    /// exactly—even at the first and last points—while still averaging out noise.
    /// </remarks>
    static double[] SmoothByDistance(List<TrackReading> readings)
    {
        var n = readings.Count;
        var smoothed = new double[n];
        if (n < 2)
        {
            if (n == 1)
                smoothed[0] = readings[0].ElevationMeters;
            return smoothed;
        }

        // Trapezoidal distance weights: each sample represents the trail span halfway to its previous and next
        // neighbors (Δd_i = 0.5 * (prevStep + nextStep)). Weighting the fit by Δd_i approximates a continuous
        // integral over distance so a burst of closely spaced fixes cannot out-vote sparser fixes.
        var spacingWeights = new double[n];
        for (var i = 0; i < n; i++)
        {
            var prevStep = i > 0
                ? readings[i].DistanceMeters - readings[i - 1].DistanceMeters
                : readings[1].DistanceMeters - readings[0].DistanceMeters;
            var nextStep = i + 1 < n
                ? readings[i + 1].DistanceMeters - readings[i].DistanceMeters
                : readings[n - 1].DistanceMeters - readings[n - 2].DistanceMeters;

            spacingWeights[i] = Math.Max(0.5 * (prevStep + nextStep), DuplicatePositionEpsilonMeters);
        }

        // Beyond ±3σ the Gaussian kernel exp(-0.5 * u²) is below 0.011, so truncating the sliding window at 3σ
        // gives virtually identical results in O(n) time instead of O(n²).
        var cutoff = GainLossSmoothingCutoffSigmas * GainLossSmoothingSigmaMeters;
        var left = 0;
        var right = 0;

        for (var i = 0; i < n; i++)
        {
            var di = readings[i].DistanceMeters;
            while (left < i && di - readings[left].DistanceMeters > cutoff)
                left++;
            while (right + 1 < n && readings[right + 1].DistanceMeters - di <= cutoff)
                right++;

            // Accumulate the 2×2 weighted least-squares normal equations for minimizing Σ w_j (a + b·u_j - y_j)²:
            //   [ s0  s1 ] [ a ] = [ t0 ]      where  s0 = Σ w_j,    s1 = Σ w_j·u_j,  s2 = Σ w_j·u_j²
            //   [ s1  s2 ] [ b ]   [ t1 ]             t0 = Σ w_j·y_j,                 t1 = Σ w_j·u_j·y_j
            // Scaling offset u = (d_j - d_i) / σ keeps the moments dimensionless and well-conditioned.
            double s0 = 0, s1 = 0, s2 = 0, t0 = 0, t1 = 0;
            for (var j = left; j <= right; j++)
            {
                var u = (readings[j].DistanceMeters - di) / GainLossSmoothingSigmaMeters;
                var w = Math.Exp(-0.5 * u * u) * spacingWeights[j];
                var y = readings[j].ElevationMeters;

                s0 += w;
                s1 += w * u;
                s2 += w * u * u;
                t0 += w * y;
                t1 += w * u * y;
            }

            // Solve for the intercept a = y(0) via Cramer's rule: a = (s2·t0 - s1·t1) / (s0·s2 - s1²).
            // If the window contains effectively only one distinct distance (determinant near zero), the slope b
            // is undetermined, so fall back to the weighted average t0 / s0.
            var det = s0 * s2 - s1 * s1;
            if (det > 1e-9 * s0 * s0)
                smoothed[i] = (s2 * t0 - s1 * t1) / det;
            else if (s0 > 0)
                smoothed[i] = t0 / s0;
            else
                smoothed[i] = readings[i].ElevationMeters;
        }

        return smoothed;
    }

    /// <summary>
    /// Peak-valley hysteresis deadband: credits full valley-to-peak climbs and peak-to-valley descents once a leg
    /// commits by at least <paramref name="thresholdMeters"/>, ignoring smaller reversals.
    /// </summary>
    /// <remarks>
    /// Rather than applying a deadband to every consecutive pair of points (which would drop gentle climbs) or
    /// subtracting the threshold from every climb, this state machine tracks the active directional leg from its
    /// starting turning point (<c>anchor</c>) to its furthest extreme (<c>high</c> while climbing, <c>low</c> while
    /// descending). Reversals smaller than <paramref name="thresholdMeters"/> do not end the leg; once a reversal
    /// reaches <paramref name="thresholdMeters"/>, the previous peak or valley is confirmed, its full height
    /// (<c>high - anchor</c> or <c>anchor - low</c>) is credited, and a new leg starts in the opposite direction.
    /// </remarks>
    static (double Gain, double Loss) AccumulateWithHysteresis(double[] elevations, double thresholdMeters)
    {
        if (elevations.Length < 2)
            return (0, 0);

        var gain = 0.0;
        var loss = 0.0;
        var direction = 0; // 0 = undecided, +1 = climbing, -1 = descending
        var low = elevations[0];    // Lowest point seen since the last peak (or start)
        var high = elevations[0];   // Highest point seen since the last valley (or start)
        var anchor = elevations[0]; // Confirmed valley (when climbing) or peak (when descending) starting the current leg

        for (var i = 1; i < elevations.Length; i++)
        {
            var e = elevations[i];

            if (direction == 0)
            {
                // Still inside the initial deadband: track both extremes until the walk moves at least
                // thresholdMeters away from one of them, which locks in the initial direction and anchor.
                if (e < low)
                    low = e;
                if (e > high)
                    high = e;

                if (e - low >= thresholdMeters)
                {
                    direction = 1;
                    anchor = low;
                    high = e;
                }
                else if (high - e >= thresholdMeters)
                {
                    direction = -1;
                    anchor = high;
                    low = e;
                }
            }
            else if (direction > 0)
            {
                // Climbing leg: push the running peak upward; ignore dips smaller than thresholdMeters.
                // Once elevation falls at least thresholdMeters below high, confirm that peak, credit the
                // full valley-to-peak climb, and switch to a descending leg anchored at that peak.
                if (e > high)
                {
                    high = e;
                }
                else if (high - e >= thresholdMeters)
                {
                    gain += high - anchor;
                    direction = -1;
                    anchor = high;
                    low = e;
                }
            }
            else
            {
                // Descending leg (mirror of climbing): push the running valley downward; ignore bounces smaller
                // than thresholdMeters. Once elevation rises at least thresholdMeters above low, confirm that
                // valley, credit the full peak-to-valley descent, and switch to a climbing leg anchored there.
                if (e < low)
                {
                    low = e;
                }
                else if (e - low >= thresholdMeters)
                {
                    loss += anchor - low;
                    direction = 1;
                    anchor = low;
                    high = e;
                }
            }
        }

        // Flush the final in-progress leg so a walk ending at a peak or valley credits its full climb or descent.
        if (direction > 0)
            gain += high - anchor;
        else if (direction < 0)
            loss += anchor - low;

        return (gain, loss);
    }

    static double Median(List<double> values)
    {
        var copy = values.ToArray();
        Array.Sort(copy);
        var mid = copy.Length / 2;
        return copy.Length % 2 == 1 ? copy[mid] : 0.5 * (copy[mid - 1] + copy[mid]);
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
