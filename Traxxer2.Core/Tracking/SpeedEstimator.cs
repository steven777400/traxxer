using Microsoft.Maui.Devices.Sensors;

namespace Traxxer2.Core.Tracking;

/// <summary>
/// Works out the current speed from the most recent fixes. Prefers the speed the device reports for the latest
/// fix and otherwise averages the distance covered over <see cref="TrackingOptions.SpeedWindow"/>. Has no platform
/// dependencies; "how long ago" comes from the injected <see cref="TimeProvider"/>.
/// Not thread-safe: callers are expected to use it from a single (UI) thread.
/// </summary>
public sealed class SpeedEstimator
{
    readonly TrackingOptions _options;
    readonly TimeProvider _timeProvider;
    readonly List<Location> _recent = [];

    long? _lastReceivedAt;

    public SpeedEstimator(TrackingOptions options, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _options = options;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// The current speed in meters per second, or null when it is unknown: no fix yet, the latest fix is older than
    /// <see cref="TrackingOptions.SpeedStaleAfter"/>, or the speed is below
    /// <see cref="TrackingOptions.StationarySpeedMetersPerSecond"/> (standing still).
    /// </summary>
    public double? MetersPerSecond
    {
        get
        {
            if (_lastReceivedAt is not { } receivedAt || _recent.Count == 0)
                return null;

            if (_timeProvider.GetElapsedTime(receivedAt) > _options.SpeedStaleAfter)
                return null;

            var speed = ReportedSpeed(_recent[^1]) ?? SpeedOverWindow();

            return speed is { } value && value >= _options.StationarySpeedMetersPerSecond ? value : null;
        }
    }

    /// <summary>Forgets everything and starts again from <paramref name="start"/>.</summary>
    public void Reset(Location start)
    {
        ArgumentNullException.ThrowIfNull(start);

        Clear();
        Add(start);
    }

    /// <summary>Records a fix that was not rejected, including one that did not extend the track.</summary>
    public void Add(Location fix)
    {
        ArgumentNullException.ThrowIfNull(fix);

        _recent.Add(fix);

        // Keep at least two fixes so that sparse updates can still produce a speed.
        while (_recent.Count > 2 && fix.Timestamp - _recent[0].Timestamp > _options.SpeedWindow)
            _recent.RemoveAt(0);

        _lastReceivedAt = _timeProvider.GetTimestamp();
    }

    public void Clear()
    {
        _recent.Clear();
        _lastReceivedAt = null;
    }

    static double? ReportedSpeed(Location fix) =>
        fix.Speed is { } speed && double.IsFinite(speed) && speed >= 0 ? speed : null;

    double? SpeedOverWindow()
    {
        if (_recent.Count < 2)
            return null;

        var oldest = _recent[0];
        var newest = _recent[^1];

        var seconds = (newest.Timestamp - oldest.Timestamp).TotalSeconds;
        return seconds > 0 ? oldest.DistanceMetersTo(newest) / seconds : null;
    }
}
