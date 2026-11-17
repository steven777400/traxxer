using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Tests.TestData;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Tests.Tracking;

[TestClass]
public class ReturnRouteFinderTests
{
    // Length of one degree of latitude on a sphere of radius 6371 km, as in LocationBuilder.
    const double MetersPerDegree = 111_194.93;
    const double BaseLatitude = 40.0;
    const double BaseLongitude = -75.0;
    const double PointSpacingMeters = 5;
    const double LengthTolerance = 0.5;

    static readonly DateTimeOffset Start = new(2025, 1, 15, 8, 30, 0, TimeSpan.Zero);

    /// <summary>Joins the track only where it really meets itself, so lengths can be checked exactly.</summary>
    static readonly TrackingOptions TouchOnly = new() { ReturnRouteJoinMeters = 0 };

    /// <summary>A fix the given meters east and north of the test origin, <paramref name="seconds"/> after the start.</summary>
    static Location Fix(double eastMeters, double northMeters, double seconds = 0) =>
        LocationBuilder.At(
            BaseLatitude + northMeters / MetersPerDegree,
            BaseLongitude + eastMeters / (MetersPerDegree * Math.Cos(BaseLatitude * Math.PI / 180)),
            accuracy: 5,
            timestamp: Start.AddSeconds(seconds));

    /// <summary>
    /// A track that starts at the first corner and goes straight to each next one, with a point about every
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

    static double MetersBetween(Location location, double eastMeters, double northMeters) =>
        location.DistanceMetersTo(Fix(eastMeters, northMeters));

    /// <summary>The length of the polyline through the route's points.</summary>
    static double LengthOf(IReadOnlyList<Location> route)
    {
        var meters = 0.0;
        for (var i = 1; i < route.Count; i++)
            meters += route[i - 1].DistanceMetersTo(route[i]);

        return meters;
    }

    [TestMethod]
    public void NoPoints_HasNoRoute()
    {
        var route = ReturnRouteFinder.Find([]);

        Assert.AreEqual(0, route.Points.Count);
        Assert.AreEqual(0, route.Meters);
    }

    [TestMethod]
    public void OnePoint_HasNoRoute()
    {
        var route = ReturnRouteFinder.Find([Fix(0, 0)]);

        Assert.AreEqual(0, route.Points.Count);
        Assert.AreEqual(0, route.Meters);
    }

    [TestMethod]
    public void NullPoints_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ReturnRouteFinder.Find(null!));
    }

    [TestMethod]
    public void StraightWalk_RouteRetracesTheTrack()
    {
        var points = Walk((0, 0), (0, 300));

        var route = ReturnRouteFinder.Find(points);

        Assert.AreEqual(300, route.Meters, LengthTolerance);
        Assert.AreEqual(points.Count, route.Points.Count);
        Assert.AreSame(points[^1], route.Points[0]);
        Assert.AreSame(points[0], route.Points[^1]);
    }

    [TestMethod]
    public void RouteLength_MatchesTheLengthOfItsPoints()
    {
        var points = Walk((0, 0), (200, 0), (200, 100), (100, 100), (100, -50));

        var route = ReturnRouteFinder.Find(points);

        Assert.AreEqual(LengthOf(route.Points), route.Meters, LengthTolerance);
    }

    [TestMethod]
    public void OutAndBack_EndingAtTheStart_IsZeroMeters()
    {
        var points = Walk((0, 0), (0, 300), (0, 0));

        var route = ReturnRouteFinder.Find(points);

        Assert.AreEqual(0, route.Meters, LengthTolerance);
    }

    [TestMethod]
    public void OutAndBack_EndingShortOfTheStart_GoesStraightOnBack()
    {
        var points = Walk((0, 0), (0, 300), (0, 100));

        var route = ReturnRouteFinder.Find(points);

        Assert.AreEqual(100, route.Meters, LengthTolerance);
        Assert.AreSame(points[^1], route.Points[0]);
        Assert.AreSame(points[0], route.Points[^1]);
    }

    [TestMethod]
    public void SquareLoopWalkedOnce_FollowsTheTrackAndDoesNotCutTheCorner()
    {
        var points = Walk((0, 0), (100, 0), (100, 100), (0, 100));

        var route = ReturnRouteFinder.Find(points);

        Assert.AreEqual(300, route.Meters, LengthTolerance);
        Assert.AreEqual(points.Count, route.Points.Count);
    }

    [TestMethod]
    public void TrackThatPassesThroughItsStart_TakesTheShortcutThere()
    {
        // The last leg runs through the start, so the way back is just the rest of that leg.
        var points = Walk((0, 0), (100, 0), (100, 100), (0, 100), (0, -20));

        var route = ReturnRouteFinder.Find(points);

        Assert.AreEqual(20, route.Meters, LengthTolerance);
    }

    [TestMethod]
    public void WhereTheTrackCrossesItself_TheRouteTurnsOntoTheEarlierStretch()
    {
        // The last leg crosses the first one, away from any track point of either.
        var points = Walk((0, 0), (203, 0), (203, 100), (101, 100), (101, -47));

        var route = ReturnRouteFinder.Find(points, TouchOnly);

        // Up to the crossing, then west to the start; the walked way round is hundreds of meters longer.
        Assert.AreEqual(148, route.Meters, LengthTolerance);
        Assert.IsTrue(route.Points.Any(point => MetersBetween(point, 101, 0) < 0.5), "The route should pass through the crossing.");
        Assert.IsFalse(route.Points.Any(point => MetersBetween(point, 203, 100) < 1), "The route should not go round the loop.");
        Assert.AreSame(points[^1], route.Points[0]);
        Assert.AreSame(points[0], route.Points[^1]);
    }

    [TestMethod]
    public void WhereTheTrackCrossesItself_NearbyPartsAreTheSameSpot_SoTheRouteMayCutTheCrossing()
    {
        var points = Walk((0, 0), (203, 0), (203, 100), (101, 100), (101, -47));

        var route = ReturnRouteFinder.Find(points);

        // No longer than going through the crossing, and no more than the join distance shorter.
        Assert.IsLessThanOrEqualTo(148 + LengthTolerance, route.Meters);
        Assert.IsGreaterThan(148 - new TrackingOptions().ReturnRouteJoinMeters, route.Meters);
        Assert.IsFalse(route.Points.Any(point => MetersBetween(point, 203, 100) < 1), "The route should not go round the loop.");
        Assert.AreSame(points[^1], route.Points[0]);
        Assert.AreSame(points[0], route.Points[^1]);
    }

    [TestMethod]
    public void TheRoute_NeverLeavesTheWalkedGround()
    {
        var points = Walk((0, 0), (203, 0), (203, 100), (101, 100), (101, -47));
        var route = ReturnRouteFinder.Find(points);

        var walked = points.Select(ToMeters).ToList();

        foreach (var point in route.Points)
        {
            var spot = ToMeters(point);
            var nearest = double.PositiveInfinity;
            for (var i = 0; i < walked.Count - 1; i++)
                nearest = Math.Min(nearest, DistanceToSegment(spot, walked[i], walked[i + 1]));

            Assert.IsLessThan(0.01, nearest, $"A route point is {nearest:F3} m from the track.");
        }
    }

    /// <summary>The place in meters east and north of the test origin.</summary>
    static (double East, double North) ToMeters(Location location) =>
        ((location.Longitude - BaseLongitude) * MetersPerDegree * Math.Cos(BaseLatitude * Math.PI / 180),
         (location.Latitude - BaseLatitude) * MetersPerDegree);

    static double DistanceToSegment((double East, double North) point, (double East, double North) a, (double East, double North) b)
    {
        var (dx, dy) = (b.East - a.East, b.North - a.North);
        var lengthSquared = dx * dx + dy * dy;
        var t = lengthSquared == 0
            ? 0
            : Math.Clamp(((point.East - a.East) * dx + (point.North - a.North) * dy) / lengthSquared, 0, 1);

        return Math.Sqrt(Math.Pow(point.East - (a.East + t * dx), 2) + Math.Pow(point.North - (a.North + t * dy), 2));
    }

    [TestMethod]
    public void LoopWalkedTwice_GoesBackTheShortWayRound()
    {
        // A lead-in, then the rectangle (100,0)-(300,0)-(300,100)-(100,100) twice and a little more: the way back
        // is down to the corner, along the bottom and along the lead-in, not round every lap.
        var points = Walk(
            (0, 0), (100, 0), (300, 0), (300, 100), (100, 100), (100, 0),
            (300, 0), (300, 100), (100, 100), (100, 0), (300, 0), (300, 50));

        var route = ReturnRouteFinder.Find(points, TouchOnly);

        Assert.AreEqual(350, route.Meters, LengthTolerance);
    }

    [TestMethod]
    public void LoopWalkedTwice_WithNearbyPartsJoined_StillGoesBackTheShortWayRound()
    {
        var points = Walk(
            (0, 0), (100, 0), (300, 0), (300, 100), (100, 100), (100, 0),
            (300, 0), (300, 100), (100, 100), (100, 0), (300, 0), (300, 50));

        var route = ReturnRouteFinder.Find(points);

        // Corners may be cut by a few meters, but not by a whole lap.
        Assert.IsLessThanOrEqualTo(350 + LengthTolerance, route.Meters);
        Assert.IsGreaterThan(350 - new TrackingOptions().ReturnRouteJoinMeters, route.Meters);
    }

    [TestMethod]
    public void ParallelTracesFarApart_AreNotJoined()
    {
        // Out along one line and back along another 30 m away: the legs never come close, so the way back is the walked way.
        var points = Walk((0, 0), (200, 0), (200, 30), (0, 30));

        var route = ReturnRouteFinder.Find(points);

        Assert.AreEqual(430, route.Meters, LengthTolerance);
    }

    [TestMethod]
    public void ParallelTracesJustApart_AreTheSameSpot()
    {
        // Out along one line and back along another 3 m away, as two laps of one path look through GPS jitter: the
        // traces never touch, but the way back crosses the gap rather than retracing the lap.
        var points = Walk((0, 0), (200, 0), (200, 3), (0, 3));

        var route = ReturnRouteFinder.Find(points);

        Assert.AreEqual(3, route.Meters, LengthTolerance);
        Assert.AreSame(points[^1], route.Points[0]);
        Assert.AreSame(points[0], route.Points[^1]);
    }

    [TestMethod]
    public void TrackThatEndsNearItsStart_GoesStraightToIt()
    {
        var points = Walk((0, 0), (100, 0), (100, 100), (0, 100), (3, 4));

        var route = ReturnRouteFinder.Find(points);

        Assert.AreEqual(5, route.Meters, LengthTolerance);
        Assert.AreEqual(2, route.Points.Count);
    }

    [TestMethod]
    public void WayBackThatRunsNearTheWayOut_SwitchesOntoItWithoutTouching()
    {
        // Back along a line 4 m from the way out, but only part of the way: the route crosses over to the way out
        // and follows it to the start, rather than retracing the 200 m walked first.
        var points = Walk((0, 0), (200, 0), (200, 4), (120, 4));

        var route = ReturnRouteFinder.Find(points);

        Assert.AreEqual(122, route.Meters, 2.5);
        Assert.AreEqual(LengthOf(route.Points), route.Meters, LengthTolerance);
    }

    [TestMethod]
    public void JoinDistanceOfZero_JoinsOnlyWhereTheTrackMeets()
    {
        var points = Walk((0, 0), (200, 0), (200, 3), (0, 3));

        var route = ReturnRouteFinder.Find(points, TouchOnly);

        Assert.AreEqual(403, route.Meters, LengthTolerance);
    }

    [TestMethod]
    public void JoinDistance_IsConfigurable()
    {
        var points = Walk((0, 0), (200, 0), (200, 30), (0, 30));

        var route = ReturnRouteFinder.Find(points, new TrackingOptions { ReturnRouteJoinMeters = 40 });

        Assert.AreEqual(30, route.Meters, LengthTolerance);
    }

    [TestMethod]
    public void RepeatedPoints_AreHandled()
    {
        List<Location> points = [Fix(0, 0), Fix(0, 50), Fix(0, 50), Fix(0, 100)];

        var route = ReturnRouteFinder.Find(points);

        Assert.AreEqual(100, route.Meters, LengthTolerance);
        Assert.AreSame(points[^1], route.Points[0]);
        Assert.AreSame(points[0], route.Points[^1]);
    }

    [TestMethod]
    public void LongWalk_IsFoundQuickly()
    {
        // A snake of 200 legs of 60 m (about 2,600 points): the crossing search must stay near-linear.
        var corners = new List<(double East, double North)>();
        for (var leg = 0; leg < 200; leg++)
        {
            var east = leg % 2 == 0 ? 0 : 60;
            corners.Add((east, leg * 3));
            corners.Add((60 - east, leg * 3));
        }

        var points = Walk([.. corners]);

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var route = ReturnRouteFinder.Find(points);
        stopwatch.Stop();

        Assert.IsGreaterThan(0, route.Meters);
        Assert.IsLessThan(5000, stopwatch.ElapsedMilliseconds);
    }
}
