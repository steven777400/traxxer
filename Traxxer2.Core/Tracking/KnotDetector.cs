using Microsoft.Maui.Devices.Sensors;

namespace Traxxer2.Core.Tracking;

/*
 * AI eval of KnotDetector and StopDetector: should they be merged, or is a larger StopRadiusMeters enough?
 *Should these two commits be replaced by a larger StopRadiusMeters?
No, a larger radius wouldn't replace either one. I couldn't read the diffs in this mode, so this is based on the current StopDetector, KnotDetector, TrackingSession and their tests.
Why a larger radius causes problems: A stop needs 120 seconds of fixes within the radius of their centre. That means anyone moving slower than about 2 × radius ÷ 120 s counts as stopped.
•	At 10 m, that's about 0.17 m/s, which is below StationarySpeedMetersPerSecond.
•	At 30 m, it's about 0.5 m/s, which is a very slow walk. Dawdling walkers could still get stops, and BeginStop would delete their real track.
•	It also hides the first radius-worth of track when the user leaves, and UTurnDetector would skip more real U-turns near stops.
Merge nearby stops is justified. It makes it hard to start a stop (10 m for 120 s) but easy to continue one (within 30 m and 15 s of the last). It also looks back after the fact: leaving is still noticed at 10 m, and stops are joined only if the user settles again nearby. One radius can't do both. Chained drift (the 0 → 14 → 28 m test) would need an even bigger radius.
•	Simpler option: a separate, larger radius for leaving a stop. You'd lose quick departure detection and the stop's centre couldn't move.
The knot detector solves a different problem. It triggers on distance travelled along the track (60 m inside a 10 m radius), not on time. Pauses shorter than 120 seconds (the 35-second test) never become stops at any radius. Catching them as stops would mean lowering StopMinDuration, which would add stop markers at every crosswalk.
•	Possible cleanup: KnotDetector repeats some of StopDetector's logic: the within-radius-of-centre check and the two-fixes-outside rule for leaving. Those could be shared.
*/

/// <summary>
/// Spots a knot at the end of the track: a stretch that winds about a small area, far longer along the track than anyone
/// passing through that area would walk. GPS jitter scribbles such knots while the user stands about for less than a
/// stop (see <see cref="StopDetector"/>), or when a stray fix keeps a stop from being recognized. Has no platform
/// dependencies. Not thread-safe: callers are expected to use it from a single (UI) thread.
/// </summary>
/// <remarks>
/// The knot is the longest stretch at the end of the track, grown back from the newest point, whose points all lie
/// within <see cref="TrackingOptions.KnotRadiusMeters"/> of their center. It counts once it is at least
/// <see cref="TrackingOptions.KnotMinPathMeters"/> long. From then on the user is in the knot until
/// <see cref="FixesOutsideToLeave"/> fixes in a row lie beyond the radius of its center, so a single GPS outlier does not
/// end it.
/// </remarks>
public sealed class KnotDetector
{
    /// <summary>Consecutive fixes beyond the radius that show the user has left a knot.</summary>
    const int FixesOutsideToLeave = 2;

    /// <summary>
    /// The most track points looked back over. With fixes a few meters apart a knot is found long before this; it only
    /// bounds the work on a track with many points close together.
    /// </summary>
    const int MaxPoints = 200;

    readonly TrackingOptions _options;

    // The middle of the knot the user is in, or null when they are not in one.
    Location? _center;
    int _outside;

    public KnotDetector(TrackingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _options = options;
    }

    /// <summary>True from when a knot is found until the user leaves it.</summary>
    public bool IsInKnot => _center is not null;

    /// <summary>Forgets the knot the user is in, if any.</summary>
    public void Reset()
    {
        _center = null;
        _outside = 0;
    }

    /// <summary>
    /// Looks for a knot at the end of <paramref name="track"/> that starts no earlier than <paramref name="firstIndex"/>.
    /// Returns the index of its first point, where the user arrived, or -1 when the track does not end in one. Once one
    /// is found, <see cref="IsInKnot"/> is true.
    /// </summary>
    public int Find(IReadOnlyList<Location> track, int firstIndex)
    {
        ArgumentNullException.ThrowIfNull(track);

        if (track.Count == 0 || _options.KnotMinPathMeters <= 0)
            return -1;

        var last = track.Count - 1;
        firstIndex = Math.Max(Math.Max(0, firstIndex), last - MaxPoints + 1);

        var plane = new LocalPlane([track[last]]);
        var stretch = new List<PlanePoint>();
        double sumX = 0;
        double sumY = 0;
        double length = 0;
        var start = -1;
        double knotLength = 0;
        PlanePoint knotCenter = default;

        for (var i = last; i >= firstIndex; i--)
        {
            var point = plane.ToPlane(track[i]);
            if (stretch.Count > 0)
                length += point.DistanceTo(stretch[^1]);

            stretch.Add(point);
            sumX += point.X;
            sumY += point.Y;
            var center = new PlanePoint(sumX / stretch.Count, sumY / stretch.Count);
            if (!FitsWithin(stretch, center))
                break;

            start = i;
            knotLength = length;
            knotCenter = center;
        }

        if (start < 0 || knotLength < _options.KnotMinPathMeters)
            return -1;

        _center = plane.ToLocation(knotCenter);
        _outside = 0;
        return start;
    }

    /// <summary>
    /// Feeds the next fix while <see cref="IsInKnot"/>. Returns true when it is still part of the knot, so it must not
    /// extend the track, and false when it shows the user has left (or there is no knot), after which
    /// <see cref="IsInKnot"/> is false.
    /// </summary>
    public bool Absorb(Location fix)
    {
        ArgumentNullException.ThrowIfNull(fix);

        if (_center is null)
            return false;

        if (fix.DistanceMetersTo(_center) <= _options.KnotRadiusMeters)
        {
            _outside = 0;
            return true;
        }

        if (++_outside < FixesOutsideToLeave)
            return true;

        Reset();
        return false;
    }

    bool FitsWithin(List<PlanePoint> stretch, PlanePoint center)
    {
        foreach (var point in stretch)
        {
            if (point.DistanceTo(center) > _options.KnotRadiusMeters)
                return false;
        }

        return true;
    }
}
