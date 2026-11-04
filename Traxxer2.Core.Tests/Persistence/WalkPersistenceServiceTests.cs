using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Traxxer2.Core.Abstractions;
using Traxxer2.Core.Messaging;
using Traxxer2.Core.Persistence;
using Traxxer2.Core.Tests.Fakes;
using Traxxer2.Core.Tests.TestData;
using Traxxer2.Core.Tracking;
using Traxxer2.Core.Tracking.Filters;

namespace Traxxer2.Core.Tests.Persistence;

[TestClass]
public class WalkPersistenceServiceTests
{
    readonly FakeTimeProvider _time = new(new DateTimeOffset(2025, 1, 15, 8, 30, 0, TimeSpan.Zero));
    readonly WalkPersistenceOptions _options = new();
    readonly FakeTrackingService _tracking;
    readonly IWalkRepository _repository = Substitute.For<IWalkRepository>();
    readonly IUserNotificationService _notifications = Substitute.For<IUserNotificationService>();
    readonly IDialogService _dialogs = Substitute.For<IDialogService>();
    readonly WalkPersistenceService _service;

    public WalkPersistenceServiceTests()
    {
        var trackingOptions = new TrackingOptions();
        var pipeline = new LocationFilterPipeline([new AccuracyFilter(trackingOptions), new MinMovementFilter(trackingOptions)]);
        _tracking = new FakeTrackingService(new TrackingSession(pipeline, _time));

        _service = new WalkPersistenceService(_tracking, _repository, _notifications, _dialogs, _options, _time);
    }

    void ArrangeSaves(Task first, params Task[] rest) =>
        _repository.SaveAsync(Arg.Any<WalkSummary>(), Arg.Any<CancellationToken>()).Returns(first, rest);

    static Task Failure() => Task.FromException(new IOException("disk full"));

    void ArrangeNotificationShown(bool shown) =>
        _notifications.TryNotify(Arg.Any<UserMessage>(), Arg.Any<int>()).Returns(shown);

    void VerifySaveCalls(int count) =>
        _ = _repository.Received(count).SaveAsync(Arg.Any<WalkSummary>(), Arg.Any<CancellationToken>());

    void VerifyNoReport()
    {
        _notifications.DidNotReceiveWithAnyArgs().TryNotify(default!, default);
        _ = _dialogs.DidNotReceiveWithAnyArgs().ShowAlertAsync(default!, default!, default!);
    }

    void VerifyAlert(UserMessage message) =>
        _ = _dialogs.Received(1).ShowAlertAsync(message.Title, message.Body, "OK");

    // New walks are stored with a placeholder name, so match the saved walk by id rather than by value.
    static WalkSummary SameWalk(WalkSummary walk) => Arg.Is<WalkSummary>(saved => saved.Id == walk.Id);

    // ---------------------------------------------------------------- distance threshold

    [TestMethod]
    public async Task PersistAsync_WalkShorterThanTheMinimum_IsNotSaved()
    {
        await _service.PersistAsync(WalkBuilder.Create(distanceMeters: _options.MinDistanceMeters - 0.01));

        VerifySaveCalls(0);
        VerifyNoReport();
    }

    [TestMethod]
    public async Task PersistAsync_WalkExactlyTheMinimum_IsSaved()
    {
        var walk = WalkBuilder.Create(distanceMeters: _options.MinDistanceMeters);

        await _service.PersistAsync(walk);

        _ = _repository.Received(1).SaveAsync(SameWalk(walk), Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public async Task PersistAsync_ZeroDistanceWalk_IsNotSaved()
    {
        await _service.PersistAsync(WalkBuilder.Create(distanceMeters: 0));

        VerifySaveCalls(0);
    }

    [TestMethod]
    public async Task PersistAsync_CustomMinimum_IsRespected()
    {
        var options = new WalkPersistenceOptions { MinDistanceMeters = 500 };
        using var service = new WalkPersistenceService(_tracking, _repository, _notifications, _dialogs, options, _time);

        await service.PersistAsync(WalkBuilder.Create(distanceMeters: 499));
        VerifySaveCalls(0);

        await service.PersistAsync(WalkBuilder.Create(distanceMeters: 500));
        VerifySaveCalls(1);
    }

    // ---------------------------------------------------------------- success and retry

    [TestMethod]
    public async Task PersistAsync_SaveSucceeds_SavesOnceAndReportsNothing()
    {
        var walk = WalkBuilder.Create();
        var cts = new CancellationTokenSource();

        await _service.PersistAsync(walk, cts.Token);

        _ = _repository.Received(1).SaveAsync(SameWalk(walk), cts.Token);
        VerifyNoReport();
    }

    // ---------------------------------------------------------------- placeholder name

    [TestMethod]
    public async Task PersistAsync_UnnamedWalk_IsSavedWithAPendingAutomaticName()
    {
        var walk = WalkBuilder.Create();
        var saved = CaptureSavedWalks();

        await _service.PersistAsync(walk);

        Assert.HasCount(1, saved);
        Assert.AreEqual(Traxxer2.Core.Naming.FallbackWalkNamer.Name(walk.StartedAt), saved[0].Name);
        Assert.IsTrue(saved[0].NameIsAutomatic);
        Assert.IsTrue(saved[0].NamePending);
    }

    [TestMethod]
    public async Task PersistAsync_NamedWalk_KeepsItsName()
    {
        var walk = WalkBuilder.Create() with { Name = "Home loop" };

        await _service.PersistAsync(walk);

        _ = _repository.Received(1).SaveAsync(walk, Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public async Task PersistAsync_FirstSaveFails_RetriesAfterTheDelayAndReportsNothing()
    {
        ArrangeSaves(Failure(), Task.CompletedTask);

        var task = _service.PersistAsync(WalkBuilder.Create());

        Assert.IsFalse(task.IsCompleted);
        VerifySaveCalls(1);

        _time.Advance(_options.RetryDelay - TimeSpan.FromMilliseconds(1));
        Assert.IsFalse(task.IsCompleted);
        VerifySaveCalls(1);

        _time.Advance(TimeSpan.FromMilliseconds(1));
        await task;

        VerifySaveCalls(2);
        VerifyNoReport();
    }

    // ---------------------------------------------------------------- failure reporting

    [TestMethod]
    public async Task PersistAsync_BothSavesFail_NotifiesTheUserAndShowsNoAlert()
    {
        var walk = WalkBuilder.Create();
        ArrangeSaves(Failure(), Failure());
        ArrangeNotificationShown(true);

        var task = _service.PersistAsync(walk);
        _time.Advance(_options.RetryDelay);
        await task;

        VerifySaveCalls(2);
        _notifications.Received(1).TryNotify(WalkMessages.SaveFailed, walk.Id.GetHashCode());
        _ = _dialogs.DidNotReceiveWithAnyArgs().ShowAlertAsync(default!, default!, default!);
    }

    [TestMethod]
    public async Task PersistAsync_BothSavesFailAndNoNotificationShown_FallsBackToAnAlert()
    {
        ArrangeSaves(Failure(), Failure());
        ArrangeNotificationShown(false);

        var task = _service.PersistAsync(WalkBuilder.Create());
        _time.Advance(_options.RetryDelay);
        await task;

        _notifications.Received(1).TryNotify(WalkMessages.SaveFailed, Arg.Any<int>());
        VerifyAlert(WalkMessages.SaveFailed);
    }

    [TestMethod]
    public async Task PersistAsync_NotificationThrows_FallsBackToAnAlert()
    {
        ArrangeSaves(Failure(), Failure());
        _notifications.TryNotify(Arg.Any<UserMessage>(), Arg.Any<int>()).Throws(new InvalidOperationException("boom"));

        var task = _service.PersistAsync(WalkBuilder.Create());
        _time.Advance(_options.RetryDelay);
        await task;

        VerifyAlert(WalkMessages.SaveFailed);
    }

    [TestMethod]
    public async Task PersistAsync_AlertThrows_DoesNotEscape()
    {
        ArrangeSaves(Failure(), Failure());
        ArrangeNotificationShown(false);
        _dialogs.ShowAlertAsync(default!, default!, default!)
            .ReturnsForAnyArgs(Task.FromException(new InvalidOperationException("no window")));

        var task = _service.PersistAsync(WalkBuilder.Create());
        _time.Advance(_options.RetryDelay);

        await task;
    }

    [TestMethod]
    public async Task PersistAsync_WalksFailingTogether_GetSeparateNotificationIds()
    {
        var one = WalkBuilder.Create();
        var two = WalkBuilder.Create();
        ArrangeSaves(Failure(), Failure(), Failure(), Failure());
        ArrangeNotificationShown(true);

        var first = _service.PersistAsync(one);
        var second = _service.PersistAsync(two);
        _time.Advance(_options.RetryDelay);
        await Task.WhenAll(first, second);

        _notifications.Received(1).TryNotify(WalkMessages.SaveFailed, one.Id.GetHashCode());
        _notifications.Received(1).TryNotify(WalkMessages.SaveFailed, two.Id.GetHashCode());
    }

    // ---------------------------------------------------------------- cancellation

    [TestMethod]
    public async Task PersistAsync_SaveIsCancelled_DoesNotRetryOrReport()
    {
        ArrangeSaves(Task.FromException(new OperationCanceledException()));

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => _service.PersistAsync(WalkBuilder.Create()));

        VerifySaveCalls(1);
        VerifyNoReport();
    }

    [TestMethod]
    public async Task PersistAsync_CancelledWhileWaitingToRetry_StopsWithoutRetryingOrReporting()
    {
        using var cts = new CancellationTokenSource();
        ArrangeSaves(Failure(), Failure());

        var task = _service.PersistAsync(WalkBuilder.Create(), cts.Token);
        await cts.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => task);

        VerifySaveCalls(1);
        VerifyNoReport();
    }

    [TestMethod]
    public async Task PersistAsync_NullWalk_Throws() =>
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => _service.PersistAsync(null!));

    // ---------------------------------------------------------------- WalkFinished wiring

    [TestMethod]
    public void WalkFinished_SavesTheWalk()
    {
        var walk = WalkBuilder.Create();

        _tracking.RaiseWalkFinished(walk);

        _ = _repository.Received(1).SaveAsync(SameWalk(walk), Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public void WalkFinished_ShortWalk_IsNotSaved()
    {
        _tracking.RaiseWalkFinished(WalkBuilder.Create(distanceMeters: 2));

        VerifySaveCalls(0);
    }

    [TestMethod]
    public void WalkFinished_EveryWalkIsSaved()
    {
        _tracking.RaiseWalkFinished(WalkBuilder.Create());
        _tracking.RaiseWalkFinished(WalkBuilder.Create());

        VerifySaveCalls(2);
    }

    // ---------------------------------------------------------------- WalkSaved

    List<WalkSummary> CaptureSavedWalks()
    {
        var saved = new List<WalkSummary>();
        _service.WalkSaved += (_, walk) => saved.Add(walk);
        return saved;
    }

    [TestMethod]
    public async Task WalkSaved_SaveSucceeds_IsRaisedOnceWithTheWalk()
    {
        var saved = CaptureSavedWalks();
        var walk = WalkBuilder.Create();

        await _service.PersistAsync(walk);

        Assert.HasCount(1, saved);
        Assert.AreEqual(walk.Id, saved[0].Id);
    }

    [TestMethod]
    public async Task WalkSaved_RaisedByTheServiceItself_NotAnotherSender()
    {
        object? sender = null;
        _service.WalkSaved += (s, _) => sender = s;

        await _service.PersistAsync(WalkBuilder.Create());

        Assert.AreSame(_service, sender);
    }

    [TestMethod]
    public async Task WalkSaved_ShortWalk_IsNotRaised()
    {
        var saved = CaptureSavedWalks();

        await _service.PersistAsync(WalkBuilder.Create(distanceMeters: _options.MinDistanceMeters - 0.01));

        Assert.IsEmpty(saved);
    }

    [TestMethod]
    public async Task WalkSaved_NotRaisedUntilTheSaveHasCompleted()
    {
        var pending = new TaskCompletionSource();
        ArrangeSaves(pending.Task);
        var saved = CaptureSavedWalks();

        var task = _service.PersistAsync(WalkBuilder.Create());

        Assert.IsEmpty(saved);

        pending.SetResult();
        await task;

        Assert.HasCount(1, saved);
    }

    [TestMethod]
    public async Task WalkSaved_SaveSucceedsOnRetry_IsRaisedOnce()
    {
        ArrangeSaves(Failure(), Task.CompletedTask);
        var saved = CaptureSavedWalks();

        var task = _service.PersistAsync(WalkBuilder.Create());
        Assert.IsEmpty(saved);

        _time.Advance(_options.RetryDelay);
        await task;

        Assert.HasCount(1, saved);
    }

    [TestMethod]
    public async Task WalkSaved_BothSavesFail_IsNotRaised()
    {
        ArrangeSaves(Failure(), Failure());
        ArrangeNotificationShown(true);
        var saved = CaptureSavedWalks();

        var task = _service.PersistAsync(WalkBuilder.Create());
        _time.Advance(_options.RetryDelay);
        await task;

        Assert.IsEmpty(saved);
    }

    [TestMethod]
    public async Task WalkSaved_SubscriberThrows_OtherSubscribersStillHearAndNothingIsReported()
    {
        var saved = new List<WalkSummary>();
        _service.WalkSaved += (_, _) => throw new InvalidOperationException("boom");
        _service.WalkSaved += (_, walk) => saved.Add(walk);

        await _service.PersistAsync(WalkBuilder.Create());

        Assert.HasCount(1, saved);
        VerifyNoReport();
    }

    [TestMethod]
    public void WalkSaved_WalkFinished_IsRaisedOnceTheWalkIsStored()
    {
        var saved = CaptureSavedWalks();
        var walk = WalkBuilder.Create();

        _tracking.RaiseWalkFinished(walk);

        Assert.HasCount(1, saved);
        Assert.AreEqual(walk.Id, saved[0].Id);
    }

    [TestMethod]
    public async Task WalkSaved_NoSubscribers_PersistingStillWorks()
    {
        await _service.PersistAsync(WalkBuilder.Create());

        VerifySaveCalls(1);
    }

    // ---------------------------------------------------------------- Dispose

    [TestMethod]
    public void Dispose_StopsListeningToFinishedWalks()
    {
        Assert.IsTrue(_tracking.HasSubscribers);

        _service.Dispose();
        _tracking.RaiseWalkFinished(WalkBuilder.Create());

        Assert.IsFalse(_tracking.HasSubscribers);
        VerifySaveCalls(0);
    }

    [TestMethod]
    public void Dispose_CalledTwice_DoesNotThrow()
    {
        _service.Dispose();
        _service.Dispose();
    }
}
