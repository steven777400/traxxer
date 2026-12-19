using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Naming;
using Traxxer2.Core.Tests.TestData;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Tests.Naming;

[TestClass]
public class RouteSimilarityTests
{
    const double OriginLatitude = 47.02;
    const double OriginLongitude = -122.92;
    const double MetersPerDegreeLatitude = 111_194.93;
    static readonly double MetersPerDegreeLongitude = MetersPerDegreeLatitude * Math.Cos(OriginLatitude * Math.PI / 180);

    static Location Point(double eastMeters, double northMeters) =>
        LocationBuilder.At(
            OriginLatitude + northMeters / MetersPerDegreeLatitude,
            OriginLongitude + eastMeters / MetersPerDegreeLongitude);

    static WalkSummary WalkFrom(
        (double East, double North)[] coordinates,
        double? distanceMeters = null,
        IReadOnlyList<int>? resumeIndexes = null)
    {
        var points = coordinates.Select(c => Point(c.East, c.North)).ToArray();
        var distance = distanceMeters ?? WalkedLength(points, resumeIndexes);
        return WalkBuilder.Create(distanceMeters: distance, points: points, resumeIndexes: resumeIndexes);
    }

    static double WalkedLength(IReadOnlyList<Location> points, IReadOnlyList<int>? resumeIndexes)
    {
        var total = 0.0;
        foreach (var section in TrackSections.Split(points, resumeIndexes).Walked)
        {
            for (var i = 1; i < section.Count; i++)
                total += section[i - 1].DistanceMetersTo(section[i]);
        }

        return total;
    }

    static (double East, double North)[] Loop(double width = 500, double height = 300, double shiftEast = 0, double shiftNorth = 0) =>
    [
        (shiftEast, shiftNorth),
        (shiftEast + width, shiftNorth),
        (shiftEast + width, shiftNorth + height),
        (shiftEast, shiftNorth + height),
        (shiftEast, shiftNorth),
    ];

    [TestMethod]
    public void Compare_IdenticalRoute_MatchesWithPerfectCoverageAndZeroMeanDistance()
    {
        var first = WalkFrom(Loop());
        var second = WalkFrom(Loop());

        var result = RouteSimilarity.Compare(first, second);

        Assert.IsTrue(result.IsMatch);
        Assert.AreEqual(1.0, result.Coverage, 1e-9);
        Assert.AreEqual(0.0, result.MeanDistanceMeters, 1e-6);
    }

    [TestMethod]
    public void Compare_SameRouteShiftedByOppositeSidewalkAndGpsDrift_Matches()
    {
        var first = WalkFrom(Loop(500, 300));
        var second = WalkFrom(Loop(500, 300, shiftEast: 15, shiftNorth: 15));

        var result = RouteSimilarity.Compare(first, second);

        Assert.IsTrue(result.IsMatch);
        Assert.IsGreaterThanOrEqualTo(RouteSimilarity.MinCoverage, result.Coverage);
    }

    [TestMethod]
    public void Compare_SameLoopWalkedInReverse_Matches()
    {
        var forward = Loop();
        var reversed = forward.Reverse().ToArray();

        var result = RouteSimilarity.Compare(WalkFrom(forward), WalkFrom(reversed));

        Assert.IsTrue(result.IsMatch);
        Assert.AreEqual(1.0, result.Coverage, 1e-9);
        Assert.AreEqual(0.0, result.MeanDistanceMeters, 1e-6);
    }

    [TestMethod]
    public void Compare_SameLoopStartedAtDifferentCorner_Matches()
    {
        var first = WalkFrom(Loop(500, 300));
        var second = WalkFrom([(500, 300), (0, 300), (0, 0), (500, 0), (500, 300)]);

        var result = RouteSimilarity.Compare(first, second);

        Assert.IsTrue(result.IsMatch);
    }

    [TestMethod]
    public void Compare_SameRouteWithSmallCornerShortcut_Matches()
    {
        var first = WalkFrom(Loop(400, 400));
        var second = WalkFrom([(0, 0), (400, 0), (400, 280), (280, 400), (0, 400), (0, 0)]);

        var result = RouteSimilarity.Compare(first, second);

        Assert.IsTrue(result.IsMatch);
    }

    [TestMethod]
    public void Compare_SameRouteWithBriefPauseAndResumeOnPath_Matches()
    {
        var first = WalkFrom(Loop(500, 300));
        var second = WalkFrom(
            [(0, 0), (500, 0), (500, 145), (500, 155), (500, 300), (0, 300), (0, 0)],
            resumeIndexes: [3]);

        var result = RouteSimilarity.Compare(first, second);

        Assert.IsTrue(result.IsMatch);
    }

    [TestMethod]
    public void Compare_SameStartAndSimilarDistance_ButResumedMilesAway_DoesNotMatch()
    {
        // Models the SPSCC Loop vs paused-and-resumed-in-downtown walk.
        var loop = WalkFrom(
            [(0, 0), (-500, 0), (-1500, 0), (-1500, 300), (-500, 300), (0, 0)]);
        var resumedFarAway = WalkFrom(
            [(0, 0), (-450, 0), (2000, 2200), (2000, 1200), (1000, 1200), (0, 1800)],
            resumeIndexes: [2]);

        Assert.IsTrue(RouteSimilarity.HasSimilarDistance(loop.DistanceMeters, resumedFarAway.DistanceMeters));

        var result = RouteSimilarity.Compare(loop, resumedFarAway);

        Assert.IsFalse(result.IsMatch);
        Assert.IsLessThan(0.5, result.Coverage);
    }

    [TestMethod]
    public void Compare_SameStartAndDistance_OppositeDirectionLoop_DoesNotMatch()
    {
        var west = WalkFrom(Loop(-500, 300));
        var east = WalkFrom(Loop(500, 300));

        var result = RouteSimilarity.Compare(west, east);

        Assert.IsFalse(result.IsMatch);
    }

    [TestMethod]
    public void Compare_SharedStemWithDifferentLoops_DoesNotMatch()
    {
        var northLoop = WalkFrom([(0, 0), (500, 0), (500, 250), (1000, 250), (1000, 0), (0, 0)]);
        var southLoop = WalkFrom([(0, 0), (500, 0), (500, -250), (1000, -250), (1000, 0), (0, 0)]);

        var result = RouteSimilarity.Compare(northLoop, southLoop);

        Assert.IsFalse(result.IsMatch);
    }

    [TestMethod]
    public void Compare_SameBoundingBoxAndSimilarDistance_DifferentPathInside_DoesNotMatch()
    {
        var perimeter = WalkFrom([(0, 0), (400, 0), (400, 400), (0, 400), (0, 0)]);
        var bowtie = WalkFrom([(0, 0), (400, 400), (400, 0), (0, 400), (0, 0)]);

        var result = RouteSimilarity.Compare(perimeter, bowtie);

        Assert.IsFalse(result.IsMatch);
    }

    [TestMethod]
    public void Compare_ParallelStreet80MetersAway_DoesNotMatch()
    {
        var first = WalkFrom([(0, 0), (1000, 0)]);
        var second = WalkFrom([(0, 80), (1000, 80)]);

        var result = RouteSimilarity.Compare(first, second);

        Assert.IsFalse(result.IsMatch);
    }

    [TestMethod]
    public void Compare_OutAndBackVsPointToPointOfSameDistance_DoesNotMatch()
    {
        var outAndBack = WalkFrom([(0, 0), (500, 0), (0, 0)]);
        var pointToPoint = WalkFrom([(0, 0), (1000, 0)]);

        var result = RouteSimilarity.Compare(outAndBack, pointToPoint);

        Assert.IsFalse(result.IsMatch);
    }

    [TestMethod]
    public void Compare_SameLoopWalkedTwice_DoesNotMatchSingleLap()
    {
        var oneLap = WalkFrom(Loop(400, 400));
        var twoLaps = WalkFrom([.. Loop(400, 400), .. Loop(400, 400).Skip(1)]);

        var result = RouteSimilarity.Compare(oneLap, twoLaps);

        Assert.IsFalse(result.IsMatch);
    }

    [TestMethod]
    public void Compare_MostlySameRouteWithFarAwayResumedTail_DoesNotMatchDueToMeanDistance()
    {
        var baseline = WalkFrom([(0, 0), (2000, 0)]);
        var withFarTail = WalkFrom(
            [(0, 0), (1850, 0), (1850, 2000), (2000, 2000)],
            resumeIndexes: [2]);

        var result = RouteSimilarity.Compare(baseline, withFarTail);

        Assert.IsFalse(result.IsMatch);
        Assert.IsGreaterThanOrEqualTo(RouteSimilarity.MinCoverage, result.Coverage);
    }

    [TestMethod]
    public void Compare_ShortWalksInPerpendicularDirections_DoNotMatch()
    {
        var north = WalkFrom([(0, 0), (0, 60)]);
        var east = WalkFrom([(0, 0), (60, 0)]);
        var northSlightlyShifted = WalkFrom([(8, 0), (8, 60)]);

        Assert.IsFalse(RouteSimilarity.Compare(north, east).IsMatch);
        Assert.IsTrue(RouteSimilarity.Compare(north, northSlightlyShifted).IsMatch);
    }

    [TestMethod]
    public void Compare_IsSymmetric()
    {
        var first = WalkFrom(Loop(500, 300));
        var second = WalkFrom([(0, 0), (500, 0), (500, 220), (350, 300), (0, 300), (0, 0)]);

        var forward = RouteSimilarity.Compare(first, second);
        var backward = RouteSimilarity.Compare(second, first);

        Assert.AreEqual(forward.IsMatch, backward.IsMatch);
        Assert.AreEqual(forward.Coverage, backward.Coverage, 1e-12);
        Assert.AreEqual(forward.MeanDistanceMeters, backward.MeanDistanceMeters, 1e-12);
    }

    [TestMethod]
    public void Compare_DegenerateOrInvalidTracks_ReturnNoMatch()
    {
        var valid = WalkFrom(Loop());
        var singlePoint = WalkBuilder.Create(distanceMeters: valid.DistanceMeters, points: [Point(0, 0)]);
        var stationary = WalkBuilder.Create(distanceMeters: valid.DistanceMeters, points: [Point(0, 0), Point(0, 0)]);
        var invalidCoords = WalkBuilder.Create(
            distanceMeters: valid.DistanceMeters,
            points: [LocationBuilder.At(double.NaN, 0), Point(100, 0)]);

        Assert.IsFalse(RouteSimilarity.Compare(valid, singlePoint).IsMatch);
        Assert.IsFalse(RouteSimilarity.Compare(valid, stationary).IsMatch);
        Assert.IsFalse(RouteSimilarity.Compare(valid, invalidCoords).IsMatch);
    }

    [TestMethod]
    public void AreasWithinTolerance_ChecksBoundingBoxGapAgainstCorridorTolerance()
    {
        var nearA = WalkArea.From([Point(0, 0), Point(500, 0)])!;
        var nearB = WalkArea.From([Point(0, 40), Point(500, 40)])!;
        var far = WalkArea.From([Point(0, 120), Point(500, 120)])!;

        Assert.IsTrue(RouteSimilarity.AreasWithinTolerance(nearA, nearB));
        Assert.IsFalse(RouteSimilarity.AreasWithinTolerance(nearA, far));
    }

    [TestMethod]
    public void HasSimilarDistance_EnforcesRatioAndHandlesEdgeValues()
    {
        Assert.IsTrue(RouteSimilarity.HasSimilarDistance(1000, 1250));
        Assert.IsFalse(RouteSimilarity.HasSimilarDistance(1000, 1251));
        Assert.IsTrue(RouteSimilarity.HasSimilarDistance(0, 0));
        Assert.IsFalse(RouteSimilarity.HasSimilarDistance(0, 100));
        Assert.IsFalse(RouteSimilarity.HasSimilarDistance(-10, -10));
        Assert.IsFalse(RouteSimilarity.HasSimilarDistance(double.NaN, 100));
        Assert.IsFalse(RouteSimilarity.HasSimilarDistance(double.PositiveInfinity, 100));
    }

    [TestMethod]
    public void CompareHistoryRows_MatchesSimilarRoutesAndRejectsDifferentRoutesFromSameStart()
    {
        var spscc = WalkFrom([(0, 0), (-500, 0), (-1500, 0), (-1500, 300), (-500, 300), (0, 0)]);
        var spsccReversed = WalkFrom([(0, 0), (-500, 300), (-1500, 300), (-1500, 0), (-500, 0), (0, 0)]);
        var olympia = WalkFrom([(0, 0), (-450, 0), (2000, 2200), (2000, 1200), (1000, 1200), (0, 1800)], resumeIndexes: [2]);

        var spsccRow = Traxxer2.Core.ViewModels.WalkHistoryRow.From(WalkListEntry.From(spscc));
        var reversedRow = Traxxer2.Core.ViewModels.WalkHistoryRow.From(WalkListEntry.From(spsccReversed));
        var olympiaRow = Traxxer2.Core.ViewModels.WalkHistoryRow.From(WalkListEntry.From(olympia));

        Assert.IsTrue(RouteSimilarity.Compare(spsccRow, reversedRow).IsMatch);
        Assert.IsFalse(RouteSimilarity.Compare(spsccRow, olympiaRow).IsMatch);
    }
}
