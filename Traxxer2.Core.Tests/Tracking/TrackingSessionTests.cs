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
    readonly TrackingOptions _options = new();
    readonly TrackingSession _session;

    public TrackingSessionTests()
    {
        var pipeline = new LocationFilterPipeline([new AccuracyFilter(_options), new MinMovementFilter(_options)]);
        _session = new TrackingSession(pipeline, _time);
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
        return new TrackingSession(pipeline, _time);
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
    public void Process_StandingStillForLessThanAMinute_IsNotAStop()
    {
        var start = LocationBuilder.At(accuracy: 5);
        _session.Start(start);

        StandStill(start, 40);

        Assert.IsEmpty(_session.Stops);
        Assert.IsFalse(_session.IsStopped);
        Assert.IsGreaterThan(50, _session.TotalMeters);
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
}
