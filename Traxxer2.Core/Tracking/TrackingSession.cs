using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Tracking.Filters;

namespace Traxxer2.Core.Tracking;

/// <summary>
/// Pure state holder for one walk: accepted points, the stops, accumulated distance and elapsed time.
/// Has no platform dependencies; time comes from the injected <see cref="TimeProvider"/>.
/// Not thread-safe: callers are expected to use it from a single (UI) thread.
/// </summary>
public sealed class TrackingSession
{
    readonly LocationFilterPipeline _filters;
    readonly TimeProvider _timeProvider;
    readonly TrackingOptions _options;
    readonly SpeedEstimator _speed;
    readonly StopDetector _stopDetector;
    readonly KnotDetector _knotDetector;
    readonly ReturnToStartDetector _returnToStartDetector;
    readonly List<Location> _points = [];
    readonly List<WalkStop> _stops = [];
    readonly List<int> _resumeIndexes = [];

    Location? _lastAccepted;
    long? _runningSince;
    TimeSpan _accumulated;

    // The walk this one continues, or null for a walk that started from scratch.
    WalkSummary? _resumedFrom;

    // How many points at the front of the track are never taken back: the start, or for a resumed walk everything it
    // already had plus the point it was resumed at.
    int _protectedPointCount;

    // The earliest track point a knot can start at: it is kept, and nothing before it is taken back. It is the last
    // protected point, or the point the latest stop began at, so a knot never reaches back past either.
    int _knotFloor;

    // True right after a stop begins: the track point the user stopped at is certainly real, so it is not tested as a
    // GPS spike when the user sets off again (a stop at the turning point of an out-and-back would look like one).
    bool _lastPointConfirmed;

    ReturnRoute? _cachedReturnRoute;
    int _cachedReturnRouteVersion = -1;

    // options is optional so existing callers keep working with the defaults.
    public TrackingSession(LocationFilterPipeline filters, TimeProvider timeProvider, TrackingOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(filters);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _filters = filters;
        _timeProvider = timeProvider;
        _options = options ?? new TrackingOptions();
        _speed = new SpeedEstimator(_options, _timeProvider);
        _stopDetector = new StopDetector(_options);
        _knotDetector = new KnotDetector(_options);
        _returnToStartDetector = new ReturnToStartDetector(_options);
    }

    public Guid Id { get; private set; }

    public DateTimeOffset? StartedAt { get; private set; }

    /// <summary>True between <see cref="Start"/> and <see cref="Stop"/>.</summary>
    public bool IsActive { get; private set; }

    public double TotalMeters { get; private set; }

    public IReadOnlyList<Location> Points => _points;

    /// <summary>
    /// The places where the user stood still or loitered long enough to count as a stop (see <see cref="StopDetector"/>),
    /// oldest first. While a stop is under way it is the last entry, with its duration so far. Stays readable after
    /// <see cref="Stop"/>.
    /// </summary>
    public IReadOnlyList<WalkStop> Stops => _stops;

    /// <summary>
    /// Indexes into <see cref="Points"/> of the first point recorded after each time the walk was resumed, oldest first
    /// (see <see cref="WalkSummary.ResumeIndexes"/>). Stays readable after <see cref="Stop"/>.
    /// </summary>
    public IReadOnlyList<int> ResumeIndexes => _resumeIndexes;

    /// <summary>True while the walk is active and the user is standing still or loitering; their motion then counts for nothing.</summary>
    public bool IsStopped => IsActive && _stopDetector.IsStopped;

    /// <summary>
    /// True while the walk is active and the user has walked away from the start and returned to it (see
    /// <see cref="ReturnToStartDetector"/>).
    /// </summary>
    public bool HasReturnedToStart => IsActive && _returnToStartDetector.HasReturned;

    /// <summary>
    /// Changes whenever the track or the stops change (a point was added or removed, or a stop began), so callers
    /// can tell cheaply whether there is anything new to draw.
    /// </summary>
    public int Version { get; private set; }

    /// <summary>
    /// The current speed in meters per second while the walk is active, or null when it is unknown (standing still or
    /// loitering, no recent fix, or the walk is not active).
    /// </summary>
    public double? CurrentSpeedMetersPerSecond => IsActive && !IsStopped ? _speed.MetersPerSecond : null;

    public TimeSpan Elapsed =>
        _runningSince is { } since ? _accumulated + _timeProvider.GetElapsedTime(since) : _accumulated;

    /// <summary>
    /// The shortest way back to the start along the path walked so far, cached until <see cref="Version"/> changes.
    /// Returns <see cref="ReturnRoute.Empty"/> when the track has fewer than two points.
    /// </summary>
    public ReturnRoute GetReturnRoute()
    {
        if (_cachedReturnRoute is null || _cachedReturnRouteVersion != Version)
        {
            _cachedReturnRoute = ReturnRouteFinder.Find(_points, _options);
            _cachedReturnRouteVersion = Version;
        }

        return _cachedReturnRoute;
    }

    /// <summary>
    /// Estimates the distance, duration and local arrival time for <see cref="GetReturnRoute"/>, or null when there
    /// is no return route yet (fewer than two points).
    /// </summary>
    public ReturnEstimate? EstimateReturn()
    {
        var route = GetReturnRoute();
        if (route.Points.Count == 0)
            return null;

        var duration = ReturnTimeEstimator.Estimate(route.Meters, TotalMeters, Elapsed, _stops, _options);
        var arrival = TimeZoneInfo.ConvertTime(_timeProvider.GetUtcNow() + duration, _timeProvider.LocalTimeZone);
        return new ReturnEstimate(route.Meters, duration, arrival);
    }

    /// <summary>Begins the walk. <paramref name="startLocation"/> becomes the first track point.</summary>
    public void Start(Location startLocation)
    {
        ArgumentNullException.ThrowIfNull(startLocation);

        Begin(startLocation, previous: null);
    }

    /// <summary>
    /// Begins the walk again as the continuation of <paramref name="previous"/>. The walk keeps its id, start time, name,
    /// track, stops, distance and elapsed time, and <paramref name="resumeLocation"/> is appended as the next track
    /// point. The way from the walk's last point to <paramref name="resumeLocation"/>, and the time that passed in
    /// between, count for nothing; that gap is recorded in <see cref="ResumeIndexes"/>. <see cref="Stop"/> then returns
    /// the whole walk, so saving it replaces the earlier one. A name the user chose is kept, while an automatic one is
    /// marked as pending so it is chosen again for the longer walk.
    /// </summary>
    public void Resume(WalkSummary previous, Location resumeLocation)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(resumeLocation);

        Begin(resumeLocation, previous);
    }

    void Begin(Location startLocation, WalkSummary? previous)
    {
        if (IsActive)
            throw new InvalidOperationException("The session is already active.");

        Id = previous?.Id ?? Guid.NewGuid();
        StartedAt = previous?.StartedAt ?? _timeProvider.GetLocalNow();
        ApplyLocalOffset(startLocation);
        TotalMeters = previous?.DistanceMeters ?? 0;
        _accumulated = previous?.Duration ?? TimeSpan.Zero;
        _resumedFrom = previous;
        _points.Clear();
        _stops.Clear();
        _resumeIndexes.Clear();
        if (previous is not null)
        {
            _points.AddRange(previous.Points);
            _stops.AddRange(previous.Stops);
            _resumeIndexes.AddRange(TrackSections.ValidIndexes(previous.Points.Count, previous.ResumeIndexes));

            // The resume location is appended after the earlier points, so the segment joining them is the gap.
            if (previous.Points.Count > 0)
                _resumeIndexes.Add(previous.Points.Count);
        }

        _protectedPointCount = _points.Count + 1;
        _knotFloor = _protectedPointCount - 1;
        _stopDetector.Reset();
        _knotDetector.Reset();
        _lastPointConfirmed = false;
        _cachedReturnRoute = null;
        _cachedReturnRouteVersion = -1;
        Version++;

        _lastAccepted = startLocation;
        _points.Add(startLocation);
        _speed.Reset(startLocation);
        _stopDetector.Add(startLocation);
        _returnToStartDetector.Start(_points[0]);
        if (previous is not null && previous.Points.Count > 0)
            _returnToStartDetector.Add(startLocation);

        _runningSince = _timeProvider.GetTimestamp();
        IsActive = true;
    }

    /// <summary>
    /// Evaluates a new fix against the filters and, if accepted, extends the track and distance.
    /// When the new fix shows that the previous track point was a GPS spike (see <see cref="SpikeDetector"/>),
    /// that point is removed from the track and distance first.
    /// When the user has stayed in a limited area long enough to count as a stop (see <see cref="StopDetector"/>), the
    /// track points and distance gathered since arriving are taken back and a <see cref="WalkStop"/> is recorded; for
    /// as long as the stop lasts, fixes only move the position marker (<see cref="LocationDecision.UpdatePositionOnly"/>).
    /// When the end of the track winds about a small area far more than any real path would (see
    /// <see cref="KnotDetector"/>), that knot of GPS jitter is taken back the same way, without marking a stop, and fixes
    /// only move the position marker until the user leaves it.
    /// Returns <see cref="LocationDecision.Reject"/> when the session is not active.
    /// </summary>
    public LocationDecision Process(Location location)
    {
        ArgumentNullException.ThrowIfNull(location);

        if (!IsActive)
            return LocationDecision.Reject;

        ApplyLocalOffset(location);
        var decision = _filters.Evaluate(location, _lastAccepted);
        if (decision == LocationDecision.Reject)
            return decision;

        // Fixes that only move the marker (standing still) still tell us how fast the user is going.
        _speed.Add(location);
        _returnToStartDetector.Add(location);

        var wasStopped = _stopDetector.IsStopped;
        _stopDetector.Add(location);

        if (_stopDetector.Current is { } stop)
        {
            if (wasStopped)
                _stops[^1] = stop;
            else
                BeginStop(stop, _stopDetector.ContinuesPreviousStop);

            return LocationDecision.UpdatePositionOnly;
        }

        if (_knotDetector.IsInKnot && _knotDetector.Absorb(location))
            return LocationDecision.UpdatePositionOnly;

        if (decision == LocationDecision.AddToTrack)
        {
            if (_lastPointConfirmed)
                _lastPointConfirmed = false;
            else
                RemoveLastPointIfSpike(location);

            if (_lastAccepted is not null)
                TotalMeters += _lastAccepted.DistanceMetersTo(location);

            _lastAccepted = location;
            _points.Add(location);
            Version++;

            if (TakeBackKnot())
                return LocationDecision.UpdatePositionOnly;
        }

        return decision;
    }

    // When the track now ends in a knot, the user has been going round in a small area since its first point, so the
    // rest of it (the new point included) is taken back, as when a stop begins. The first point stays, and is not tested
    // as a spike when the user leaves, for the same reason as a stop's.
    bool TakeBackKnot()
    {
        var start = _knotDetector.Find(_points, _knotFloor);
        if (start < 0)
            return false;

        TakeBackTo(start);
        return true;
    }

    // The user has been going nowhere since stop.StartedAt, so whatever that wandering added to the track (GPS drift,
    // tight circles) is taken back. The point the user arrived at stays; the protected points always do. A stop that
    // continues the previous one starts where that one did, so the wandering in between goes too.
    void BeginStop(WalkStop stop, bool continuesPrevious)
    {
        var keep = _points.Count - 1;
        while (keep >= _protectedPointCount && _points[keep].Timestamp > stop.StartedAt)
            keep--;

        TakeBackTo(keep);

        // The stop takes over from any knot the user was in, and a later knot does not reach back past where it began.
        _knotDetector.Reset();
        _knotFloor = _points.Count - 1;

        if (continuesPrevious)
            _stops[^1] = stop;
        else
            _stops.Add(stop);

        Version++;
    }

    // Removes the track points after index keep, and their distance; the point at keep becomes the last one, not to be
    // tested as a spike when the next point arrives.
    void TakeBackTo(int keep)
    {
        while (_points.Count - 1 > keep)
        {
            TotalMeters -= _points[^2].DistanceMetersTo(_points[^1]);
            _points.RemoveAt(_points.Count - 1);
        }

        TotalMeters = Math.Max(0, TotalMeters);
        _lastAccepted = _points[^1];
        _lastPointConfirmed = true;
    }

    // The protected points are never removed: a spike needs a point before it, and the start (or the point a walk was
    // resumed at) is the user's real position.
    void RemoveLastPointIfSpike(Location next)
    {
        if (_points.Count <= _protectedPointCount)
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
        _stopDetector.Reset();
        _knotDetector.Reset();
        _returnToStartDetector.Reset();

        return new WalkSummary(Id, StartedAt!.Value, _accumulated, TotalMeters, _points.ToArray())
        {
            Name = _resumedFrom?.Name,
            NameIsAutomatic = _resumedFrom?.NameIsAutomatic ?? false,

            // An automatic name described the walk as it was before it grew, so it is looked up again; a name the user chose stays.
            NamePending = _resumedFrom?.NameIsAutomatic ?? false,
            Stops = _stops.ToArray(),
            ResumeIndexes = _resumeIndexes.ToArray(),
        };
    }

    void ApplyLocalOffset(Location location) =>
        location.Timestamp = TimeZoneInfo.ConvertTime(location.Timestamp, _timeProvider.LocalTimeZone);
}
