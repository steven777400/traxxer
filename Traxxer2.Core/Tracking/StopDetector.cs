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

    Location? _center;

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

    /// <summary>Forgets everything, including a stop under way.</summary>
    public void Reset()
    {
        _window.Clear();
        _outside.Clear();
        _center = null;
        Current = null;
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
        _center = center;
        Current = new WalkStop(center, _window[0].Timestamp, _window[^1].Timestamp - _window[0].Timestamp);
        _window.Clear();
    }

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
        Current = null;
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

    static double NormalizeLongitude(double degrees) => ((degrees + 540) % 360 + 360) % 360 - 180;
}
