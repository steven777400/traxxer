using Microsoft.Maui.Devices.Sensors;

namespace Traxxer2.Core.Tracking;

/// <summary>
/// Spots when the user stands still or loiters in a limited area (for example walking in tight circles): every fix of
/// the last <see cref="TrackingOptions.StopMinDuration"/> lay within <see cref="TrackingOptions.StopRadiusMeters"/> of
/// their common center. Has no platform dependencies and no clock of its own: time comes from the fixes'
/// timestamps. Not thread-safe: callers are expected to use it from a single (UI) thread.
/// </summary>
/// <remarks>
/// While moving, a window of the most recent fixes is kept, shrunk from its old end until all of it fits the radius.
/// Once that window spans the minimum duration a stop begins, centered on the window. The stop goes on while fixes
/// stay within the radius of that center and ends after <see cref="FixesOutsideToLeave"/> fixes in a row beyond it, so
/// a single GPS outlier does not end it.
/// <para>
/// A stop that ends because the user shuffled out of its radius is often followed at once by another one next to it. A
/// stop that begins within <see cref="TrackingOptions.StopMergeDistanceMeters"/> and
/// <see cref="TrackingOptions.StopMergeMaxGap"/> of the one that just ended takes that one up instead: it keeps its
/// start, its duration runs on, and its place is the average of the two, weighted by how long the user stayed in each.
/// </para>
/// </remarks>
public sealed class StopDetector
{
    /// <summary>A stop needs at least this many fixes, so two distant fixes cannot make one.</summary>
    const int MinFixes = 3;

    /// <summary>Consecutive fixes beyond the radius that end a stop.</summary>
    const int FixesOutsideToLeave = 2;

    readonly TrackingOptions _options;
    readonly List<Location> _window = [];
    readonly List<Location> _outside = [];

    // The place the stop under way is held to: where the user is now, which after a merge differs from Current.Location.
    Location? _center;

    // The stop that ended most recently, kept so that a stop beginning right next to it can take it up.
    WalkStop? _ended;

    public StopDetector(TrackingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _options = options;
    }

    /// <summary>True while the user is standing still or loitering and a stop is under way.</summary>
    public bool IsStopped => Current is not null;

    /// <summary>
    /// The stop under way, with its duration so far, or null when there is none. Once a stop ends this is null again;
    /// the caller keeps the last value it saw.
    /// </summary>
    public WalkStop? Current { get; private set; }

    /// <summary>
    /// True when the stop under way began by taking up the stop that ended just before it, so <see cref="Current"/>
    /// replaces that stop instead of being another one. False when there is no stop under way.
    /// </summary>
    public bool ContinuesPreviousStop { get; private set; }

    /// <summary>Forgets everything, including a stop under way.</summary>
    public void Reset()
    {
        _window.Clear();
        _outside.Clear();
        _center = null;
        _ended = null;
        Current = null;
        ContinuesPreviousStop = false;
    }

    /// <summary>Feeds the next fix, in time order.</summary>
    public void Add(Location fix)
    {
        ArgumentNullException.ThrowIfNull(fix);

        if (Current is null)
            AddWhileMoving(fix);
        else
            AddWhileStopped(fix);
    }

    void AddWhileMoving(Location fix)
    {
        // A long silence (signal lost) says nothing about where the user was in between.
        if (_window.Count > 0 && fix.Timestamp - _window[^1].Timestamp > _options.StopMinDuration / 2)
            _window.Clear();

        _window.Add(fix);
        TrimToRadius();

        if (_window.Count < MinFixes || _window[^1].Timestamp - _window[0].Timestamp < _options.StopMinDuration)
            return;

        var center = Centroid(_window);
        var stop = new WalkStop(center, _window[0].Timestamp, _window[^1].Timestamp - _window[0].Timestamp);

        _center = center;
        ContinuesPreviousStop = _ended is not null && IsNextTo(_ended, stop);
        Current = ContinuesPreviousStop ? Join(_ended!, stop) : stop;
        _ended = null;
        _window.Clear();
    }

    /// <summary>Whether <paramref name="next"/> begins close enough, in space and time, to the end of <paramref name="previous"/>.</summary>
    bool IsNextTo(WalkStop previous, WalkStop next) =>
        next.StartedAt - (previous.StartedAt + previous.Duration) <= _options.StopMergeMaxGap
        && next.Location.DistanceMetersTo(previous.Location) <= _options.StopMergeDistanceMeters;

    /// <summary>The stop that lasts from the start of <paramref name="previous"/> to the end of <paramref name="next"/>.</summary>
    static WalkStop Join(WalkStop previous, WalkStop next) =>
        new(
            Blend(previous.Location, previous.Duration.TotalSeconds, next.Location, next.Duration.TotalSeconds),
            previous.StartedAt,
            next.StartedAt + next.Duration - previous.StartedAt);

    void AddWhileStopped(Location fix)
    {
        if (fix.DistanceMetersTo(_center!) <= _options.StopRadiusMeters)
        {
            _outside.Clear();

            var duration = fix.Timestamp - Current!.StartedAt;
            if (duration > Current.Duration)
                Current = Current with { Duration = duration };

            return;
        }

        _outside.Add(fix);
        if (_outside.Count < FixesOutsideToLeave)
            return;

        // The user has left: what they did since then is the start of the next window.
        _window.Clear();
        _window.AddRange(_outside);
        _outside.Clear();
        _center = null;
        _ended = Current;
        Current = null;
        ContinuesPreviousStop = false;
        TrimToRadius();
    }

    /// <summary>Drops the oldest fixes until the whole window lies within the radius of its own center.</summary>
    void TrimToRadius()
    {
        while (_window.Count > 1)
        {
            var center = Centroid(_window);
            if (_window.All(fix => fix.DistanceMetersTo(center) <= _options.StopRadiusMeters))
                return;

            _window.RemoveAt(0);
        }
    }

    /// <summary>
    /// The middle of <paramref name="fixes"/>, stamped with the time of the first one. Offsets from the first fix are
    /// averaged, so fixes either side of the antimeridian still average correctly. The altitude is the average of the
    /// fixes that have one.
    /// </summary>
    static Location Centroid(List<Location> fixes)
    {
        var first = fixes[0];
        double latitudeOffset = 0;
        double longitudeOffset = 0;
        double altitudeSum = 0;
        var altitudeCount = 0;

        foreach (var fix in fixes)
        {
            latitudeOffset += fix.Latitude - first.Latitude;
            longitudeOffset += NormalizeLongitude(fix.Longitude - first.Longitude);

            if (fix.Altitude is { } altitude && double.IsFinite(altitude))
            {
                altitudeSum += altitude;
                altitudeCount++;
            }
        }

        return new Location(
            first.Latitude + latitudeOffset / fixes.Count,
            NormalizeLongitude(first.Longitude + longitudeOffset / fixes.Count))
        {
            Altitude = altitudeCount > 0 ? altitudeSum / altitudeCount : null,
            Timestamp = first.Timestamp,
        };
    }

    /// <summary>
    /// The point between <paramref name="a"/> and <paramref name="b"/> that is <paramref name="weightB"/> of the way
    /// towards <paramref name="b"/> out of the two weights, stamped with the time of <paramref name="a"/>.
    /// </summary>
    static Location Blend(Location a, double weightA, Location b, double weightB)
    {
        var share = weightB / (weightA + weightB);

        double? altitude = (a.Altitude, b.Altitude) switch
        {
            ({ } altitudeA, { } altitudeB) => altitudeA + (altitudeB - altitudeA) * share,
            ({ } altitudeA, null) => altitudeA,
            (null, { } altitudeB) => altitudeB,
            _ => null,
        };

        return new Location(
            a.Latitude + (b.Latitude - a.Latitude) * share,
            NormalizeLongitude(a.Longitude + NormalizeLongitude(b.Longitude - a.Longitude) * share))
        {
            Altitude = altitude,
            Timestamp = a.Timestamp,
        };
    }

    static double NormalizeLongitude(double degrees) => ((degrees + 540) % 360 + 360) % 360 - 180;
}
