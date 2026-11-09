using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Tests.TestData;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Tests.Tracking;

[TestClass]
public class UTurnDetectorTests
{
    // Length of one degree of latitude on a sphere of radius 6371 km, as in LocationBuilder.
    const double MetersPerDegree = 111_194.93;
    const double BaseLatitude = 40.0;
    const double BaseLongitude = -75.0;
    const double PointSpacingMeters = 5;

    static readonly DateTimeOffset Start = new(2025, 1, 15, 8, 30, 0, TimeSpan.Zero);

    /// <summary>A fix the given meters east and north of the test origin, <paramref name="seconds"/> after the start.</summary>
    static Location Fix(double eastMeters, double northMeters, double seconds = 0) =>
        LocationBuilder.At(
            BaseLatitude + northMeters / MetersPerDegree,
            BaseLongitude + eastMeters / (MetersPerDegree * Math.Cos(BaseLatitude * Math.PI / 180)),
            accuracy: 5,
            timestamp: Start.AddSeconds(seconds));

    /// <summary>
    /// A track that starts at the first corner and goes straight to each next one, with a point every
    /// <see cref="PointSpacingMeters"/> and one on every corner.
    /// </summary>
    static List<Location> Walk(params (double East, double North)[] corners)
    {
        var points = new List<Location> { Fix(corners[0].East, corners[0].North) };
        for (var i = 1; i < corners.Length; i++)
        {
            var (fromEast, fromNorth) = corners[i - 1];
            var (toEast, toNorth) = corners[i];
            var length = Math.Sqrt(Math.Pow(toEast - fromEast, 2) + Math.Pow(toNorth - fromNorth, 2));
            var steps = (int)Math.Ceiling(length / PointSpacingMeters);

            for (var step = 1; step <= steps; step++)
            {
                var t = (double)step / steps;
                points.Add(Fix(fromEast + (toEast - fromEast) * t, fromNorth + (toNorth - fromNorth) * t, points.Count * 4));
            }
        }

        return points;
    }

    static IReadOnlyList<Location> Find(IReadOnlyList<Location> points, IReadOnlyList<WalkStop>? stops = null, TrackingOptions? options = null) =>
        UTurnDetector.Find(points, stops ?? [], options);

    static double MetersBetween(Location location, double eastMeters, double northMeters) =>
        location.DistanceMetersTo(Fix(eastMeters, northMeters));

    [TestMethod]
    public void OutAndBack_MarksTheFarEnd()
    {
        var points = Walk((0, 0), (0, 300), (0, 0));

        var uTurns = Find(points);

        Assert.AreEqual(1, uTurns.Count);
        Assert.AreSame(points[60], uTurns[0]);
    }

    [TestMethod]
    public void OutAndBack_ThatEndsShortOfTheStart_StillMarksTheFarEnd()
    {
        var points = Walk((0, 0), (300, 0), (120, 0));

        var uTurns = Find(points);

        Assert.AreEqual(1, uTurns.Count);
        Assert.IsLessThan(1, MetersBetween(uTurns[0], 300, 0));
    }

    [TestMethod]
    public void SquareLoop_HasNoUTurn()
    {
        var points = Walk((0, 0), (200, 0), (200, 200), (0, 200), (0, 0));

        Assert.AreEqual(0, Find(points).Count);
    }

    [TestMethod]
    public void CircularLoop_HasNoUTurn()
    {
        const double radius = 100;
        var points = new List<Location>();
        for (var step = 0; step <= 125; step++)
        {
            var angle = 2 * Math.PI * step / 125;
            points.Add(Fix(radius * Math.Sin(angle), radius * (1 - Math.Cos(angle)), step * 4));
        }

        Assert.AreEqual(0, Find(points).Count);
    }

    [TestMethod]
    public void StraightWalk_HasNoUTurn()
    {
        var points = Walk((0, 0), (0, 500));

        Assert.AreEqual(0, Find(points).Count);
    }

    [TestMethod]
    public void LoopWithTwoOutAndBackSpurs_MarksTheEndOfEachSpurOnly()
    {
        var points = Walk(
            (0, 0), (200, 0), (200, -150), (200, 0), (400, 0), (400, 400),
            (200, 400), (200, 550), (200, 400), (0, 400), (0, 0));

        var uTurns = Find(points);

        Assert.AreEqual(2, uTurns.Count);
        Assert.IsLessThan(1, MetersBetween(uTurns[0], 200, -150));
        Assert.IsLessThan(1, MetersBetween(uTurns[1], 200, 550));
    }

    [TestMethod]
    public void SeveralSpurs_AreMarkedOldestFirst()
    {
        var points = Walk(
            (0, 0), (150, 0), (150, 120), (150, 0), (400, 0), (400, 200), (400, 0), (700, 0));

        var uTurns = Find(points);

        Assert.AreEqual(2, uTurns.Count);
        Assert.IsLessThan(1, MetersBetween(uTurns[0], 150, 120));
        Assert.IsLessThan(1, MetersBetween(uTurns[1], 400, 200));
    }

    [TestMethod]
    public void ExcursionShorterThanTheMinimum_IsNotMarked()
    {
        // A 60 m spur off a trail the walker then follows on, so neither leg is 100 m of retraced path.
        var points = Walk((0, 0), (150, 0), (150, 60), (150, 0), (300, 0));

        Assert.AreEqual(0, Find(points).Count);
    }

    [TestMethod]
    public void WholeWalkShorterThanTwiceTheMinimum_HasNoUTurn()
    {
        var points = Walk((0, 0), (0, 90), (0, 0));

        Assert.AreEqual(0, Find(points).Count);
    }

    [TestMethod]
    public void WayBackShorterThanTheMinimum_IsNotMarkedYet()
    {
        var points = Walk((0, 0), (0, 300), (0, 240));

        Assert.AreEqual(0, Find(points).Count);
    }

    [TestMethod]
    public void WayBackOnceItIsLongEnough_IsMarked()
    {
        var points = Walk((0, 0), (0, 300), (0, 190));

        Assert.AreEqual(1, Find(points).Count);
    }

    [TestMethod]
    public void ReturnAlongAParallelStreet40MetersAway_IsNotAUTurn()
    {
        var points = Walk((0, 0), (0, 300), (40, 300), (40, 0));

        Assert.AreEqual(0, Find(points).Count);
    }

    [TestMethod]
    public void ReturnAlongASidePath12MetersAway_IsOneUTurn()
    {
        var points = Walk((0, 0), (0, 300), (12, 300), (12, 0));

        var uTurns = Find(points);

        Assert.AreEqual(1, uTurns.Count);
        Assert.IsLessThan(15, MetersBetween(uTurns[0], 0, 300));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(42)]
    [DataRow(2024)]
    public void GpsJitter_StillGivesOneUTurnAtTheFarEnd(int seed)
    {
        var random = new Random(seed);
        double Jitter() => (random.NextDouble() * 2 - 1) * 4;

        // 300 m north, then back, a point every 5 m, each a few meters off where it really was.
        var points = new List<Location>();
        for (var i = 0; i <= 120; i++)
        {
            var north = i <= 60 ? i * PointSpacingMeters : (120 - i) * PointSpacingMeters;
            points.Add(Fix(Jitter(), north + Jitter(), i * 4));
        }

        var uTurns = Find(points);

        Assert.AreEqual(1, uTurns.Count);
        Assert.IsLessThan(20, MetersBetween(uTurns[0], 0, 300));
    }

    [TestMethod]
    public void UTurnAtAStop_IsLeftToTheStopMarker()
    {
        var points = Walk((0, 0), (0, 300), (0, 0));
        var stop = new WalkStop(Fix(0, 302), Start.AddMinutes(5), TimeSpan.FromSeconds(90));

        Assert.AreEqual(0, Find(points, [stop]).Count);
    }

    [TestMethod]
    public void StopAwayFromTheTurn_DoesNotHideIt()
    {
        var points = Walk((0, 0), (0, 300), (0, 0));
        var stop = new WalkStop(Fix(0, 100), Start.AddMinutes(2), TimeSpan.FromSeconds(90));

        Assert.AreEqual(1, Find(points, [stop]).Count);
    }

    [TestMethod]
    public void OptionsSetTheMinimumLeg()
    {
        var points = Walk((0, 0), (0, 60), (0, 0));

        Assert.AreEqual(0, Find(points).Count);
        Assert.AreEqual(1, Find(points, options: new TrackingOptions { UTurnMinLegMeters = 30 }).Count);
    }

    [TestMethod]
    public void OptionsSetTheRetraceTolerance()
    {
        var points = Walk((0, 0), (0, 300), (30, 300), (30, 0));

        Assert.AreEqual(0, Find(points).Count);
        Assert.AreEqual(1, Find(points, options: new TrackingOptions { UTurnRetraceToleranceMeters = 40 }).Count);
    }

    [TestMethod]
    public void NoPoints_HasNoUTurn()
    {
        Assert.AreEqual(0, Find([]).Count);
    }

    [TestMethod]
    public void TwoPoints_HaveNoUTurn()
    {
        Assert.AreEqual(0, Find([Fix(0, 0), Fix(0, 500)]).Count);
    }

    [TestMethod]
    public void NullArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => UTurnDetector.Find(null!, []));
        Assert.ThrowsExactly<ArgumentNullException>(() => UTurnDetector.Find([], null!));
    }
}
