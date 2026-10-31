using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Tracking.Filters;

namespace Traxxer2.Core.Tracking;

/// <summary>
/// Pure state holder for one walk: accepted points, accumulated distance and elapsed time.
/// Has no platform dependencies; time comes from the injected <see cref="TimeProvider"/>.
/// Not thread-safe: callers are expected to use it from a single (UI) thread.
/// </summary>
public sealed class TrackingSession
{
    readonly LocationFilterPipeline _filters;
    readonly TimeProvider _timeProvider;
    readonly TrackingOptions _options;
    readonly SpeedEstimator _speed;
    readonly List<Location> _points = [];

    Location? _lastAccepted;
    long? _runningSince;
    TimeSpan _accumulated;

    // options is optional so existing callers keep working with the defaults.
    public TrackingSession(LocationFilterPipeline filters, TimeProvider timeProvider, TrackingOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(filters);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _filters = filters;
        _timeProvider = timeProvider;
        _options = options ?? new TrackingOptions();
        _speed = new SpeedEstimator(_options, _timeProvider);
    }

    public Guid Id { get; private set; }

    public DateTimeOffset? StartedAt { get; private set; }

    /// <summary>True between <see cref="Start"/> and <see cref="Stop"/>.</summary>
    public bool IsActive { get; private set; }

    public double TotalMeters { get; private set; }

    public IReadOnlyList<Location> Points => _points;

    /// <summary>
    /// The current speed in meters per second while the walk is active, or null when it is unknown (standing still,
    /// no recent fix, or the walk is not active).
    /// </summary>
    public double? CurrentSpeedMetersPerSecond => IsActive ? _speed.MetersPerSecond : null;

    public TimeSpan Elapsed =>
        _runningSince is { } since ? _accumulated + _timeProvider.GetElapsedTime(since) : _accumulated;

    /// <summary>Begins the walk. <paramref name="startLocation"/> becomes the first track point.</summary>
    public void Start(Location startLocation)
    {
        ArgumentNullException.ThrowIfNull(startLocation);
        if (IsActive)
            throw new InvalidOperationException("The session is already active.");

        Id = Guid.NewGuid();
        StartedAt = _timeProvider.GetUtcNow();
        TotalMeters = 0;
        _accumulated = TimeSpan.Zero;
        _points.Clear();

        _lastAccepted = startLocation;
        _points.Add(startLocation);
        _speed.Reset(startLocation);

        _runningSince = _timeProvider.GetTimestamp();
        IsActive = true;
    }

    /// <summary>
    /// Evaluates a new fix against the filters and, if accepted, extends the track and distance.
    /// When the new fix shows that the previous track point was a GPS spike (see <see cref="SpikeDetector"/>),
    /// that point is removed from the track and distance first.
    /// Returns <see cref="LocationDecision.Reject"/> when the session is not active.
    /// </summary>
    public LocationDecision Process(Location location)
    {
        ArgumentNullException.ThrowIfNull(location);

        if (!IsActive)
            return LocationDecision.Reject;

        var decision = _filters.Evaluate(location, _lastAccepted);

        // Fixes that only move the marker (standing still) still tell us how fast the user is going.
        if (decision != LocationDecision.Reject)
            _speed.Add(location);

        if (decision == LocationDecision.AddToTrack)
        {
            RemoveLastPointIfSpike(location);

            if (_lastAccepted is not null)
                TotalMeters += _lastAccepted.DistanceMetersTo(location);

            _lastAccepted = location;
            _points.Add(location);
        }

        return decision;
    }

    // The start point (index 0) is never removed because a spike needs a point before it.
    void RemoveLastPointIfSpike(Location next)
    {
        if (_points.Count < 2)
            return;

        var a = _points[^2];
        var b = _points[^1];
        if (!SpikeDetector.IsSpike(a, b, next, _options.SpikeMinLegMeters))
            return;

        TotalMeters -= a.DistanceMetersTo(b);
        _points.RemoveAt(_points.Count - 1);
        _lastAccepted = a;
    }

    /// <summary>Ends the walk, freezing elapsed time, and returns its summary.</summary>
    public WalkSummary Stop()
    {
        if (!IsActive)
            throw new InvalidOperationException("The session is not active.");

        _accumulated = Elapsed;
        _runningSince = null;
        IsActive = false;
        _speed.Clear();

        return new WalkSummary(Id, StartedAt!.Value, _accumulated, TotalMeters, _points.ToArray());
    }
}
