using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Tests.TestData;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Tests.Tracking;

[TestClass]
public class KnotDetectorTests
{
    // Length of one degree of latitude on a sphere of radius 6371 km, as in LocationBuilder.
    const double MetersPerDegree = 111_194.93;
    const double BaseLatitude = 40.0;
    const double BaseLongitude = -75.0;

    // Index of the point where the user arrives at the knot in WalkThenJitter: the approach is 0, 5, ... 40 m north.
    const int Arrival = 8;

    static readonly DateTimeOffset Start = new(2025, 1, 15, 8, 30, 0, TimeSpan.Zero);

    readonly TrackingOptions _options = new();
    readonly KnotDetector _detector;

    public KnotDetectorTests() => _detector = new KnotDetector(_options);

    /// <summary>A fix the given meters east and north of the test origin, <paramref name="seconds"/> after the start.</summary>
    static Location Fix(double eastMeters, double northMeters, double seconds) =>
        LocationBuilder.At(
            BaseLatitude + northMeters / MetersPerDegree,
            BaseLongitude + eastMeters / (MetersPerDegree * Math.Cos(BaseLatitude * Math.PI / 180)),
            accuracy: 5,
            timestamp: Start.AddSeconds(seconds));

    /// <summary>
    /// A walk 40 m north in 5 m steps, then <paramref name="jitterPoints"/> track points that GPS jitter scatters round
    /// the corners of an 8 m square about where the user stands: 8 m from one to the next.
    /// </summary>
    static List<Location> WalkThenJitter(int jitterPoints)
    {
        var track = new List<Location>();
        for (var i = 0; i <= Arrival; i++)
            track.Add(Fix(0, 5 * i, 3 * i));

        (double East, double North)[] corners = [(4, 44), (-4, 44), (-4, 36), (4, 36)];
        for (var j = 0; j < jitterPoints; j++)
        {
            var (east, north) = corners[j % corners.Length];
            track.Add(Fix(east, north, 3 * Arrival + 5 * (j + 1)));
        }

        return track;
    }

    // Feeds the track to the detector a point at a time, as the session does, and returns the first knot found.
    int FindWhileGrowing(IReadOnlyList<Location> track)
    {
        var growing = new List<Location>();
        foreach (var point in track)
        {
            growing.Add(point);
            var start = _detector.Find(growing, 0);
            if (start >= 0)
                return start;
        }

        return -1;
    }

    [TestMethod]
    public void NewDetector_IsNotInAKnot()
    {
        Assert.IsFalse(_detector.IsInKnot);
    }

    [TestMethod]
    public void Find_EmptyTrack_FindsNoKnot()
    {
        Assert.AreEqual(-1, _detector.Find([], 0));
        Assert.IsFalse(_detector.IsInKnot);
    }

    [TestMethod]
    public void Find_StraightWalk_FindsNoKnot()
    {
        var track = Enumerable.Range(0, 50).Select(i => Fix(0, 4 * i, 3 * i)).ToList();

        Assert.AreEqual(-1, FindWhileGrowing(track));
        Assert.IsFalse(_detector.IsInKnot);
    }

    [TestMethod]
    public void Find_OutAndBackTurn_IsNotAKnot()
    {
        // Walking 100 m up a path and back down its other side, fixes 4 m apart: the tightest turn a walk makes.
        var track = new List<Location>();
        for (var i = 0; i <= 25; i++)
            track.Add(Fix(0, 4 * i, 3 * i));
        for (var i = 24; i >= 0; i--)
            track.Add(Fix(1.5, 4 * i, 3 * (50 - i)));

        Assert.AreEqual(-1, FindWhileGrowing(track));
        Assert.IsFalse(_detector.IsInKnot);
    }

    [TestMethod]
    public void Find_JitterWindingAboutWhereTheUserStands_IsAKnot()
    {
        // 61.7 m of jitter after arriving, and the last 10 m of the approach lie within the knot's radius too.
        var track = WalkThenJitter(8);

        var start = _detector.Find(track, 0);

        Assert.AreEqual(Arrival - 2, start);
        Assert.IsTrue(_detector.IsInKnot);
    }

    [TestMethod]
    public void Find_JitterNotYetLongEnough_IsNotAKnot()
    {
        // 45.7 m of jitter, 55.7 m with the end of the approach: short of KnotMinPathMeters.
        var track = WalkThenJitter(6);

        Assert.AreEqual(-1, _detector.Find(track, 0));
        Assert.IsFalse(_detector.IsInKnot);
    }

    [TestMethod]
    public void Find_DoesNotReachBeforeFirstIndex()
    {
        var track = WalkThenJitter(8);

        Assert.AreEqual(Arrival, _detector.Find(track, Arrival));
    }

    [TestMethod]
    public void Find_OnlyCountsThePathFromFirstIndex()
    {
        // From two jitter points in, only 48 m of the knot is left.
        var track = WalkThenJitter(8);

        Assert.AreEqual(-1, _detector.Find(track, Arrival + 2));
        Assert.IsFalse(_detector.IsInKnot);
    }

    [TestMethod]
    public void Find_WithNoMinPath_IsOff()
    {
        var detector = new KnotDetector(new TrackingOptions { KnotMinPathMeters = 0 });

        Assert.AreEqual(-1, detector.Find(WalkThenJitter(20), 0));
        Assert.IsFalse(detector.IsInKnot);
    }

    [TestMethod]
    public void Absorb_WithoutAKnot_DoesNotAbsorb()
    {
        Assert.IsFalse(_detector.Absorb(Fix(0, 0, 0)));
    }

    [TestMethod]
    public void Absorb_FixWithinTheKnot_IsAbsorbed()
    {
        _detector.Find(WalkThenJitter(8), 0);

        Assert.IsTrue(_detector.Absorb(Fix(-4, 44, 100)));
        Assert.IsTrue(_detector.IsInKnot);
    }

    [TestMethod]
    public void Absorb_SingleFixOutside_DoesNotLeaveTheKnot()
    {
        _detector.Find(WalkThenJitter(8), 0);

        Assert.IsTrue(_detector.Absorb(Fix(0, 60, 100)));
        Assert.IsTrue(_detector.IsInKnot);
        Assert.IsTrue(_detector.Absorb(Fix(0, 40, 101)));
        Assert.IsTrue(_detector.Absorb(Fix(0, 60, 102)));
        Assert.IsTrue(_detector.IsInKnot);
    }

    [TestMethod]
    public void Absorb_TwoFixesOutsideInARow_LeavesTheKnot()
    {
        _detector.Find(WalkThenJitter(8), 0);

        Assert.IsTrue(_detector.Absorb(Fix(0, 52, 100)));
        Assert.IsFalse(_detector.Absorb(Fix(0, 56, 103)));
        Assert.IsFalse(_detector.IsInKnot);
        Assert.IsFalse(_detector.Absorb(Fix(0, 40, 106)));
    }

    [TestMethod]
    public void Reset_ForgetsTheKnot()
    {
        _detector.Find(WalkThenJitter(8), 0);

        _detector.Reset();

        Assert.IsFalse(_detector.IsInKnot);
        Assert.IsFalse(_detector.Absorb(Fix(0, 40, 100)));
    }

    [TestMethod]
    public void NullArguments_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => new KnotDetector(null!));
        Assert.Throws<ArgumentNullException>(() => _detector.Find(null!, 0));
        Assert.Throws<ArgumentNullException>(() => _detector.Absorb(null!));
    }
}
