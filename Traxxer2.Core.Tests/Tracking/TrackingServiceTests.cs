using Microsoft.Extensions.Time.Testing;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Devices.Sensors;
using NSubstitute;
using Traxxer2.Core.Abstractions;
using Traxxer2.Core.Tests.Fakes;
using Traxxer2.Core.Tests.TestData;
using Traxxer2.Core.Tracking;
using Traxxer2.Core.Tracking.Filters;

namespace Traxxer2.Core.Tests.Tracking;

[TestClass]
public class TrackingServiceTests
{
    readonly FakeTimeProvider _time = new(new DateTimeOffset(2025, 1, 15, 8, 30, 0, TimeSpan.Zero));
    readonly FakeLocationService _location = new();
    readonly IScreenWakeService _screenWake = Substitute.For<IScreenWakeService>();
    readonly IBackgroundTrackingService _background = Substitute.For<IBackgroundTrackingService>();
    readonly TrackingOptions _options = new() { StopMinDuration = TimeSpan.FromSeconds(60) };
    readonly TrackingService _service;

    readonly List<string> _log = [];
    readonly List<Location> _positions = [];
    readonly List<WalkSummary> _finishedWalks = [];
    readonly List<WalkSummary> _autoStoppedWalks = [];
    readonly List<GeolocationError> _failures = [];
    int _trackUpdates;

    public TrackingServiceTests()
    {
        var pipeline = new LocationFilterPipeline([new AccuracyFilter(_options), new MinMovementFilter(_options)]);
        _service = new TrackingService(_location, _screenWake, _background, pipeline, _options, _time);

        _service.StateChanged += (_, _) => _log.Add($"State:{_service.State}");
        _service.StartLocationConfirmed += (_, _) => _log.Add("StartLocationConfirmed");
        _service.TrackUpdated += (_, _) =>
        {
            _trackUpdates++;
            _log.Add("TrackUpdated");
        };
        _service.PositionUpdated += (_, location) => _positions.Add(location);
        _service.WalkFinished += (_, summary) =>
        {
            _finishedWalks.Add(summary);
            _log.Add("WalkFinished");
        };
        _service.AutoStopped += (_, summary) =>
        {
            _autoStoppedWalks.Add(summary);
            _log.Add("AutoStopped");
        };
        _service.ListeningFailed += (_, error) => _failures.Add(error);
    }

    static Location AccurateFix(double? accuracy = 5) => LocationBuilder.At(accuracy: accuracy);

    Location FreshFix(double? accuracy = 5, TimeSpan? age = null) =>
        LocationBuilder.At(accuracy: accuracy, timestamp: _time.GetUtcNow() - (age ?? TimeSpan.Zero));

    Task<T> AdvanceUntilCompleteAsync<T>(Task<T> task) =>
        _time.AdvanceUntilCompleteAsync(task, TimeSpan.FromSeconds(1));

    async Task<Location> StartTrackingAsync(Location? startFix = null)
    {
        var fix = startFix ?? AccurateFix();
        var startTask = _service.StartAsync();
        _location.RaiseLocation(fix);

        var result = await startTask;

        Assert.AreEqual(StartResult.Started, result);
        return fix;
    }

    async Task<Location> ResumeTrackingAsync(WalkSummary walk, Location? resumeFix = null)
    {
        var fix = resumeFix ?? AccurateFix();
        var resumeTask = _service.ResumeAsync(walk);
        _location.RaiseLocation(fix);

        var result = await resumeTask;

        Assert.AreEqual(StartResult.Started, result);
        return fix;
    }

    // ---------------------------------------------------------------- StartAsync: success

    [TestMethod]
    public async Task StartAsync_AccurateFirstFix_StartsTracking()
    {
        var fix = await StartTrackingAsync();

        Assert.AreEqual(TrackingState.Tracking, _service.State);
        Assert.IsTrue(_service.Session.IsActive);
        Assert.HasCount(1, _service.Session.Points);
        Assert.AreSame(fix, _service.Session.Points[0]);
        Assert.IsTrue(_location.IsListening);
        Assert.AreEqual(_options.ListeningInterval, _location.RequestedListeningInterval);
        Assert.IsTrue(_screenWake.KeepScreenOn);
    }

    [TestMethod]
    public async Task StartAsync_Success_RaisesEventsInOrder()
    {
        await StartTrackingAsync();

        CollectionAssert.AreEqual(
            new[] { "State:Locating", "StartLocationConfirmed", "TrackUpdated", "State:Tracking" },
            _log);
    }

    [TestMethod]
    public async Task StartAsync_Success_RaisesStartLocationConfirmedWithTheFix()
    {
        Location? confirmed = null;
        _service.StartLocationConfirmed += (_, location) => confirmed = location;

        var fix = await StartTrackingAsync();

        Assert.AreSame(fix, confirmed);
    }

    [TestMethod]
    public async Task StartAsync_FixWithoutAccuracy_IsAccepted()
    {
        await StartTrackingAsync(AccurateFix(accuracy: null));

        Assert.AreEqual(TrackingState.Tracking, _service.State);
    }

    [TestMethod]
    public async Task StartAsync_StartsListeningImmediatelyWithoutPollingGetLocation()
    {
        await StartTrackingAsync();

        Assert.IsEmpty(_location.RequestedTimeouts);
        Assert.AreEqual(1, _location.StartListeningCalls);
        Assert.AreEqual(_options.ListeningInterval, _location.RequestedListeningInterval);
    }

    [TestMethod]
    public async Task StartAsync_SynchronousFixDuringStartListening_ConfirmsImmediately()
    {
        var fix = AccurateFix();
        _location.OnListeningStarted = () => _location.RaiseLocation(fix);

        var result = await _service.StartAsync();

        Assert.AreEqual(StartResult.Started, result);
        Assert.AreSame(fix, _service.Session.Points[0]);
    }

    [TestMethod]
    public async Task StartAsync_AfterPreviousWalk_StartsFreshSession()
    {
        var start = await StartTrackingAsync();
        _location.RaiseLocation(start.MetersNorthOf(50, accuracy: 5));
        _service.Stop();
        var previousSession = _service.Session;

        await StartTrackingAsync();

        Assert.AreNotSame(previousSession, _service.Session);
        Assert.AreEqual(0, _service.Session.TotalMeters);
        Assert.HasCount(1, _service.Session.Points);
    }

    [TestMethod]
    public async Task StartAsync_AfterPreviousWalk_ReplacesTheSessionBeforeLocatingIsAnnounced()
    {
        var start = await StartTrackingAsync();
        _location.RaiseLocation(start.MetersNorthOf(50, accuracy: 5));
        _time.Advance(TimeSpan.FromMinutes(1));
        _service.Stop();
        var previousSession = _service.Session;
        Assert.IsGreaterThan(0, previousSession.TotalMeters);
        Assert.IsGreaterThan(TimeSpan.Zero, previousSession.Elapsed);

        // The session goes on to become the new walk's, so what it shows is read at the moment Locating is announced.
        TrackingSession? sessionWhileLocating = null;
        var metersWhileLocating = -1.0;
        var elapsedWhileLocating = TimeSpan.MaxValue;
        var pointsWhileLocating = -1;
        _service.StateChanged += (_, _) =>
        {
            if (_service.State != TrackingState.Locating)
                return;

            sessionWhileLocating = _service.Session;
            metersWhileLocating = sessionWhileLocating.TotalMeters;
            elapsedWhileLocating = sessionWhileLocating.Elapsed;
            pointsWhileLocating = sessionWhileLocating.Points.Count;
        };

        await StartTrackingAsync();

        Assert.IsNotNull(sessionWhileLocating);
        Assert.AreNotSame(previousSession, sessionWhileLocating);
        Assert.AreEqual(0, metersWhileLocating);
        Assert.AreEqual(TimeSpan.Zero, elapsedWhileLocating);
        Assert.AreEqual(0, pointsWhileLocating);
    }

    [TestMethod]
    public async Task StartAsync_AfterPreviousWalk_LocationNotConfirmed_LeavesAnEmptySession()
    {
        var start = await StartTrackingAsync();
        _location.RaiseLocation(start.MetersNorthOf(50, accuracy: 5));
        _service.Stop();
        var previousSession = _service.Session;
        _location.DefaultLocation = null;

        var result = await AdvanceUntilCompleteAsync(_service.StartAsync());

        Assert.AreEqual(StartResult.LocationNotConfirmed, result);
        Assert.AreNotSame(previousSession, _service.Session);
        Assert.AreEqual(0, _service.Session.TotalMeters);
        Assert.IsEmpty(_service.Session.Points);
    }

    // ---------------------------------------------------------------- StartAsync: confirming the start fix

    [TestMethod]
    public async Task StartAsync_InaccurateFixThenAccurateFix_IgnoresInaccurateAndConfirmsWithoutRestartingListening()
    {
        var poor = AccurateFix(accuracy: 80);
        var good = AccurateFix(accuracy: 10);

        var startTask = _service.StartAsync();
        _location.RaiseLocation(poor);

        Assert.IsFalse(startTask.IsCompleted);
        Assert.AreEqual(TrackingState.Locating, _service.State);

        _location.RaiseLocation(good);
        var result = await startTask;

        Assert.AreEqual(StartResult.Started, result);
        Assert.AreSame(good, _service.Session.Points[0]);
        Assert.AreEqual(1, _location.StartListeningCalls);
    }

    [TestMethod]
    public async Task StartAsync_NoFixWithinTimeout_ReturnsLocationNotConfirmed()
    {
        var result = await AdvanceUntilCompleteAsync(_service.StartAsync());

        Assert.AreEqual(StartResult.LocationNotConfirmed, result);
        AssertReturnedToIdle();
        CollectionAssert.AreEqual(new[] { "State:Locating", "State:Idle" }, _log);
        Assert.AreEqual(1, _location.StartListeningCalls);
        Assert.AreEqual(1, _location.StopListeningCalls);
    }

    [TestMethod]
    public async Task StartAsync_OnlyInaccurateFixes_ReturnsLocationNotConfirmed()
    {
        var startTask = _service.StartAsync();
        _location.RaiseLocation(AccurateFix(accuracy: _options.MaxAccuracyMeters + 1));
        _time.Advance(_options.ConfirmedLocationTimeout / 2);
        _location.RaiseLocation(AccurateFix(accuracy: _options.MaxAccuracyMeters + 10));

        var result = await AdvanceUntilCompleteAsync(startTask);

        Assert.AreEqual(StartResult.LocationNotConfirmed, result);
        AssertReturnedToIdle();
        Assert.AreEqual(1, _location.StartListeningCalls);
        Assert.AreEqual(1, _location.StopListeningCalls);
    }

    [TestMethod]
    public async Task StartAsync_AccuracyExactlyAtLimit_IsAccepted()
    {
        await StartTrackingAsync(AccurateFix(accuracy: _options.MaxAccuracyMeters));

        Assert.AreEqual(TrackingState.Tracking, _service.State);
    }

    [TestMethod]
    public async Task StartAsync_RecentAccurateLastKnownLocation_StartsImmediatelyWithoutWaitingForStream()
    {
        var cached = FreshFix(accuracy: 10, age: TimeSpan.FromSeconds(3));
        _location.LastKnownLocation = cached;

        var result = await _service.StartAsync();

        Assert.AreEqual(StartResult.Started, result);
        Assert.AreSame(cached, _service.Session.Points[0]);
        Assert.AreEqual(1, _location.StartListeningCalls);
        Assert.IsTrue(_location.IsListening);
    }

    [TestMethod]
    public async Task StartAsync_StaleLastKnownLocation_IgnoresCacheAndWaitsForLiveFix()
    {
        var stale = FreshFix(accuracy: 5, age: _options.StartFixMaxAge + TimeSpan.FromSeconds(1));
        var live = AccurateFix(accuracy: 12);
        _location.LastKnownLocation = stale;

        var startTask = _service.StartAsync();

        Assert.IsFalse(startTask.IsCompleted);
        Assert.AreEqual(TrackingState.Locating, _service.State);

        _location.RaiseLocation(live);
        var result = await startTask;

        Assert.AreEqual(StartResult.Started, result);
        Assert.AreSame(live, _service.Session.Points[0]);
    }

    [TestMethod]
    public async Task StartAsync_RecentInaccurateLastKnownLocation_IgnoresCacheAndWaitsForLiveFix()
    {
        _location.LastKnownLocation = FreshFix(accuracy: _options.MaxAccuracyMeters + 1, age: TimeSpan.FromSeconds(1));
        var live = AccurateFix(accuracy: 10);

        var startTask = _service.StartAsync();

        Assert.IsFalse(startTask.IsCompleted);

        _location.RaiseLocation(live);
        var result = await startTask;

        Assert.AreEqual(StartResult.Started, result);
        Assert.AreSame(live, _service.Session.Points[0]);
    }

    [TestMethod]
    public async Task StartAsync_LastKnownLocationWithSmallFutureClockSkew_IsAccepted()
    {
        var slightlyAhead = LocationBuilder.At(accuracy: 10, timestamp: _time.GetUtcNow().AddSeconds(2));
        _location.LastKnownLocation = slightlyAhead;

        var result = await _service.StartAsync();

        Assert.AreEqual(StartResult.Started, result);
        Assert.AreSame(slightlyAhead, _service.Session.Points[0]);
    }

    [TestMethod]
    public async Task StartAsync_LastKnownLocationFarInTheFuture_IsRejected()
    {
        _location.LastKnownLocation = LocationBuilder.At(accuracy: 10, timestamp: _time.GetUtcNow().AddMinutes(5));
        var live = AccurateFix(accuracy: 10);

        var startTask = _service.StartAsync();

        Assert.IsFalse(startTask.IsCompleted);

        _location.RaiseLocation(live);
        var result = await startTask;

        Assert.AreEqual(StartResult.Started, result);
        Assert.AreSame(live, _service.Session.Points[0]);
    }

    [TestMethod]
    public async Task StartAsync_StartFixMaxAgeZero_DisablesCachedFixAcceptance()
    {
        var options = _options with { StartFixMaxAge = TimeSpan.Zero };
        var pipeline = new LocationFilterPipeline([new AccuracyFilter(options), new MinMovementFilter(options)]);
        var service = new TrackingService(_location, _screenWake, _background, pipeline, options, _time);
        _location.LastKnownLocation = FreshFix(accuracy: 5, age: TimeSpan.Zero);
        var live = AccurateFix(accuracy: 10);

        var startTask = service.StartAsync();

        Assert.IsFalse(startTask.IsCompleted);
        Assert.AreEqual(0, _location.GetLastKnownLocationCalls);

        _location.RaiseLocation(live);
        var result = await startTask;

        Assert.AreEqual(StartResult.Started, result);
        Assert.AreSame(live, service.Session.Points[0]);
    }

    // ---------------------------------------------------------------- StartAsync: failures

    [TestMethod]
    public async Task StartAsync_ListeningCannotStart_ReturnsListeningFailedToStartAndCleansUp()
    {
        _location.StartListeningResult = false;

        var result = await _service.StartAsync();

        Assert.AreEqual(StartResult.ListeningFailedToStart, result);
        AssertReturnedToIdle();
        Assert.IsFalse(_service.Session.IsActive);
        Assert.IsEmpty(_finishedWalks);
    }

    [TestMethod]
    public async Task StartAsync_ListeningFailsWhileLocating_ReturnsListeningFailedToStartWithoutRaisingListeningFailed()
    {
        var startTask = _service.StartAsync();

        _location.RaiseListeningFailed(GeolocationError.PositionUnavailable);
        var result = await startTask;

        Assert.AreEqual(StartResult.ListeningFailedToStart, result);
        AssertReturnedToIdle();
        Assert.IsEmpty(_failures);
    }

    [TestMethod]
    public async Task StartAsync_LastKnownLocationThrows_PropagatesAndReturnsToIdle()
    {
        _location.GetLastKnownLocationException = new FeatureNotEnabledException("off");

        await Assert.ThrowsAsync<FeatureNotEnabledException>(() => _service.StartAsync());

        AssertReturnedToIdle();
    }

    [TestMethod]
    public async Task StartAsync_StartListeningThrows_PropagatesUnsubscribesAndReturnsToIdle()
    {
        _location.StartListeningException = new PermissionException("denied");

        await Assert.ThrowsAsync<PermissionException>(() => _service.StartAsync());

        AssertReturnedToIdle();
    }

    [TestMethod]
    public async Task StartAsync_Cancelled_ThrowsAndReturnsToIdle()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() => _service.StartAsync(cts.Token));

        AssertReturnedToIdle();
    }

    [TestMethod]
    public async Task StartAsync_CancelledWhileWaitingForFix_ThrowsAndReturnsToIdle()
    {
        using var cts = new CancellationTokenSource();
        var startTask = _service.StartAsync(cts.Token);

        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() => startTask);

        AssertReturnedToIdle();
    }

    [TestMethod]
    public async Task StartAsync_WhenAlreadyTracking_Throws()
    {
        await StartTrackingAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.StartAsync());

        Assert.AreEqual(TrackingState.Tracking, _service.State);
    }

    // ---------------------------------------------------------------- ResumeAsync

    [TestMethod]
    public async Task ResumeAsync_AccurateFix_ContinuesTheEarlierWalkFromTheFix()
    {
        var earlier = WalkBuilder.Create(distanceMeters: 500);
        var fix = await ResumeTrackingAsync(earlier);

        Assert.AreEqual(TrackingState.Tracking, _service.State);
        Assert.IsTrue(_service.Session.IsActive);
        Assert.AreEqual(earlier.Id, _service.Session.Id);
        Assert.AreEqual(500, _service.Session.TotalMeters);
        Assert.HasCount(earlier.Points.Count + 1, _service.Session.Points);
        Assert.AreSame(fix, _service.Session.Points[^1]);
        Assert.IsTrue(_location.IsListening);
        Assert.IsTrue(_screenWake.KeepScreenOn);
    }

    [TestMethod]
    public async Task ResumeAsync_Success_RaisesEventsInOrderWithTheTrackAnnouncedOnce()
    {
        await ResumeTrackingAsync(WalkBuilder.Create());

        CollectionAssert.AreEqual(
            new[] { "State:Locating", "StartLocationConfirmed", "TrackUpdated", "State:Tracking" },
            _log);
    }

    [TestMethod]
    public async Task ResumeAsync_Success_AnnouncesTheTrackOnlyOnceItHoldsTheEarlierWalk()
    {
        var earlier = WalkBuilder.Create();
        var pointCounts = new List<int>();
        _service.TrackUpdated += (_, _) => pointCounts.Add(_service.Session.Points.Count);

        await ResumeTrackingAsync(earlier);

        CollectionAssert.AreEqual(new[] { earlier.Points.Count + 1 }, pointCounts);
    }

    [TestMethod]
    public async Task ResumeAsync_ThenMoving_ExtendsTheEarlierWalk()
    {
        var earlier = WalkBuilder.Create(distanceMeters: 500);
        var fix = await ResumeTrackingAsync(earlier);

        _location.RaiseLocation(fix.MetersNorthOf(20, accuracy: 5));

        Assert.AreEqual(520, _service.Session.TotalMeters, 0.1);
        Assert.HasCount(earlier.Points.Count + 2, _service.Session.Points);
    }

    [TestMethod]
    public async Task ResumeAsync_ThenStop_ReportsTheWholeWalkUnderTheSameId()
    {
        var earlier = WalkBuilder.Create(distanceMeters: 500) with { Name = "Lakeside loop", NameIsAutomatic = false };
        var fix = await ResumeTrackingAsync(earlier);
        _location.RaiseLocation(fix.MetersNorthOf(20, accuracy: 5));
        _time.Advance(TimeSpan.FromMinutes(2));

        _service.Stop();

        Assert.HasCount(1, _finishedWalks);
        var summary = _finishedWalks[0];
        Assert.AreEqual(earlier.Id, summary.Id);
        Assert.AreEqual("Lakeside loop", summary.Name);
        Assert.AreEqual(520, summary.DistanceMeters, 0.1);
        Assert.AreEqual(earlier.Duration + TimeSpan.FromMinutes(2), summary.Duration);
        Assert.HasCount(earlier.Points.Count + 2, summary.Points);
    }

    [TestMethod]
    public async Task ResumeAsync_ThenStop_ReportsTheGapBetweenTheEarlierWalkAndTheResumeFix()
    {
        var earlier = WalkBuilder.Create(distanceMeters: 500);
        await ResumeTrackingAsync(earlier);

        _service.Stop();

        CollectionAssert.AreEqual(new[] { earlier.Points.Count }, _finishedWalks[0].ResumeIndexes.ToArray());
    }

    [TestMethod]
    public async Task ResumeAsync_ResumingAWalkThatWasResumedBefore_ReportsEveryGap()
    {
        var earlier = WalkBuilder.Create(distanceMeters: 500);
        var firstFix = await ResumeTrackingAsync(earlier);
        _location.RaiseLocation(firstFix.MetersNorthOf(20, accuracy: 5));
        _service.Stop();

        await ResumeTrackingAsync(_finishedWalks[0]);
        _service.Stop();

        var summary = _finishedWalks[1];
        Assert.AreEqual(earlier.Id, summary.Id);
        Assert.HasCount(earlier.Points.Count + 3, summary.Points);
        CollectionAssert.AreEqual(
            new[] { earlier.Points.Count, earlier.Points.Count + 2 },
            summary.ResumeIndexes.ToArray());
    }

    [TestMethod]
    public async Task ResumeAsync_ThenStop_QueuesAnAutomaticNameToBeChosenAgain()
    {
        var earlier = WalkBuilder.Create() with { Name = "Elm Street", NameIsAutomatic = true, NamePending = false };
        await ResumeTrackingAsync(earlier);

        _service.Stop();

        Assert.AreEqual("Elm Street", _finishedWalks[0].Name);
        Assert.IsTrue(_finishedWalks[0].NamePending);
    }

    [TestMethod]
    public async Task ResumeAsync_NoFixWithinTimeout_ReturnsLocationNotConfirmedAndLeavesNothingRunning()
    {
        var result = await AdvanceUntilCompleteAsync(_service.ResumeAsync(WalkBuilder.Create()));

        Assert.AreEqual(StartResult.LocationNotConfirmed, result);
        AssertReturnedToIdle();
        Assert.IsFalse(_service.Session.IsActive);
        Assert.IsEmpty(_finishedWalks);
        CollectionAssert.AreEqual(new[] { "State:Locating", "State:Idle" }, _log);
    }

    [TestMethod]
    public async Task ResumeAsync_ListeningCannotStart_ReturnsListeningFailedToStartAndCleansUp()
    {
        _location.StartListeningResult = false;

        var result = await _service.ResumeAsync(WalkBuilder.Create());

        Assert.AreEqual(StartResult.ListeningFailedToStart, result);
        AssertReturnedToIdle();
        Assert.IsFalse(_service.Session.IsActive);
        Assert.IsEmpty(_finishedWalks);
    }

    [TestMethod]
    public async Task ResumeAsync_WhenAlreadyTracking_Throws()
    {
        await StartTrackingAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.ResumeAsync(WalkBuilder.Create()));

        Assert.AreEqual(TrackingState.Tracking, _service.State);
    }

    [TestMethod]
    public void ResumeAsync_NullWalk_Throws() =>
        Assert.Throws<ArgumentNullException>(() => _ = _service.ResumeAsync(null!));

    // ---------------------------------------------------------------- Location updates while tracking

    [TestMethod]
    public async Task LocationChanged_FixBeyondMinMovement_UpdatesPositionAndTrack()
    {
        var start = await StartTrackingAsync();
        _positions.Clear();
        _trackUpdates = 0;
        var next = start.MetersNorthOf(20, accuracy: 5);

        _location.RaiseLocation(next);

        CollectionAssert.AreEqual(new[] { next }, _positions);
        Assert.AreEqual(1, _trackUpdates);
        Assert.HasCount(2, _service.Session.Points);
        Assert.AreEqual(20, _service.Session.TotalMeters, 0.1);
    }

    [TestMethod]
    public async Task LocationChanged_FixBelowMinMovement_UpdatesPositionButNotTrack()
    {
        var start = await StartTrackingAsync();
        _positions.Clear();
        _trackUpdates = 0;
        var next = start.MetersNorthOf(1, accuracy: 5);

        _location.RaiseLocation(next);

        CollectionAssert.AreEqual(new[] { next }, _positions);
        Assert.AreEqual(0, _trackUpdates);
        Assert.HasCount(1, _service.Session.Points);
    }

    [TestMethod]
    public async Task LocationChanged_FixRevealingAGpsSpike_RemovesItAndRaisesTrackUpdated()
    {
        var start = await StartTrackingAsync();
        _location.RaiseLocation(start.MetersNorthOf(4, accuracy: 5, secondsLater: 3));
        var glitch = start.MetersNorthOf(60, accuracy: 5, secondsLater: 4);
        _location.RaiseLocation(glitch);
        _trackUpdates = 0;
        var next = start.MetersNorthOf(8, accuracy: 5, secondsLater: 6);

        _location.RaiseLocation(next);

        Assert.AreEqual(1, _trackUpdates);
        Assert.HasCount(3, _service.Session.Points);
        Assert.DoesNotContain(glitch, _service.Session.Points);
        Assert.AreEqual(8, _service.Session.TotalMeters, 0.1);
    }

    [TestMethod]
    public async Task LocationChanged_FixConfirmingAStop_RaisesTrackUpdatedOnceAndThenNoMore()
    {
        var start = await StartTrackingAsync();
        for (var second = 1; second <= 59; second++)
            _location.RaiseLocation(start.MetersNorthOf(StillWobble(second), accuracy: 5, secondsLater: second));
        _trackUpdates = 0;

        _location.RaiseLocation(start.MetersNorthOf(StillWobble(60), accuracy: 5, secondsLater: 60));

        Assert.AreEqual(1, _trackUpdates);
        Assert.HasCount(1, _service.Session.Stops);
        Assert.HasCount(1, _service.Session.Points);

        _location.RaiseLocation(start.MetersNorthOf(StillWobble(61), accuracy: 5, secondsLater: 61));
        _location.RaiseLocation(start.MetersNorthOf(StillWobble(62), accuracy: 5, secondsLater: 62));

        Assert.AreEqual(1, _trackUpdates);
    }

    [TestMethod]
    public async Task LocationChanged_FixClosingAKnot_RaisesTrackUpdatedOnceAndThenNoMore()
    {
        // Each jitter fix adds 4 m to the track, until there is enough of it to be a knot.
        var knotSecond = (int)Math.Ceiling(_options.KnotMinPathMeters / 4);
        var start = await StartTrackingAsync();
        for (var second = 1; second < knotSecond; second++)
            _location.RaiseLocation(start.MetersNorthOf(StillWobble(second), accuracy: 5, secondsLater: second));
        Assert.HasCount(knotSecond, _service.Session.Points);
        _trackUpdates = 0;

        _location.RaiseLocation(start.MetersNorthOf(StillWobble(knotSecond), accuracy: 5, secondsLater: knotSecond));

        Assert.AreEqual(1, _trackUpdates);
        Assert.HasCount(1, _service.Session.Points);
        Assert.IsEmpty(_service.Session.Stops);

        _location.RaiseLocation(start.MetersNorthOf(StillWobble(knotSecond + 1), accuracy: 5, secondsLater: knotSecond + 1));
        _location.RaiseLocation(start.MetersNorthOf(StillWobble(knotSecond + 2), accuracy: 5, secondsLater: knotSecond + 2));

        Assert.AreEqual(1, _trackUpdates);
    }

    // A person standing still: GPS jitter of up to 4 m either side of where they are.
    static double StillWobble(int second) => (second % 4) switch { 1 => 4, 3 => -4, _ => 0 };

    [TestMethod]
    public async Task LocationChanged_PoorAccuracy_IsIgnored()
    {
        var start = await StartTrackingAsync();
        _positions.Clear();
        _trackUpdates = 0;

        _location.RaiseLocation(start.MetersNorthOf(50, accuracy: 100));

        Assert.IsEmpty(_positions);
        Assert.AreEqual(0, _trackUpdates);
        Assert.HasCount(1, _service.Session.Points);
    }

    [TestMethod]
    public async Task Session_Elapsed_FollowsTimeWhileTracking()
    {
        await StartTrackingAsync();

        _time.Advance(TimeSpan.FromMinutes(2));

        Assert.AreEqual(TimeSpan.FromMinutes(2), _service.Session.Elapsed);
    }

    // ---------------------------------------------------------------- Stop

    [TestMethod]
    public async Task Stop_WhileTracking_ReleasesEverythingAndRaisesWalkFinished()
    {
        var start = await StartTrackingAsync();
        _location.RaiseLocation(start.MetersNorthOf(30, accuracy: 5));
        _time.Advance(TimeSpan.FromMinutes(3));

        _service.Stop();

        AssertReturnedToIdle();
        Assert.IsFalse(_service.Session.IsActive);
        Assert.HasCount(1, _finishedWalks);
        var summary = _finishedWalks[0];
        Assert.AreEqual(TimeSpan.FromMinutes(3), summary.Duration);
        Assert.AreEqual(30, summary.DistanceMeters, 0.1);
        Assert.HasCount(2, summary.Points);
    }

    [TestMethod]
    public async Task Stop_FreezesElapsedTime()
    {
        await StartTrackingAsync();
        _time.Advance(TimeSpan.FromMinutes(1));
        _service.Stop();

        _time.Advance(TimeSpan.FromMinutes(10));

        Assert.AreEqual(TimeSpan.FromMinutes(1), _service.Session.Elapsed);
    }

    [TestMethod]
    public async Task Stop_ThenLocationRaised_IsIgnored()
    {
        var start = await StartTrackingAsync();
        _service.Stop();
        _positions.Clear();

        _location.RaiseLocation(start.MetersNorthOf(50, accuracy: 5));

        Assert.IsEmpty(_positions);
        Assert.HasCount(1, _service.Session.Points);
    }

    [TestMethod]
    public void Stop_WhenIdle_DoesNothing()
    {
        _service.Stop();

        Assert.AreEqual(TrackingState.Idle, _service.State);
        Assert.IsEmpty(_log);
        Assert.IsEmpty(_finishedWalks);
        Assert.AreEqual(0, _location.StopListeningCalls);
    }

    [TestMethod]
    public async Task Stop_CalledTwice_RaisesWalkFinishedOnce()
    {
        await StartTrackingAsync();

        _service.Stop();
        _service.Stop();

        Assert.HasCount(1, _finishedWalks);
    }

    // ---------------------------------------------------------------- Listening failures

    [TestMethod]
    public async Task ListeningFailed_WhileTracking_StopsTrackingAndRaisesEvent()
    {
        await StartTrackingAsync();

        _location.RaiseListeningFailed(GeolocationError.PositionUnavailable);

        AssertReturnedToIdle();
        CollectionAssert.AreEqual(new[] { GeolocationError.PositionUnavailable }, _failures);
        Assert.HasCount(1, _finishedWalks);
    }

    // ---------------------------------------------------------------- GetCurrentLocationAsync

    [TestMethod]
    public async Task GetCurrentLocationAsync_FreshFix_ReturnsItWithoutFallback()
    {
        var fix = AccurateFix();
        _location.EnqueueLocations(fix);
        _location.LastKnownLocation = LocationBuilder.At(1, 1);

        var result = await _service.GetCurrentLocationAsync();

        Assert.AreSame(fix, result);
        Assert.AreEqual(_options.CurrentLocationTimeout, _location.RequestedTimeouts.Single());
        Assert.AreEqual(0, _location.GetLastKnownLocationCalls);
    }

    [TestMethod]
    public async Task GetCurrentLocationAsync_NoFreshFix_FallsBackToLastKnown()
    {
        var lastKnown = LocationBuilder.At(1, 1);
        _location.DefaultLocation = null;
        _location.LastKnownLocation = lastKnown;

        var result = await _service.GetCurrentLocationAsync();

        Assert.AreSame(lastKnown, result);
    }

    [TestMethod]
    public async Task GetCurrentLocationAsync_NothingAvailable_ReturnsNull()
    {
        var result = await _service.GetCurrentLocationAsync();

        Assert.IsNull(result);
    }

    [TestMethod]
    public async Task GetCurrentLocationAsync_PlatformThrows_Propagates()
    {
        _location.GetLocationException = new FeatureNotSupportedException("nope");

        await Assert.ThrowsAsync<FeatureNotSupportedException>(() => _service.GetCurrentLocationAsync());
    }

    // ---------------------------------------------------------------- Background tracking

    [TestMethod]
    public async Task StartAsync_Success_StartsBackgroundTrackingOnce()
    {
        await StartTrackingAsync();

        _background.Received(1).Start();
        _background.DidNotReceive().Stop();
    }

    [TestMethod]
    public async Task StartAsync_Success_StartsBackgroundTrackingOnlyOnceSessionIsActive()
    {
        var sessionWasActive = false;
        _background.When(b => b.Start()).Do(_ => sessionWasActive = _service.Session.IsActive);

        await StartTrackingAsync();

        Assert.IsTrue(sessionWasActive);
    }

    [TestMethod]
    public async Task StartAsync_LocationNotConfirmed_NeverStartsBackgroundTracking()
    {
        _location.DefaultLocation = null;

        await AdvanceUntilCompleteAsync(_service.StartAsync());

        _background.DidNotReceive().Start();
        _background.Received().Stop();
    }

    [TestMethod]
    public async Task StartAsync_ListeningCannotStart_NeverStartsBackgroundTracking()
    {
        _location.StartListeningResult = false;

        await _service.StartAsync();

        _background.DidNotReceive().Start();
        _background.Received().Stop();
    }

    [TestMethod]
    public async Task Stop_WhileTracking_StopsBackgroundTracking()
    {
        await StartTrackingAsync();
        _background.ClearReceivedCalls();

        _service.Stop();

        _background.Received(1).Stop();
        _background.DidNotReceive().StopAfter(Arg.Any<TimeSpan>());
    }

    [TestMethod]
    public async Task ListeningFailed_WhileTracking_StopsBackgroundTracking()
    {
        await StartTrackingAsync();
        _background.ClearReceivedCalls();

        _location.RaiseListeningFailed(GeolocationError.PositionUnavailable);

        _background.Received(1).Stop();
        _background.DidNotReceive().StopAfter(Arg.Any<TimeSpan>());
    }

    // ---------------------------------------------------------------- Auto-stop on return to start

    [TestMethod]
    public async Task LocationChanged_ReturningToStart_AutoStopsAndDelaysBackgroundStopUntilAfterAutoStopped()
    {
        var start = await StartTrackingAsync();
        _location.RaiseLocation(start.MetersNorthOf(60, accuracy: 5, secondsLater: 30));
        _location.RaiseLocation(start.MetersNorthOf(70, accuracy: 5, secondsLater: 40));
        _location.RaiseLocation(start.MetersNorthOf(10, accuracy: 5, secondsLater: 80));
        Assert.AreEqual(TrackingState.Tracking, _service.State);

        _log.Clear();
        _background.ClearReceivedCalls();
        _background.When(b => b.StopAfter(Arg.Any<TimeSpan>())).Do(_ => _log.Add("BackgroundStopAfter"));
        var finalFix = start.MetersNorthOf(5, accuracy: 5, secondsLater: 81);
        _location.RaiseLocation(finalFix);

        AssertReturnedToIdle();
        Assert.IsFalse(_service.Session.IsActive);
        _background.DidNotReceive().Stop();
        _background.Received(1).StopAfter(_options.AutoStopBackgroundStopDelay);
        Assert.IsGreaterThan(VibrationPattern.WalkAutoStopped.TotalDuration, _options.AutoStopBackgroundStopDelay);
        Assert.HasCount(1, _finishedWalks);
        Assert.HasCount(1, _autoStoppedWalks);
        Assert.AreSame(_finishedWalks[0], _autoStoppedWalks[0]);
        Assert.AreSame(finalFix, _finishedWalks[0].Points[^1]);
        CollectionAssert.AreEqual(
            new[] { "TrackUpdated", "State:Idle", "WalkFinished", "AutoStopped", "BackgroundStopAfter" },
            _log);
    }

    [TestMethod]
    public async Task LocationChanged_ReturningToStart_WithZeroBackgroundStopDelay_StopsBackgroundAfterAutoStopped()
    {
        var options = new TrackingOptions
        {
            StopMinDuration = TimeSpan.FromSeconds(60),
            AutoStopBackgroundStopDelay = TimeSpan.Zero,
        };
        var background = Substitute.For<IBackgroundTrackingService>();
        var location = new FakeLocationService();
        var pipeline = new LocationFilterPipeline([new AccuracyFilter(options), new MinMovementFilter(options)]);
        var service = new TrackingService(location, _screenWake, background, pipeline, options, _time);

        var order = new List<string>();
        service.AutoStopped += (_, _) => order.Add("AutoStopped");
        background.When(b => b.Stop()).Do(_ => order.Add("BackgroundStop"));

        var start = AccurateFix();
        var startTask = service.StartAsync();
        location.RaiseLocation(start);
        Assert.AreEqual(StartResult.Started, await startTask);
        background.ClearReceivedCalls();
        order.Clear();

        location.RaiseLocation(start.MetersNorthOf(60, accuracy: 5, secondsLater: 30));
        location.RaiseLocation(start.MetersNorthOf(70, accuracy: 5, secondsLater: 40));
        location.RaiseLocation(start.MetersNorthOf(10, accuracy: 5, secondsLater: 80));
        location.RaiseLocation(start.MetersNorthOf(5, accuracy: 5, secondsLater: 81));

        background.Received(1).Stop();
        background.DidNotReceive().StopAfter(Arg.Any<TimeSpan>());
        CollectionAssert.AreEqual(new[] { "AutoStopped", "BackgroundStop" }, order);
    }

    [TestMethod]
    public async Task LocationChanged_ReturningToStart_AutoStoppedSubscriberThrows_StillSchedulesBackgroundStop()
    {
        var start = await StartTrackingAsync();
        _location.RaiseLocation(start.MetersNorthOf(60, accuracy: 5, secondsLater: 30));
        _location.RaiseLocation(start.MetersNorthOf(70, accuracy: 5, secondsLater: 40));
        _location.RaiseLocation(start.MetersNorthOf(10, accuracy: 5, secondsLater: 80));

        _background.ClearReceivedCalls();
        _service.AutoStopped += (_, _) => throw new InvalidOperationException("boom");

        Assert.ThrowsExactly<InvalidOperationException>(() =>
            _location.RaiseLocation(start.MetersNorthOf(5, accuracy: 5, secondsLater: 81)));

        _background.Received(1).StopAfter(_options.AutoStopBackgroundStopDelay);
    }

    [TestMethod]
    public void VibrationPattern_WalkAutoStopped_HasMultiplePositivePulsesAndAccurateTotalDuration()
    {
        var pattern = VibrationPattern.WalkAutoStopped;

        Assert.IsGreaterThanOrEqualTo(5, pattern.Pulses.Count);
        var onPulses = pattern.Pulses.Where((_, index) => index % 2 == 0).ToList();
        Assert.IsGreaterThanOrEqualTo(3, onPulses.Count);
        Assert.IsTrue(pattern.Pulses.All(p => p > TimeSpan.Zero));
        Assert.AreEqual(TimeSpan.FromMilliseconds(1700), pattern.TotalDuration);
    }

    [TestMethod]
    public async Task LocationChanged_ReturningToStartWithAutoStopDisabled_KeepsTracking()
    {
        var start = await StartTrackingAsync();
        _service.AutoStopOnReturn = false;

        _location.RaiseLocation(start.MetersNorthOf(60, accuracy: 5, secondsLater: 30));
        _location.RaiseLocation(start.MetersNorthOf(70, accuracy: 5, secondsLater: 40));
        _location.RaiseLocation(start.MetersNorthOf(10, accuracy: 5, secondsLater: 80));
        _location.RaiseLocation(start.MetersNorthOf(5, accuracy: 5, secondsLater: 81));

        Assert.AreEqual(TrackingState.Tracking, _service.State);
        Assert.IsEmpty(_finishedWalks);
        Assert.IsEmpty(_autoStoppedWalks);
    }

    [TestMethod]
    public async Task StartAsync_ResetsAutoStopOnReturnBackToTrueForTheNewWalk()
    {
        await StartTrackingAsync();
        _service.AutoStopOnReturn = false;
        _service.Stop();

        var start = await StartTrackingAsync();

        Assert.IsTrue(_service.AutoStopOnReturn);
        _location.RaiseLocation(start.MetersNorthOf(60, accuracy: 5, secondsLater: 30));
        _location.RaiseLocation(start.MetersNorthOf(70, accuracy: 5, secondsLater: 40));
        _location.RaiseLocation(start.MetersNorthOf(10, accuracy: 5, secondsLater: 80));
        _location.RaiseLocation(start.MetersNorthOf(5, accuracy: 5, secondsLater: 81));

        Assert.AreEqual(TrackingState.Idle, _service.State);
        Assert.HasCount(1, _autoStoppedWalks);
    }

    [TestMethod]
    public async Task LocationChanged_PassingStartWhileDisabledThenReenablingAwayFromStart_AutoStopsOnlyOnNextReturn()
    {
        var start = await StartTrackingAsync();
        _location.RaiseLocation(start.MetersNorthOf(60, accuracy: 5, secondsLater: 30));
        _location.RaiseLocation(start.MetersNorthOf(70, accuracy: 5, secondsLater: 40));
        _service.AutoStopOnReturn = false;

        // Pass through the start on lap 1.
        _location.RaiseLocation(start.MetersNorthOf(10, accuracy: 5, secondsLater: 80));
        _location.RaiseLocation(start.MetersNorthOf(5, accuracy: 5, secondsLater: 81));
        Assert.AreEqual(TrackingState.Tracking, _service.State);

        // Head out on lap 2 and turn auto-stop back on.
        _location.RaiseLocation(start.MetersNorthOf(40, accuracy: 5, secondsLater: 110));
        _service.AutoStopOnReturn = true;
        _location.RaiseLocation(start.MetersNorthOf(60, accuracy: 5, secondsLater: 120));
        Assert.AreEqual(TrackingState.Tracking, _service.State);

        // Returning at the end of lap 2 stops the walk.
        _location.RaiseLocation(start.MetersNorthOf(10, accuracy: 5, secondsLater: 160));
        _location.RaiseLocation(start.MetersNorthOf(5, accuracy: 5, secondsLater: 161));

        Assert.AreEqual(TrackingState.Idle, _service.State);
        Assert.HasCount(1, _autoStoppedWalks);
    }

    [TestMethod]
    public async Task ResumeAsync_AfterAutoStopAtStart_DoesNotImmediatelyStopAgain()
    {
        var start = await StartTrackingAsync();
        _location.RaiseLocation(start.MetersNorthOf(60, accuracy: 5, secondsLater: 30));
        _location.RaiseLocation(start.MetersNorthOf(70, accuracy: 5, secondsLater: 40));
        _location.RaiseLocation(start.MetersNorthOf(10, accuracy: 5, secondsLater: 80));
        _location.RaiseLocation(start.MetersNorthOf(5, accuracy: 5, secondsLater: 81));
        var stopped = _autoStoppedWalks.Single();
        _service.AutoStopOnReturn = false;

        await ResumeTrackingAsync(stopped, start.MetersNorthOf(4, accuracy: 5, secondsLater: 100));

        Assert.IsTrue(_service.AutoStopOnReturn);
        _location.RaiseLocation(start.MetersNorthOf(6, accuracy: 5, secondsLater: 101));
        _location.RaiseLocation(start.MetersNorthOf(3, accuracy: 5, secondsLater: 102));
        Assert.AreEqual(TrackingState.Tracking, _service.State);
        Assert.HasCount(1, _autoStoppedWalks);
    }

    [TestMethod]
    public async Task Stop_AndListeningFailed_DoNotRaiseAutoStopped()
    {
        await StartTrackingAsync();
        _service.Stop();

        await StartTrackingAsync();
        _location.RaiseListeningFailed(GeolocationError.PositionUnavailable);

        Assert.IsEmpty(_autoStoppedWalks);
    }

    // ---------------------------------------------------------------- Return-to-start notification state

    [TestMethod]
    public async Task IsReturnToStartActive_TogglingWhileTracking_RefreshesBackgroundNotificationImmediately()
    {
        await StartTrackingAsync();
        _background.ClearReceivedCalls();

        _service.IsReturnToStartActive = true;
        _service.IsReturnToStartActive = true; // no-op when unchanged

        _background.Received(1).Refresh();

        _service.IsReturnToStartActive = false;

        _background.Received(2).Refresh();
    }

    [TestMethod]
    public void IsReturnToStartActive_ChangingWhileIdle_DoesNotRefreshBackgroundNotification()
    {
        _service.IsReturnToStartActive = true;
        _service.IsReturnToStartActive = false;

        _background.DidNotReceive().Refresh();
    }

    [TestMethod]
    public async Task Stop_ClearsIsReturnToStartActiveWithoutRefreshingBeforeStopping()
    {
        await StartTrackingAsync();
        _service.IsReturnToStartActive = true;
        _background.ClearReceivedCalls();

        _service.Stop();

        Assert.IsFalse(_service.IsReturnToStartActive);
        _background.DidNotReceive().Refresh();
        _background.Received(1).Stop();
    }

    [TestMethod]
    public async Task StartAsync_ResetsIsReturnToStartActiveToFalse()
    {
        _service.IsReturnToStartActive = true;

        await StartTrackingAsync();

        Assert.IsFalse(_service.IsReturnToStartActive);
    }

    // ---------------------------------------------------------------- GPS pre-warming

    [TestMethod]
    public async Task StartWarmupAsync_WhenIdle_StartsListeningWithoutEnteringTrackingOrUpdatingSession()
    {
        await _service.StartWarmupAsync();
        _location.RaiseLocation(FreshFix(accuracy: 8));

        Assert.AreEqual(TrackingState.Idle, _service.State);
        Assert.IsTrue(_location.IsListening);
        Assert.IsFalse(_service.Session.IsActive);
        Assert.IsEmpty(_service.Session.Points);
        Assert.IsEmpty(_positions);
        Assert.AreEqual(0, _trackUpdates);
        Assert.IsFalse(_screenWake.KeepScreenOn);
        _background.DidNotReceive().Start();
    }

    [TestMethod]
    public async Task StartWarmupAsync_ReceivesFreshAccurateFix_StartAsyncCompletesImmediatelyWithoutRestartingListening()
    {
        await _service.StartWarmupAsync();
        var warmFix = FreshFix(accuracy: 8);
        _location.RaiseLocation(warmFix);
        _time.Advance(TimeSpan.FromSeconds(2));

        var result = await _service.StartAsync();

        Assert.AreEqual(StartResult.Started, result);
        Assert.AreSame(warmFix, _service.Session.Points[0]);
        Assert.AreEqual(1, _location.StartListeningCalls);
        Assert.AreEqual(0, _location.StopListeningCalls);
        Assert.AreEqual(0, _location.GetLastKnownLocationCalls);
    }

    [TestMethod]
    public async Task StartWarmupAsync_NoAccurateFixYet_StartAsyncReusesListenerAndConfirmsOnFirstAccurateFix()
    {
        await _service.StartWarmupAsync();
        _location.RaiseLocation(FreshFix(accuracy: 80));

        var startTask = _service.StartAsync();

        Assert.IsFalse(startTask.IsCompleted);
        Assert.AreEqual(1, _location.StartListeningCalls);

        var live = FreshFix(accuracy: 12);
        _location.RaiseLocation(live);
        var result = await startTask;

        Assert.AreEqual(StartResult.Started, result);
        Assert.AreSame(live, _service.Session.Points[0]);
        Assert.AreEqual(1, _location.StartListeningCalls);
    }

    [TestMethod]
    public async Task StartWarmupAsync_WarmFixExpiresBeforeStart_WaitsForLiveFix()
    {
        await _service.StartWarmupAsync();
        _location.RaiseLocation(FreshFix(accuracy: 8));
        _time.Advance(_options.StartFixMaxAge + TimeSpan.FromSeconds(1));

        var startTask = _service.StartAsync();

        Assert.IsFalse(startTask.IsCompleted);

        var live = FreshFix(accuracy: 10);
        _location.RaiseLocation(live);
        var result = await startTask;

        Assert.AreEqual(StartResult.Started, result);
        Assert.AreSame(live, _service.Session.Points[0]);
    }

    [TestMethod]
    public async Task StartWarmupAsync_InaccurateFixDoesNotOverwriteEarlierAccurateWarmFix()
    {
        await _service.StartWarmupAsync();
        var good = FreshFix(accuracy: 8);
        _location.RaiseLocation(good);
        _location.RaiseLocation(FreshFix(accuracy: 80));

        var result = await _service.StartAsync();

        Assert.AreEqual(StartResult.Started, result);
        Assert.AreSame(good, _service.Session.Points[0]);
    }

    [TestMethod]
    public async Task StartWarmupAsync_CalledTwice_StartsListeningOnce()
    {
        await _service.StartWarmupAsync();
        await _service.StartWarmupAsync();

        Assert.AreEqual(1, _location.StartListeningCalls);
    }

    [TestMethod]
    public async Task StopWarmup_WhenIdle_StopsListeningAndUnsubscribes()
    {
        await _service.StartWarmupAsync();

        _service.StopWarmup();

        AssertReturnedToIdle();
        Assert.AreEqual(1, _location.StopListeningCalls);
    }

    [TestMethod]
    public async Task StopWarmup_WhileTracking_DoesNotStopActiveWalk()
    {
        await _service.StartWarmupAsync();
        _location.RaiseLocation(FreshFix(accuracy: 8));
        Assert.AreEqual(StartResult.Started, await _service.StartAsync());

        _service.StopWarmup();

        Assert.AreEqual(TrackingState.Tracking, _service.State);
        Assert.IsTrue(_location.IsListening);
        Assert.AreEqual(0, _location.StopListeningCalls);
    }

    [TestMethod]
    public async Task StopWarmup_CalledWhileStartWarmupInFlight_StopsListeningOnceStartCompletes()
    {
        var gate = new TaskCompletionSource<bool>();
        _location.StartListeningGate = gate.Task;

        var warmupTask = _service.StartWarmupAsync();
        _service.StopWarmup();

        gate.SetResult(true);
        await warmupTask;

        AssertReturnedToIdle();
        Assert.AreEqual(1, _location.StopListeningCalls);
    }

    [TestMethod]
    public async Task StartWarmupAsync_ListeningFailedWhileIdle_StopsListeningSilently()
    {
        await _service.StartWarmupAsync();

        _location.RaiseListeningFailed(GeolocationError.PositionUnavailable);

        AssertReturnedToIdle();
        Assert.IsEmpty(_failures);
    }

    [TestMethod]
    public async Task Stop_WhileWarmupRequested_EndsWalkAndKeepsWarmupListeningUntilStopWarmup()
    {
        await _service.StartWarmupAsync();
        _location.RaiseLocation(FreshFix(accuracy: 8));
        Assert.AreEqual(StartResult.Started, await _service.StartAsync());

        _service.Stop();

        Assert.AreEqual(TrackingState.Idle, _service.State);
        Assert.IsFalse(_service.Session.IsActive);
        Assert.IsFalse(_screenWake.KeepScreenOn);
        _background.Received(1).Stop();
        Assert.IsTrue(_location.IsListening);

        _service.StopWarmup();

        AssertReturnedToIdle();
    }

    [TestMethod]
    public async Task AutoStop_AfterStopWarmupInBackground_StopsListeningCompletely()
    {
        await _service.StartWarmupAsync();
        var start = FreshFix(accuracy: 5);
        _location.RaiseLocation(start);
        Assert.AreEqual(StartResult.Started, await _service.StartAsync());

        // App goes to background while user walks with phone in pocket.
        _service.StopWarmup();

        _location.RaiseLocation(start.MetersNorthOf(60, accuracy: 5, secondsLater: 30));
        _location.RaiseLocation(start.MetersNorthOf(70, accuracy: 5, secondsLater: 40));
        _location.RaiseLocation(start.MetersNorthOf(10, accuracy: 5, secondsLater: 80));
        _location.RaiseLocation(start.MetersNorthOf(5, accuracy: 5, secondsLater: 81));

        AssertReturnedToIdle();
        Assert.HasCount(1, _autoStoppedWalks);
    }

    [TestMethod]
    public async Task GetCurrentLocationAsync_WhenWarmFixIsFresh_ReturnsWarmFixWithoutPolling()
    {
        await _service.StartWarmupAsync();
        var warmFix = FreshFix(accuracy: 8);
        _location.RaiseLocation(warmFix);

        var result = await _service.GetCurrentLocationAsync();

        Assert.AreSame(warmFix, result);
        Assert.IsEmpty(_location.RequestedTimeouts);
        Assert.AreEqual(0, _location.GetLastKnownLocationCalls);
    }

    [TestMethod]
    public async Task GetCurrentLocationAsync_FreshAccurateFix_CanBeUsedImmediatelyByStartAsync()
    {
        var fix = FreshFix(accuracy: 8);
        _location.EnqueueLocations(fix);

        var current = await _service.GetCurrentLocationAsync();
        var result = await _service.StartAsync();

        Assert.AreSame(fix, current);
        Assert.AreEqual(StartResult.Started, result);
        Assert.AreSame(fix, _service.Session.Points[0]);
    }

    // ---------------------------------------------------------------- helpers

    void AssertReturnedToIdle()
    {
        Assert.AreEqual(TrackingState.Idle, _service.State);
        Assert.IsFalse(_location.IsListening);
        Assert.AreEqual(0, _location.LocationChangedSubscriberCount, "LocationChanged still subscribed.");
        Assert.AreEqual(0, _location.ListeningFailedSubscriberCount, "ListeningFailed still subscribed.");
        Assert.IsFalse(_screenWake.KeepScreenOn);
    }
}
