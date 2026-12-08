using Microsoft.Extensions.Time.Testing;
using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Tests.TestData;
using Traxxer2.Core.Tracking;
using Traxxer2.Core.Tracking.Filters;

namespace Traxxer2.Core.Tests.Tracking;

[TestClass]
public class TrackingSessionTests
{
    const double DistanceTolerance = 0.1;

    readonly FakeTimeProvider _time = new(new DateTimeOffset(2025, 1, 15, 8, 30, 0, TimeSpan.Zero));
    readonly TrackingOptions _options = new() { StopMinDuration = TimeSpan.FromSeconds(60) };
    readonly TrackingSession _session;

    public TrackingSessionTests()
    {
        var pipeline = new LocationFilterPipeline([new AccuracyFilter(_options), new MinMovementFilter(_options)]);
        _session = new TrackingSession(pipeline, _time, _options);
    }

    [TestMethod]
    public void NewSession_IsInactiveAndEmpty()
    {
        Assert.IsFalse(_session.IsActive);
        Assert.AreEqual(0, _session.TotalMeters);
        Assert.AreEqual(TimeSpan.Zero, _session.Elapsed);
        Assert.IsEmpty(_session.Points);
        Assert.IsNull(_session.StartedAt);
    }

    [TestMethod]
    public void Start_SeedsTrackWithStartLocation()
    {
        var start = LocationBuilder.At();

        _session.Start(start);

        Assert.IsTrue(_session.IsActive);
        Assert.AreEqual(0, _session.TotalMeters);
        Assert.HasCount(1, _session.Points);
        Assert.AreSame(start, _session.Points[0]);
        Assert.AreEqual(_time.GetLocalNow(), _session.StartedAt);
    }

    [TestMethod]
    public void Start_UsesLocalClockAndStoresItsOffset()
    {
        var localZone = TimeZoneInfo.CreateCustomTimeZone("WalkTime", TimeSpan.FromHours(-5), "WalkTime", "WalkTime");
        _time.SetLocalTimeZone(localZone);

        _session.Start(LocationBuilder.At());

        Assert.AreEqual(new DateTimeOffset(2025, 1, 15, 3, 30, 0, localZone.BaseUtcOffset), _session.StartedAt);
        Assert.AreEqual(localZone.BaseUtcOffset, _session.StartedAt!.Value.Offset);
    }

    [TestMethod]
    public void Start_LocalizesTheStartPointWithoutChangingItsInstant()
    {
        var localZone = TimeZoneInfo.CreateCustomTimeZone("WalkTime", TimeSpan.FromHours(2), "WalkTime", "WalkTime");
        _time.SetLocalTimeZone(localZone);
        var timestamp = new DateTimeOffset(2025, 1, 15, 8, 30, 0, TimeSpan.Zero);
        var start = LocationBuilder.At(timestamp: timestamp);

        _session.Start(start);

        Assert.AreEqual(timestamp, start.Timestamp);
        Assert.AreEqual(localZone.BaseUtcOffset, start.Timestamp.Offset);
        Assert.AreEqual(10, start.Timestamp.Hour);
    }

    [TestMethod]
    public void Start_WhenAlreadyActive_Throws()
    {
        _session.Start(LocationBuilder.At());

        Assert.Throws<InvalidOperationException>(() => _session.Start(LocationBuilder.At()));
    }

    [TestMethod]
    public void Process_BeforeStart_Rejects()
    {
        var decision = _session.Process(LocationBuilder.At());

        Assert.AreEqual(LocationDecision.Reject, decision);
        Assert.IsEmpty(_session.Points);
    }

    [TestMethod]
    public void Process_FixBeyondMinMovement_AddsPointAndDistance()
    {
        var start = LocationBuilder.At();
        _session.Start(start);
        var next = start.MetersNorthOf(10, accuracy: 5);

        var decision = _session.Process(next);

        Assert.AreEqual(LocationDecision.AddToTrack, decision);
        Assert.HasCount(2, _session.Points);
        Assert.AreSame(next, _session.Points[1]);
        Assert.AreEqual(10, _session.TotalMeters, DistanceTolerance);
    }

    [TestMethod]
    public void Process_LocalizesThePointTimestampWithoutChangingItsInstant()
    {
        var localZone = TimeZoneInfo.CreateCustomTimeZone("WalkTime", TimeSpan.FromHours(-7), "WalkTime", "WalkTime");
        _time.SetLocalTimeZone(localZone);
        _session.Start(LocationBuilder.At(accuracy: 5, timestamp: DateTimeOffset.UnixEpoch));
        var timestamp = new DateTimeOffset(2025, 1, 15, 12, 0, 0, TimeSpan.Zero);
        var next = LocationBuilder.At(40.0001, -75, accuracy: 5, timestamp: timestamp);

        _session.Process(next);

        Assert.AreEqual(timestamp, next.Timestamp);
        Assert.AreEqual(localZone.BaseUtcOffset, next.Timestamp.Offset);
        Assert.AreEqual(5, next.Timestamp.Hour);
    }

    [TestMethod]
    public void Process_MultipleFixes_AccumulatesDistanceFromLastAcceptedPoint()
    {
        var start = LocationBuilder.At();
        _session.Start(start);
        var second = start.MetersNorthOf(10);
        var third = second.MetersNorthOf(20);

        _session.Process(second);
        _session.Process(third);

        Assert.HasCount(3, _session.Points);
        Assert.AreEqual(30, _session.TotalMeters, DistanceTolerance);
    }

    [TestMethod]
    public void Process_FixBelowMinMovement_UpdatesPositionOnlyAndLeavesTrackUnchanged()
    {
        var start = LocationBuilder.At();
        _session.Start(start);

        var decision = _session.Process(start.MetersNorthOf(1));

        Assert.AreEqual(LocationDecision.UpdatePositionOnly, decision);
        Assert.HasCount(1, _session.Points);
        Assert.AreEqual(0, _session.TotalMeters);
    }

    [TestMethod]
    public void Process_FixesAreComparedAgainstLastAcceptedPoint()
    {
        var start = LocationBuilder.At();
        _session.Start(start);

        // Each fix is only ~1 m from the previous one, but they are measured against the last *accepted*
        // point (the start), so small steps do not get lost and the 3.5 m fix is accepted.
        Assert.AreEqual(LocationDecision.UpdatePositionOnly, _session.Process(start.MetersNorthOf(1)));
        Assert.AreEqual(LocationDecision.UpdatePositionOnly, _session.Process(start.MetersNorthOf(2)));
        var decision = _session.Process(start.MetersNorthOf(3.5));

        Assert.AreEqual(LocationDecision.AddToTrack, decision);
        Assert.HasCount(2, _session.Points);
        Assert.AreEqual(3.5, _session.TotalMeters, DistanceTolerance);
    }

    [TestMethod]
    public void Process_PoorAccuracy_RejectsAndLeavesTrackUnchanged()
    {
        var start = LocationBuilder.At();
        _session.Start(start);

        var decision = _session.Process(start.MetersNorthOf(50, accuracy: 100));

        Assert.AreEqual(LocationDecision.Reject, decision);
        Assert.HasCount(1, _session.Points);
        Assert.AreEqual(0, _session.TotalMeters);
    }

    [TestMethod]
    [DataRow(0.0)]
    [DataRow(-5.0)]
    public void Process_WithTimestampFilter_FixNotNewerThanLastPoint_IsDiscardedCompletely(double secondsLater)
    {
        var session = CreateSessionWithTimestampFilter();
        var start = LocationBuilder.At(accuracy: 5);
        session.Start(start);
        var second = start.MetersNorthOf(10, accuracy: 5, secondsLater: 5, speed: 1.4);
        session.Process(second);
        var speedBefore = session.CurrentSpeedMetersPerSecond;

        var replayed = second.MetersNorthOf(20, accuracy: 5, secondsLater: secondsLater, speed: 9);
        var decision = session.Process(replayed);

        Assert.AreEqual(LocationDecision.Reject, decision);
        Assert.HasCount(2, session.Points);
        Assert.AreSame(second, session.Points[1]);
        Assert.AreEqual(10, session.TotalMeters, DistanceTolerance);
        Assert.AreEqual(speedBefore, session.CurrentSpeedMetersPerSecond);
    }

    [TestMethod]
    public void Process_WithTimestampFilter_ReplayedBatchIsDiscardedAndNextNewFixIsAccepted()
    {
        var session = CreateSessionWithTimestampFilter();
        var start = LocationBuilder.At(accuracy: 5);
        session.Start(start);
        var latest = start.MetersNorthOf(20, accuracy: 5, secondsLater: 20);
        session.Process(latest);

        var decisions = new[] { 5, 10, 15, 20 }
            .Select(seconds => session.Process(start.MetersNorthOf(seconds, accuracy: 5, secondsLater: seconds)))
            .ToArray();
        var next = session.Process(latest.MetersNorthOf(10, accuracy: 5, secondsLater: 1));

        CollectionAssert.AreEqual(Enumerable.Repeat(LocationDecision.Reject, 4).ToArray(), decisions);
        Assert.AreEqual(LocationDecision.AddToTrack, next);
        Assert.HasCount(3, session.Points);
        Assert.AreEqual(30, session.TotalMeters, DistanceTolerance);
    }

    TrackingSession CreateSessionWithTimestampFilter()
    {
        var pipeline = new LocationFilterPipeline(
            [new TimestampOrderFilter(), new AccuracyFilter(_options), new MinMovementFilter(_options)]);
        return new TrackingSession(pipeline, _time, _options);
    }

    [TestMethod]
    public void CurrentSpeed_BeforeStart_IsNull()
    {
        Assert.IsNull(_session.CurrentSpeedMetersPerSecond);
    }

    [TestMethod]
    public void CurrentSpeed_RightAfterStart_IsNull()
    {
        _session.Start(LocationBuilder.At(accuracy: 5));

        // The start fix alone is not enough to work out how fast the user is going right now.
        Assert.IsNull(_session.CurrentSpeedMetersPerSecond);
    }

    [TestMethod]
    public void CurrentSpeed_AfterAnAcceptedFix_IsTheReportedSpeed()
    {
        var start = LocationBuilder.At(accuracy: 5);
        _session.Start(start);

        var decision = _session.Process(start.MetersNorthOf(10, accuracy: 5, secondsLater: 7, speed: 1.4));

        Assert.AreEqual(LocationDecision.AddToTrack, decision);
        Assert.AreEqual(1.4, _session.CurrentSpeedMetersPerSecond!.Value, 0.01);
    }

    [TestMethod]
    public void CurrentSpeed_WithoutReportedSpeed_IsWorkedOutFromTheFixes()
    {
        var start = LocationBuilder.At(accuracy: 5);
        _session.Start(start);

        _session.Process(start.MetersNorthOf(10, accuracy: 5, secondsLater: 5));

        Assert.AreEqual(2, _session.CurrentSpeedMetersPerSecond!.Value, 0.01);
    }

    [TestMethod]
    public void CurrentSpeed_FixThatOnlyUpdatesThePosition_StillFeedsTheEstimator()
    {
        var start = LocationBuilder.At(accuracy: 5);
        _session.Start(start);
        _session.Process(start.MetersNorthOf(10, accuracy: 5, secondsLater: 7, speed: 1.4));

        // Standing still: within the minimum movement, so the track is untouched but the speed must drop.
        var stationary = start.MetersNorthOf(10.5, accuracy: 5, secondsLater: 8, speed: 0);
        var decision = _session.Process(stationary);

        Assert.AreEqual(LocationDecision.UpdatePositionOnly, decision);
        Assert.HasCount(2, _session.Points);
        Assert.IsNull(_session.CurrentSpeedMetersPerSecond);
    }

    [TestMethod]
    public void CurrentSpeed_RejectedFix_IsIgnored()
    {
        var start = LocationBuilder.At(accuracy: 5);
        _session.Start(start);
        _session.Process(start.MetersNorthOf(10, accuracy: 5, secondsLater: 7, speed: 1.4));

        var decision = _session.Process(start.MetersNorthOf(500, accuracy: 100, secondsLater: 8, speed: 30));

        Assert.AreEqual(LocationDecision.Reject, decision);
        Assert.AreEqual(1.4, _session.CurrentSpeedMetersPerSecond!.Value, 0.01);
    }

    [TestMethod]
    public void CurrentSpeed_NoRecentFix_IsNull()
    {
        var start = LocationBuilder.At(accuracy: 5);
        _session.Start(start);
        _session.Process(start.MetersNorthOf(10, accuracy: 5, secondsLater: 7, speed: 1.4));

        _time.Advance(_options.SpeedStaleAfter + TimeSpan.FromSeconds(1));

        Assert.IsNull(_session.CurrentSpeedMetersPerSecond);
    }

    [TestMethod]
    public void CurrentSpeed_AfterStop_IsNull()
    {
        var start = LocationBuilder.At(accuracy: 5);
        _session.Start(start);
        _session.Process(start.MetersNorthOf(10, accuracy: 5, secondsLater: 7, speed: 1.4));

        _session.Stop();

        Assert.IsNull(_session.CurrentSpeedMetersPerSecond);
    }

    [TestMethod]
    public void CurrentSpeed_ASecondWalk_DoesNotInheritTheFirstWalksSpeed()
    {
        var start = LocationBuilder.At(accuracy: 5);
        _session.Start(start);
        _session.Process(start.MetersNorthOf(10, accuracy: 5, secondsLater: 7, speed: 1.4));
        _session.Stop();

        _session.Start(start);

        Assert.IsNull(_session.CurrentSpeedMetersPerSecond);
    }

    [TestMethod]
    public void Elapsed_WhileActive_FollowsTimeProvider()
    {
        _session.Start(LocationBuilder.At());

        _time.Advance(TimeSpan.FromSeconds(90));

        Assert.AreEqual(TimeSpan.FromSeconds(90), _session.Elapsed);
    }

    [TestMethod]
    public void Elapsed_AfterStop_IsFrozen()
    {
        _session.Start(LocationBuilder.At());
        _time.Advance(TimeSpan.FromMinutes(5));
        _session.Stop();

        _time.Advance(TimeSpan.FromMinutes(10));

        Assert.AreEqual(TimeSpan.FromMinutes(5), _session.Elapsed);
    }

    [TestMethod]
    public void Stop_ReturnsSummaryOfTheWalk()
    {
        var start = LocationBuilder.At();
        _session.Start(start);
        _time.Advance(TimeSpan.FromMinutes(1));
        var next = start.MetersNorthOf(25);
        _session.Process(next);
        _time.Advance(TimeSpan.FromMinutes(2));

        var summary = _session.Stop();

        Assert.IsFalse(_session.IsActive);
        Assert.AreEqual(_session.Id, summary.Id);
        Assert.AreEqual(new DateTimeOffset(2025, 1, 15, 8, 30, 0, TimeSpan.Zero), summary.StartedAt);
        Assert.AreEqual(TimeSpan.FromMinutes(3), summary.Duration);
        Assert.AreEqual(25, summary.DistanceMeters, DistanceTolerance);
        Assert.HasCount(2, summary.Points);
        Assert.AreSame(start, summary.Points[0]);
        Assert.AreSame(next, summary.Points[1]);
    }

    [TestMethod]
    public void Stop_PreservesTheTimeZoneWhereTheWalkStarted()
    {
        var originalZone = TimeZoneInfo.CreateCustomTimeZone("Original", TimeSpan.FromHours(-5), "Original", "Original");
        _time.SetLocalTimeZone(originalZone);
        _session.Start(LocationBuilder.At(timestamp: _time.GetUtcNow()));
        _time.SetLocalTimeZone(
            TimeZoneInfo.CreateCustomTimeZone("Current", TimeSpan.FromHours(10), "Current", "Current"));

        var summary = _session.Stop();

        Assert.AreEqual(originalZone.BaseUtcOffset, summary.StartedAt.Offset);
        Assert.AreEqual(3, summary.StartedAt.Hour);
        Assert.StartsWith("Night walk", Traxxer2.Core.Naming.FallbackWalkNamer.Name(summary.StartedAt));
    }

    [TestMethod]
    public void Stop_WhenNotActive_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => _session.Stop());
    }

    [TestMethod]
    public void Process_AfterStop_Rejects()
    {
        var start = LocationBuilder.At();
        _session.Start(start);
        _session.Stop();

        var decision = _session.Process(start.MetersNorthOf(50));

        Assert.AreEqual(LocationDecision.Reject, decision);
        Assert.HasCount(1, _session.Points);
    }

    [TestMethod]
    public void Start_AfterStop_ResetsDistanceTimeAndPoints()
    {
        var start = LocationBuilder.At();
        _session.Start(start);
        _time.Advance(TimeSpan.FromMinutes(5));
        _session.Process(start.MetersNorthOf(100));
        var firstId = _session.Id;
        _session.Stop();

        _session.Start(start);

        Assert.IsTrue(_session.IsActive);
        Assert.AreEqual(0, _session.TotalMeters);
        Assert.AreEqual(TimeSpan.Zero, _session.Elapsed);
        Assert.HasCount(1, _session.Points);
        Assert.AreNotEqual(firstId, _session.Id);
    }

    [TestMethod]
    public void Summary_PointsAreASnapshotUnaffectedByLaterSessions()
    {
        var start = LocationBuilder.At();
        _session.Start(start);
        var summary = _session.Stop();

        _session.Start(start);
        _session.Process(start.MetersNorthOf(50));

        Assert.HasCount(1, summary.Points);
    }

    [TestMethod]
    public void Process_SingleFixJumpingFarAwayAndBack_IsRemovedOnTheNextFix()
    {
        // A walker moving ~1.4 m/s, with one GPS glitch that reports a good accuracy but lands ~55 m away.
        var start = LocationBuilder.At(accuracy: 5);
        _session.Start(start);
        var first = start.MetersNorthOf(4.2, accuracy: 5, secondsLater: 3);
        var glitch = start.MetersNorthOf(60, accuracy: 5, secondsLater: 4);
        var next = start.MetersNorthOf(8.4, accuracy: 5, secondsLater: 6);

        _session.Process(first);
        var glitchDecision = _session.Process(glitch);

        // The glitch cannot be recognised until the following fix arrives.
        Assert.AreEqual(LocationDecision.AddToTrack, glitchDecision);
        Assert.AreEqual(60, _session.TotalMeters, DistanceTolerance);

        var nextDecision = _session.Process(next);

        Assert.AreEqual(LocationDecision.AddToTrack, nextDecision);
        Assert.HasCount(3, _session.Points);
        Assert.AreSame(start, _session.Points[0]);
        Assert.AreSame(first, _session.Points[1]);
        Assert.AreSame(next, _session.Points[2]);
        Assert.AreEqual(8.4, _session.TotalMeters, DistanceTolerance);
    }

    [TestMethod]
    public void Process_GlitchRightAfterStart_IsRemovedButTheStartPointIsKept()
    {
        var start = LocationBuilder.At(accuracy: 5);
        _session.Start(start);
        var glitch = start.MetersNorthOf(80, accuracy: 5, secondsLater: 1);
        var next = start.MetersNorthOf(4, accuracy: 5, secondsLater: 3);

        _session.Process(glitch);
        _session.Process(next);

        Assert.HasCount(2, _session.Points);
        Assert.AreSame(start, _session.Points[0]);
        Assert.AreSame(next, _session.Points[1]);
        Assert.AreEqual(4, _session.TotalMeters, DistanceTolerance);
    }

    [TestMethod]
    public void Process_StraightWalkWithLongSteps_KeepsEveryPoint()
    {
        var start = LocationBuilder.At(accuracy: 5);
        _session.Start(start);

        for (var i = 1; i <= 5; i++)
            _session.Process(start.MetersNorthOf(15 * i, accuracy: 5, secondsLater: 10 * i));

        Assert.HasCount(6, _session.Points);
        Assert.AreEqual(75, _session.TotalMeters, DistanceTolerance);
    }

    [TestMethod]
    public void Process_TurnbackWithShortLegs_IsNotTreatedAsAGlitch()
    {
        // Out-and-back turnaround with ~4 m between fixes: shorter than SpikeMinLegMeters, so the apex stays.
        var start = LocationBuilder.At(accuracy: 5);
        _session.Start(start);

        _session.Process(start.MetersNorthOf(4, accuracy: 5, secondsLater: 3));
        _session.Process(start.MetersNorthOf(8, accuracy: 5, secondsLater: 6));
        _session.Process(start.MetersNorthOf(4.5, accuracy: 5, secondsLater: 9));

        Assert.HasCount(4, _session.Points);
    }

    // GPS jitter of a person standing still: a fix a second, wandering 4 m either side of where they are, so most
    // fixes would extend the track if stops were not detected.
    static double Wobble(int second) => (second % 4) switch { 1 => 4, 3 => -4, _ => 0 };

    Location StandStill(Location origin, int seconds)
    {
        var last = origin;
        for (var second = 1; second <= seconds; second++)
        {
            last = origin.MetersNorthOf(Wobble(second), accuracy: 5, secondsLater: second);
            _session.Process(last);
        }

        return last;
    }

    [TestMethod]
    public void Process_StandingStillForAMinute_TakesBackTheWanderingAndMarksAStop()
    {
        var start = LocationBuilder.At(accuracy: 5);
        _session.Start(start);

        StandStill(start, 65);

        Assert.HasCount(1, _session.Stops);
        Assert.IsTrue(_session.IsStopped);
        Assert.AreEqual(0, _session.TotalMeters, DistanceTolerance);
        Assert.HasCount(1, _session.Points);
        Assert.AreSame(start, _session.Points[0]);

        var stop = _session.Stops[0];
        Assert.AreEqual(start.Timestamp, stop.StartedAt);
        Assert.AreEqual(TimeSpan.FromSeconds(65), stop.Duration);
        Assert.IsLessThan(2, stop.Location.DistanceMetersTo(start));
    }

    [TestMethod]
    public void Process_StandingStillForLessThanAMinute_IsNotAStopButTheJitterIsTakenBack()
    {
        var start = LocationBuilder.At(accuracy: 5);
        _session.Start(start);

        StandStill(start, 40);

        Assert.IsEmpty(_session.Stops);
        Assert.IsFalse(_session.IsStopped);

        // The jitter winds back and forth far more than a real path could within a few meters: it is a knot.
        Assert.HasCount(1, _session.Points);
        Assert.AreEqual(0, _session.TotalMeters, DistanceTolerance);
    }

    [TestMethod]
    public void Process_DawdlingBrieflyOnAWalk_TakesBackTheKnotAndCarriesOnFromWhereTheUserArrived()
    {
        var start = LocationBuilder.At(accuracy: 5);
        _session.Start(start);
        var arrival = start;
        for (var i = 1; i <= 10; i++)
        {
            arrival = start.MetersNorthOf(4.2 * i, accuracy: 5, secondsLater: 3 * i);
            _session.Process(arrival);
        }

        StandStill(arrival, 35);
        for (var k = 1; k <= 10; k++)
            _session.Process(arrival.MetersNorthOf(4.2 * k, accuracy: 5, secondsLater: 35 + 3 * k));

        Assert.IsEmpty(_session.Stops);
        Assert.AreEqual(84, _session.TotalMeters, DistanceTolerance);

        // None of the jitter is left: the track heads north all the way.
        for (var i = 1; i < _session.Points.Count; i++)
            Assert.IsGreaterThan(_session.Points[i - 1].Latitude, _session.Points[i].Latitude);
    }

    [TestMethod]
    public void Process_TurningBackOnAPath_KeepsTheWholeTurn()
    {
        // 100 m up a path and back down its other side, 4 m between fixes.
        var start = LocationBuilder.At(accuracy: 5);
        _session.Start(start);
        var otherSide = start.Longitude + 1.5 / (111_194.93 * Math.Cos(start.Latitude * Math.PI / 180));
        for (var i = 1; i <= 25; i++)
            _session.Process(start.MetersNorthOf(4 * i, accuracy: 5, secondsLater: 3 * i));
        for (var i = 24; i >= 0; i--)
        {
            var back = start.MetersNorthOf(4 * i, accuracy: 5, secondsLater: 3 * (50 - i));
            _session.Process(LocationBuilder.At(back.Latitude, otherSide, accuracy: 5, timestamp: back.Timestamp));
        }

        Assert.HasCount(51, _session.Points);
        Assert.IsEmpty(_session.Stops);
    }

    [TestMethod]
    public void Process_DawdlingJustAfterAStop_DoesNotTakeBackThePointTheStopBeganAt()
    {
        var start = LocationBuilder.At(accuracy: 5);
        _session.Start(start);
        var arrival = start;
        for (var i = 1; i <= 10; i++)
        {
            arrival = start.MetersNorthOf(4 * i, accuracy: 5, secondsLater: 3 * i);
            _session.Process(arrival);
        }

        StandStill(arrival, 65);
        Assert.IsTrue(_session.IsStopped);
        var pointsAtStop = _session.Points.Count;
        var stopPoint = _session.Points[^1];

        // Back the way they came, then dawdling among the points of the approach to the stop.
        var left = arrival;
        for (var k = 1; k <= 4; k++)
        {
            left = arrival.MetersNorthOf(-4 * k, accuracy: 5, secondsLater: 65 + k);
            _session.Process(left);
        }

        StandStill(left, 40);

        Assert.IsFalse(_session.IsStopped);
        Assert.HasCount(1, _session.Stops);
        Assert.HasCount(pointsAtStop, _session.Points);
        Assert.AreSame(stopPoint, _session.Points[^1]);
    }

    [TestMethod]
    public void Process_WithKnotRemovalTurnedOff_KeepsTheJitter()
    {
        var options = new TrackingOptions { KnotMinPathMeters = 0 };
        var pipeline = new LocationFilterPipeline([new AccuracyFilter(options), new MinMovementFilter(options)]);
        var session = new TrackingSession(pipeline, _time, options);
        var start = LocationBuilder.At(accuracy: 5);
        session.Start(start);

        for (var second = 1; second <= 40; second++)
            session.Process(start.MetersNorthOf(Wobble(second), accuracy: 5, secondsLater: second));

        Assert.HasCount(41, session.Points);
        Assert.AreEqual(160, session.TotalMeters, DistanceTolerance);
    }

    [TestMethod]
    public void Process_WhileStopped_OnlyUpdatesThePosition()
    {
        var start = LocationBuilder.At(accuracy: 5);
        _session.Start(start);
        StandStill(start, 59);

        var decision = _session.Process(start.MetersNorthOf(4, accuracy: 5, secondsLater: 60));
        var next = _session.Process(start.MetersNorthOf(-4, accuracy: 5, secondsLater: 61));

        Assert.AreEqual(LocationDecision.UpdatePositionOnly, decision);
        Assert.AreEqual(LocationDecision.UpdatePositionOnly, next);
        Assert.HasCount(1, _session.Points);
    }

    [TestMethod]
    public void Process_WhenAStopBegins_VersionChangesEvenThoughNoPointWasAdded()
    {
        var start = LocationBuilder.At(accuracy: 5);
        _session.Start(start);
        StandStill(start, 59);
        var before = _session.Version;

        _session.Process(start.MetersNorthOf(4, accuracy: 5, secondsLater: 60));

        Assert.AreNotEqual(before, _session.Version);
    }

    [TestMethod]
    public void Process_WhileStopped_SpeedIsUnknown()
    {
        var start = LocationBuilder.At(accuracy: 5);
        _session.Start(start);

        StandStill(start, 65);

        Assert.IsTrue(_session.IsStopped);
        Assert.IsNull(_session.CurrentSpeedMetersPerSecond);
    }

    [TestMethod]
    public void Process_WalkingThenStandingStill_KeepsTheWalkAndMarksTheStopWhereItEnded()
    {
        var start = LocationBuilder.At(accuracy: 5);
        _session.Start(start);
        Location arrival = start;
        for (var i = 1; i <= 10; i++)
        {
            arrival = start.MetersNorthOf(4.2 * i, accuracy: 5, secondsLater: 3 * i);
            _session.Process(arrival);
        }

        StandStill(arrival, 100);

        Assert.HasCount(1, _session.Stops);
        Assert.IsGreaterThan(25, _session.TotalMeters);
        Assert.IsLessThan(42.5, _session.TotalMeters);
        Assert.IsLessThan(8, _session.Stops[0].Location.DistanceMetersTo(arrival));
    }

    [TestMethod]
    public void Process_SettingOffAfterAStop_EndsTheStopAndExtendsTheTrackAgain()
    {
        var start = LocationBuilder.At(accuracy: 5);
        _session.Start(start);
        StandStill(start, 65);

        for (var k = 1; k <= 10; k++)
            _session.Process(start.MetersNorthOf(4 * k, accuracy: 5, secondsLater: 65 + k));

        Assert.IsFalse(_session.IsStopped);
        Assert.HasCount(1, _session.Stops);
        Assert.AreEqual(40, _session.TotalMeters, DistanceTolerance);
        Assert.AreSame(start, _session.Points[0]);
        // The stop lasted until the last fix still within its radius (8 m from the center).
        Assert.AreEqual(TimeSpan.FromSeconds(67), _session.Stops[0].Duration);
    }

    [TestMethod]
    public void Process_TwoStopsOnOneWalk_RecordsBoth()
    {
        var start = LocationBuilder.At(accuracy: 5);
        _session.Start(start);
        StandStill(start, 65);

        var second = start.MetersNorthOf(200, accuracy: 5, secondsLater: 100);
        _session.Process(start.MetersNorthOf(100, accuracy: 5, secondsLater: 85));
        _session.Process(second);
        StandStill(second, 65);

        Assert.HasCount(2, _session.Stops);
        Assert.IsGreaterThan(150, _session.Stops[1].Location.DistanceMetersTo(_session.Stops[0].Location));
    }

    [TestMethod]
    public void Process_ShufflingAboutASpot_RecordsOneLongStopInsteadOfSeveralNeighbouringOnes()
    {
        var start = LocationBuilder.At(accuracy: 5);
        _session.Start(start);
        StandStill(start, 65);
        Assert.HasCount(1, _session.Stops);

        // The user drifts out of the first stop's radius and stays put again 15 m on.
        StandStill(start.MetersNorthOf(15, accuracy: 5, secondsLater: 65), 65);

        Assert.HasCount(1, _session.Stops);
        Assert.IsTrue(_session.IsStopped);
        var stop = _session.Stops[0];
        Assert.AreEqual(start.Timestamp, stop.StartedAt);
        Assert.AreEqual(TimeSpan.FromSeconds(130), stop.Duration);

        // What the user did in between is not walking: the track and distance are taken back to where they arrived.
        Assert.HasCount(1, _session.Points);
        Assert.AreSame(start, _session.Points[0]);
        Assert.AreEqual(0, _session.TotalMeters, DistanceTolerance);
    }

    [TestMethod]
    public void Process_ShufflingAboutASpot_ThenLeaving_KeepsOneStopAndExtendsTheTrackAgain()
    {
        var start = LocationBuilder.At(accuracy: 5);
        _session.Start(start);
        StandStill(start, 65);
        var shuffled = start.MetersNorthOf(15, accuracy: 5, secondsLater: 65);
        StandStill(shuffled, 65);

        for (var k = 1; k <= 10; k++)
            _session.Process(shuffled.MetersNorthOf(4 * k, accuracy: 5, secondsLater: 65 + k));

        Assert.IsFalse(_session.IsStopped);
        Assert.HasCount(1, _session.Stops);
        Assert.IsGreaterThan(30, _session.TotalMeters);
        Assert.IsGreaterThan(1, _session.Points.Count);
    }

    [TestMethod]
    public void Stop_ReturnsTheStopsOfTheWalk()
    {
        var start = LocationBuilder.At(accuracy: 5);
        _session.Start(start);
        StandStill(start, 65);

        var summary = _session.Stop();

        Assert.HasCount(1, summary.Stops);
        Assert.AreEqual(_session.Stops[0], summary.Stops[0]);
        Assert.IsFalse(_session.IsStopped);
    }

    [TestMethod]
    public void Start_AfterAWalkWithStops_ClearsThem()
    {
        var start = LocationBuilder.At(accuracy: 5);
        _session.Start(start);
        StandStill(start, 65);
        _session.Stop();

        _session.Start(start);

        Assert.IsEmpty(_session.Stops);
        Assert.IsFalse(_session.IsStopped);
    }

    // ---------------------------------------------------------------- Resume

    static WalkSummary EarlierWalk(IReadOnlyList<WalkStop>? stops = null) =>
        WalkBuilder.Create(
            distanceMeters: 500,
            points:
            [
                LocationBuilder.At(40.0, -75.0, accuracy: 5),
                LocationBuilder.At(40.004, -75.0, accuracy: 5),
            ],
            stops: stops);

    // About 11 km from where the earlier walk ended.
    static Location FarAway() => LocationBuilder.At(40.1, -75.0, accuracy: 5);

    [TestMethod]
    public void Resume_ContinuesTheEarlierWalkFromTheResumeLocation()
    {
        var earlier = EarlierWalk();
        var here = FarAway();

        _session.Resume(earlier, here);

        Assert.IsTrue(_session.IsActive);
        Assert.AreEqual(earlier.Id, _session.Id);
        Assert.AreEqual(earlier.StartedAt, _session.StartedAt);
        Assert.HasCount(3, _session.Points);
        Assert.AreSame(earlier.Points[0], _session.Points[0]);
        Assert.AreSame(earlier.Points[1], _session.Points[1]);
        Assert.AreSame(here, _session.Points[2]);
    }

    [TestMethod]
    public void Resume_DoesNotCountTheWayToTheResumeLocation()
    {
        _session.Resume(EarlierWalk(), FarAway());

        Assert.AreEqual(500, _session.TotalMeters);
    }

    [TestMethod]
    public void Resume_DoesNotCountTheTimeSinceTheWalkEnded()
    {
        var earlier = EarlierWalk();
        _time.Advance(TimeSpan.FromHours(3));

        _session.Resume(earlier, FarAway());

        Assert.AreEqual(earlier.Duration, _session.Elapsed);

        _time.Advance(TimeSpan.FromMinutes(2));

        Assert.AreEqual(earlier.Duration + TimeSpan.FromMinutes(2), _session.Elapsed);
    }

    [TestMethod]
    public void Resume_ThenProcess_AddsOnlyTheNewDistance()
    {
        var here = FarAway();
        _session.Resume(EarlierWalk(), here);

        var decision = _session.Process(here.MetersNorthOf(30, accuracy: 5, secondsLater: 20));

        Assert.AreEqual(LocationDecision.AddToTrack, decision);
        Assert.HasCount(4, _session.Points);
        Assert.AreEqual(530, _session.TotalMeters, DistanceTolerance);
    }

    [TestMethod]
    public void Resume_ThenDawdlingWhereTheEarlierWalkEnded_KeepsTheResumeLocation()
    {
        var earlier = EarlierWalk();
        var here = earlier.Points[^1].MetersNorthOf(3, accuracy: 5);
        _session.Resume(earlier, here);

        StandStill(here, 40);

        Assert.HasCount(earlier.Points.Count + 1, _session.Points);
        Assert.AreSame(here, _session.Points[^1]);
        Assert.AreEqual(500, _session.TotalMeters, DistanceTolerance);
    }

    [TestMethod]
    public void Resume_ThenStop_ReturnsTheWholeWalkUnderTheSameId()
    {
        var earlier = EarlierWalk();
        var here = FarAway();
        _session.Resume(earlier, here);
        var next = here.MetersNorthOf(30, accuracy: 5, secondsLater: 20);
        _session.Process(next);
        _time.Advance(TimeSpan.FromMinutes(5));

        var summary = _session.Stop();

        Assert.AreEqual(earlier.Id, summary.Id);
        Assert.AreEqual(earlier.StartedAt, summary.StartedAt);
        Assert.AreEqual(earlier.Duration + TimeSpan.FromMinutes(5), summary.Duration);
        Assert.AreEqual(530, summary.DistanceMeters, DistanceTolerance);
        Assert.HasCount(4, summary.Points);
        Assert.AreSame(next, summary.Points[3]);
    }

    [TestMethod]
    public void Resume_ThenStop_KeepsTheNameOfTheEarlierWalk()
    {
        var earlier = EarlierWalk() with { Name = "Lakeside loop", NameIsAutomatic = false, NamePending = false };
        _session.Resume(earlier, FarAway());

        var summary = _session.Stop();

        Assert.AreEqual("Lakeside loop", summary.Name);
        Assert.IsFalse(summary.NameIsAutomatic);
        Assert.IsFalse(summary.NamePending);
    }

    [TestMethod]
    public void Resume_ThenStop_KeepsAnAutomaticNameThatIsStillPending()
    {
        var earlier = EarlierWalk() with { Name = "Morning walk", NameIsAutomatic = true, NamePending = true };
        _session.Resume(earlier, FarAway());

        var summary = _session.Stop();

        Assert.AreEqual("Morning walk", summary.Name);
        Assert.IsTrue(summary.NameIsAutomatic);
        Assert.IsTrue(summary.NamePending);
    }

    [TestMethod]
    public void Resume_ThenStop_QueuesAnAutomaticNameToBeChosenAgain()
    {
        var earlier = EarlierWalk() with { Name = "Elm Street", NameIsAutomatic = true, NamePending = false };
        _session.Resume(earlier, FarAway());

        var summary = _session.Stop();

        Assert.AreEqual("Elm Street", summary.Name);
        Assert.IsTrue(summary.NameIsAutomatic);
        Assert.IsTrue(summary.NamePending);
    }

    [TestMethod]
    public void Resume_KeepsTheStopsOfTheEarlierWalk()
    {
        var earlierStop = new WalkStop(LocationBuilder.At(40.002, -75.0), DateTimeOffset.UnixEpoch, TimeSpan.FromMinutes(3));
        _session.Resume(EarlierWalk([earlierStop]), FarAway());

        Assert.HasCount(1, _session.Stops);
        Assert.AreEqual(earlierStop, _session.Stops[0]);
        Assert.HasCount(1, _session.Stop().Stops);
    }

    [TestMethod]
    public void Resume_StandingStillAtTheResumeLocation_AddsAStopAfterTheEarlierOnes()
    {
        var earlierStop = new WalkStop(LocationBuilder.At(40.002, -75.0), DateTimeOffset.UnixEpoch, TimeSpan.FromMinutes(3));
        var here = FarAway();
        _session.Resume(EarlierWalk([earlierStop]), here);

        StandStill(here, 65);

        Assert.HasCount(2, _session.Stops);
        Assert.AreEqual(earlierStop, _session.Stops[0]);
        Assert.IsLessThan(2, _session.Stops[1].Location.DistanceMetersTo(here));
        Assert.AreEqual(500, _session.TotalMeters, DistanceTolerance);
    }

    [TestMethod]
    public void Resume_StandingStill_NeverTakesBackTheEarlierTrack()
    {
        var here = FarAway();
        var later = here.Timestamp.AddHours(1);
        var earlier = WalkBuilder.Create(
            distanceMeters: 500,
            points:
            [
                LocationBuilder.At(40.0, -75.0, accuracy: 5, timestamp: later),
                LocationBuilder.At(40.004, -75.0, accuracy: 5, timestamp: later),
            ]);
        _session.Resume(earlier, here);

        StandStill(here, 65);

        Assert.HasCount(1, _session.Stops);
        Assert.HasCount(3, _session.Points);
        Assert.AreEqual(500, _session.TotalMeters, DistanceTolerance);
    }

    [TestMethod]
    public void Resume_TheResumeLocationIsNeverTakenForASpike()
    {
        var earlier = EarlierWalk();
        var here = earlier.Points[1].MetersNorthOf(100, accuracy: 5);
        _session.Resume(earlier, here);

        // Back near where the earlier walk ended: from the earlier walk's last point, the resume location looks like a detour.
        var decision = _session.Process(earlier.Points[1].MetersNorthOf(5, accuracy: 5, secondsLater: 30));

        Assert.AreEqual(LocationDecision.AddToTrack, decision);
        Assert.HasCount(4, _session.Points);
        Assert.AreSame(here, _session.Points[2]);
    }

    [TestMethod]
    public void Resume_ChangesTheVersion()
    {
        var before = _session.Version;

        _session.Resume(EarlierWalk(), FarAway());

        Assert.AreNotEqual(before, _session.Version);
    }

    [TestMethod]
    public void Resume_WhenAlreadyActive_Throws()
    {
        _session.Start(LocationBuilder.At());

        Assert.Throws<InvalidOperationException>(() => _session.Resume(EarlierWalk(), FarAway()));
    }

    [TestMethod]
    public void Resume_NullArguments_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => _session.Resume(null!, FarAway()));
        Assert.Throws<ArgumentNullException>(() => _session.Resume(EarlierWalk(), null!));
    }

    [TestMethod]
    public void Start_HasNoGaps()
    {
        _session.Start(LocationBuilder.At());

        Assert.IsEmpty(_session.ResumeIndexes);
        Assert.IsEmpty(_session.Stop().ResumeIndexes);
    }

    [TestMethod]
    public void Resume_MarksTheResumeLocationAsTheEndOfAGap()
    {
        var here = FarAway();

        _session.Resume(EarlierWalk(), here);

        CollectionAssert.AreEqual(new[] { 2 }, _session.ResumeIndexes.ToArray());
        Assert.AreSame(here, _session.Points[2]);
    }

    [TestMethod]
    public void Resume_ThenStop_ReturnsTheGapWithTheWalk()
    {
        var here = FarAway();
        _session.Resume(EarlierWalk(), here);
        _session.Process(here.MetersNorthOf(30, accuracy: 5, secondsLater: 20));

        var summary = _session.Stop();

        CollectionAssert.AreEqual(new[] { 2 }, summary.ResumeIndexes.ToArray());
        Assert.HasCount(4, summary.Points);
    }

    [TestMethod]
    public void Resume_KeepsTheGapsOfTheEarlierWalkAndAddsOne()
    {
        var earlier = WalkBuilder.Create(
            distanceMeters: 500,
            points:
            [
                LocationBuilder.At(40.0, -75.0, accuracy: 5),
                LocationBuilder.At(40.004, -75.0, accuracy: 5),
                LocationBuilder.At(40.05, -75.0, accuracy: 5),
            ],
            resumeIndexes: [2]);

        _session.Resume(earlier, FarAway());

        CollectionAssert.AreEqual(new[] { 2, 3 }, _session.ResumeIndexes.ToArray());
    }

    [TestMethod]
    public void Resume_SeveralTimes_RecordsEveryGapInOrder()
    {
        var first = FarAway();
        _session.Resume(EarlierWalk(), first);
        _session.Process(first.MetersNorthOf(30, accuracy: 5, secondsLater: 20));
        var afterFirstResume = _session.Stop();

        var third = LocationBuilder.At(40.2, -75.0, accuracy: 5);
        _session.Resume(afterFirstResume, third);
        var summary = _session.Stop();

        CollectionAssert.AreEqual(new[] { 2, 4 }, summary.ResumeIndexes.ToArray());
        Assert.HasCount(5, summary.Points);
        Assert.AreSame(third, summary.Points[4]);
        Assert.AreEqual(530, summary.DistanceMeters, DistanceTolerance);
    }

    [TestMethod]
    public void Resume_IgnoresGapsOfTheEarlierWalkThatJoinNoTwoPoints()
    {
        var earlier = EarlierWalk() with { ResumeIndexes = [0, 5, 1, 1, -3] };

        _session.Resume(earlier, FarAway());

        CollectionAssert.AreEqual(new[] { 1, 2 }, _session.ResumeIndexes.ToArray());
    }

    [TestMethod]
    public void Resume_FromAWalkWithoutPoints_HasNoGap()
    {
        _session.Resume(WalkBuilder.Create(points: []), FarAway());

        Assert.IsEmpty(_session.ResumeIndexes);
        Assert.HasCount(1, _session.Points);
    }

    [TestMethod]
    public void Resume_StandingStill_KeepsTheGapAtTheResumeLocation()
    {
        var here = FarAway();
        _session.Resume(EarlierWalk(), here);

        StandStill(here, 65);

        CollectionAssert.AreEqual(new[] { 2 }, _session.ResumeIndexes.ToArray());
        Assert.AreSame(here, _session.Points[2]);
    }

    [TestMethod]
    public void Start_AfterAResumedWalk_HasNoGaps()
    {
        _session.Resume(EarlierWalk(), FarAway());
        _session.Stop();

        _session.Start(LocationBuilder.At());

        Assert.IsEmpty(_session.ResumeIndexes);
        Assert.IsEmpty(_session.Stop().ResumeIndexes);
    }

    [TestMethod]
    public void Start_AfterAResumedWalk_StartsANewUnnamedWalk()
    {
        var earlier = EarlierWalk() with { Name = "Lakeside loop", NameIsAutomatic = false };
        _session.Resume(earlier, FarAway());
        _session.Stop();

        _session.Start(LocationBuilder.At());
        var summary = _session.Stop();

        Assert.AreNotEqual(earlier.Id, summary.Id);
        Assert.IsNull(summary.Name);
        Assert.AreEqual(0, summary.DistanceMeters);
        Assert.HasCount(1, summary.Points);
    }

    // ---------------------------------------------------------------- Return to start

    [TestMethod]
    public void Process_LeavingAndReturningToStart_SetsHasReturnedToStartIncludingStationaryConfirmation()
    {
        var start = LocationBuilder.At(accuracy: 5);
        _session.Start(start);
        Assert.IsFalse(_session.HasReturnedToStart);

        _session.Process(start.MetersNorthOf(60, accuracy: 5, secondsLater: 30));
        _session.Process(start.MetersNorthOf(70, accuracy: 5, secondsLater: 40));
        Assert.IsFalse(_session.HasReturnedToStart);

        // First fix back at the start extends the track; the second is stationary (UpdatePositionOnly) and confirms arrival.
        var arrived = start.MetersNorthOf(10, accuracy: 5, secondsLater: 80);
        Assert.AreEqual(LocationDecision.AddToTrack, _session.Process(arrived));
        Assert.IsFalse(_session.HasReturnedToStart);

        var stillThere = arrived.MetersNorthOf(0.5, accuracy: 5, secondsLater: 81);
        Assert.AreEqual(LocationDecision.UpdatePositionOnly, _session.Process(stillThere));
        Assert.IsTrue(_session.HasReturnedToStart);
    }

    [TestMethod]
    public void Process_InaccurateFixesDoNotArmOrTriggerReturnToStart()
    {
        var start = LocationBuilder.At(accuracy: 5);
        _session.Start(start);

        _session.Process(start.MetersNorthOf(100, accuracy: 100, secondsLater: 10));
        _session.Process(start.MetersNorthOf(110, accuracy: 100, secondsLater: 20));
        _session.Process(start.MetersNorthOf(5, accuracy: 5, secondsLater: 30));
        _session.Process(start.MetersNorthOf(5, accuracy: 5, secondsLater: 31));

        Assert.IsFalse(_session.HasReturnedToStart);
    }

    [TestMethod]
    public void Stop_ClearsHasReturnedToStart()
    {
        var start = LocationBuilder.At(accuracy: 5);
        _session.Start(start);
        _session.Process(start.MetersNorthOf(60, accuracy: 5, secondsLater: 30));
        _session.Process(start.MetersNorthOf(70, accuracy: 5, secondsLater: 40));
        _session.Process(start.MetersNorthOf(10, accuracy: 5, secondsLater: 80));
        _session.Process(start.MetersNorthOf(5, accuracy: 5, secondsLater: 81));
        Assert.IsTrue(_session.HasReturnedToStart);

        _session.Stop();

        Assert.IsFalse(_session.HasReturnedToStart);
    }

    [TestMethod]
    public void Resume_AtTheOriginalStart_StartsUnarmedUntilTheUserLeavesAgain()
    {
        var start = LocationBuilder.At(40.0, -75.0, accuracy: 5);
        var earlier = WalkBuilder.Create(
            distanceMeters: 200,
            points: [start, start.MetersNorthOf(100, accuracy: 5), start.MetersNorthOf(5, accuracy: 5)]);

        _session.Resume(earlier, start.MetersNorthOf(3, accuracy: 5, secondsLater: 10));
        _session.Process(start.MetersNorthOf(4, accuracy: 5, secondsLater: 11));
        _session.Process(start.MetersNorthOf(2, accuracy: 5, secondsLater: 12));

        Assert.IsFalse(_session.HasReturnedToStart);

        // Leaving again and returning arms and detects the return.
        _session.Process(start.MetersNorthOf(60, accuracy: 5, secondsLater: 40));
        _session.Process(start.MetersNorthOf(70, accuracy: 5, secondsLater: 50));
        _session.Process(start.MetersNorthOf(10, accuracy: 5, secondsLater: 90));
        _session.Process(start.MetersNorthOf(5, accuracy: 5, secondsLater: 91));

        Assert.IsTrue(_session.HasReturnedToStart);
    }

    [TestMethod]
    public void Resume_FarFromOriginalStart_DetectsReturnToOriginalStart()
    {
        var start = LocationBuilder.At(40.0, -75.0, accuracy: 5);
        var earlier = WalkBuilder.Create(
            distanceMeters: 100,
            points: [start, start.MetersNorthOf(100, accuracy: 5)]);

        var resumeAt = start.MetersNorthOf(120, accuracy: 5, secondsLater: 60);
        _session.Resume(earlier, resumeAt);
        _session.Process(start.MetersNorthOf(100, accuracy: 5, secondsLater: 70));
        _session.Process(start.MetersNorthOf(10, accuracy: 5, secondsLater: 120));
        _session.Process(start.MetersNorthOf(5, accuracy: 5, secondsLater: 121));

        Assert.IsTrue(_session.HasReturnedToStart);
    }

    [TestMethod]
    public void EstimateReturn_WithFewerThanTwoPoints_ReturnsNull()
    {
        Assert.IsNull(_session.EstimateReturn());

        _session.Start(LocationBuilder.At(accuracy: 5));

        Assert.IsEmpty(_session.GetReturnRoute().Points);
        Assert.IsNull(_session.EstimateReturn());
    }

    [TestMethod]
    public void GetReturnRoute_CachesUntilTrackVersionChanges()
    {
        var start = LocationBuilder.At(accuracy: 5);
        _session.Start(start);
        _session.Process(start.MetersNorthOf(100, accuracy: 5, secondsLater: 60));

        var first = _session.GetReturnRoute();
        var second = _session.GetReturnRoute();

        Assert.AreSame(first, second);

        _session.Process(start.MetersNorthOf(200, accuracy: 5, secondsLater: 120));
        var updated = _session.GetReturnRoute();

        Assert.AreNotSame(first, updated);
        Assert.AreEqual(200, updated.Meters, 2);
    }

    [TestMethod]
    public void EstimateReturn_UsesSessionClockLocalTimeZoneAndUpdatesAsClockAdvances()
    {
        var pacific = TimeZoneInfo.CreateCustomTimeZone("Test-UTC-8", TimeSpan.FromHours(-8), "Test", "Test");
        _time.SetLocalTimeZone(pacific);
        var start = LocationBuilder.At(accuracy: 5);
        _session.Start(start);
        _session.Process(start.MetersNorthOf(300, accuracy: 5, secondsLater: 300));
        _time.Advance(TimeSpan.FromSeconds(300));

        var estimate = _session.EstimateReturn();

        Assert.IsNotNull(estimate);
        Assert.AreEqual(300, estimate.Meters, 2);
        Assert.AreEqual(300, estimate.Duration.TotalSeconds, 2);
        Assert.AreEqual(pacific.BaseUtcOffset, estimate.Arrival.Offset);
        // 08:35 UTC in UTC-8 is 00:35 local; +5 min = 00:40 local.
        Assert.AreEqual(0, (estimate.Arrival - new DateTimeOffset(2025, 1, 15, 0, 40, 0, pacific.BaseUtcOffset)).TotalSeconds, 2);

        // Advancing another 60 s slows average speed to 300 m / 360 s = 6 min back; 00:36 + 6 min = 00:42 local.
        _time.Advance(TimeSpan.FromSeconds(60));
        var later = _session.EstimateReturn();

        Assert.IsNotNull(later);
        Assert.AreEqual(360, later.Duration.TotalSeconds, 2);
        Assert.AreEqual(0, (later.Arrival - new DateTimeOffset(2025, 1, 15, 0, 42, 0, pacific.BaseUtcOffset)).TotalSeconds, 2);
    }
}
