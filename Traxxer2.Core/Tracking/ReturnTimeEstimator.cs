namespace Traxxer2.Core.Tracking;

/// <summary>Estimates how long the way back to the start of a walk will take.</summary>
public static class ReturnTimeEstimator
{
    /// <summary>
    /// The time to cover <paramref name="routeMeters"/> at the average moving speed of the walk so far: the distance
    /// walked over the elapsed time without the time spent stopped. While the walk has not been moving for
    /// <see cref="TrackingOptions.ReturnMinMovingTime"/> yet, or its average is no faster than standing still, the pace
    /// of <see cref="TrackingOptions.ReturnFallbackSpeedMetersPerSecond"/> is used instead.
    /// </summary>
    /// <param name="routeMeters">The length of the way back.</param>
    /// <param name="walkedMeters">The distance walked so far.</param>
    /// <param name="elapsed">The time since the walk began, stops included.</param>
    /// <param name="stops">The stops of the walk; the time spent at them is not moving time.</param>
    /// <param name="options">Speeds and times to use, or null for the defaults.</param>
    public static TimeSpan Estimate(
        double routeMeters,
        double walkedMeters,
        TimeSpan elapsed,
        IReadOnlyList<WalkStop> stops,
        TrackingOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(stops);

        if (routeMeters <= 0)
            return TimeSpan.Zero;

        options ??= new TrackingOptions();

        var moving = elapsed;
        foreach (var stop in stops)
            moving -= stop.Duration;

        var speed = options.ReturnFallbackSpeedMetersPerSecond;
        if (moving >= options.ReturnMinMovingTime && moving > TimeSpan.Zero)
        {
            var average = walkedMeters / moving.TotalSeconds;
            if (average >= options.StationarySpeedMetersPerSecond)
                speed = average;
        }

        return TimeSpan.FromSeconds(routeMeters / speed);
    }
}
