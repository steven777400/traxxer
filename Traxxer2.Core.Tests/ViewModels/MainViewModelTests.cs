using Microsoft.Extensions.Time.Testing;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Devices.Sensors;
using NSubstitute;
using Traxxer2.Core.Abstractions;
using Traxxer2.Core.Formatting;
using Traxxer2.Core.Mapping;
using Traxxer2.Core.Messaging;
using Traxxer2.Core.Naming;
using Traxxer2.Core.Persistence;
using Traxxer2.Core.Tests.Fakes;
using Traxxer2.Core.Tests.TestData;
using Traxxer2.Core.Tracking;
using Traxxer2.Core.Tracking.Filters;
using Traxxer2.Core.Updates;
using Traxxer2.Core.ViewModels;

namespace Traxxer2.Core.Tests.ViewModels;

[TestClass]
public class MainViewModelTests
{
    readonly FakeTimeProvider _time = new(new DateTimeOffset(2025, 1, 15, 8, 30, 0, TimeSpan.Zero));
    readonly TrackingOptions _options = new() { StopMinDuration = TimeSpan.FromSeconds(60) };
    readonly TrackingSession _session;
    readonly FakeTrackingService _tracking;
    readonly FakeUiTicker _ticker = new();
    readonly FakeWalkSavedSource _saved = new();
    readonly IPermissionService _permissions = Substitute.For<IPermissionService>();
    readonly IDialogService _dialogs = Substitute.For<IDialogService>();
    readonly IMapService _map = Substitute.For<IMapService>();
    readonly MainViewModel _vm;

    readonly Location _home = LocationBuilder.At(40.0, -75.0, accuracy: 5);

    public MainViewModelTests()
    {
        var pipeline = new LocationFilterPipeline([new AccuracyFilter(_options), new MinMovementFilter(_options)]);
        _session = new TrackingSession(pipeline, _time, _options);
        _tracking = new FakeTrackingService(_session) { CurrentLocation = _home };

        _permissions.RequestLocationWhenInUseAsync().Returns(true);
        _permissions.RequestNotificationsAsync().Returns(true);

        _vm = CreateViewModel();
    }

    MainViewModel CreateViewModel() => new(_tracking, _permissions, _dialogs, _map, _ticker, _saved);

    async Task InitializeAsync()
    {
        await _vm.InitializeAsync();
        Assert.IsTrue(_vm.IsInitialized);
        _map.ClearReceivedCalls();
        _dialogs.ClearReceivedCalls();
    }

    void VerifyAlert(UserMessage message) =>
        _ = _dialogs.Received(1).ShowAlertAsync(message.Title, message.Body, "OK");

    void VerifyNoAlert() =>
        _ = _dialogs.DidNotReceiveWithAnyArgs().ShowAlertAsync(default!, default!, default!);

    /// <summary>Starts a session and raises the state change the real service would raise.</summary>
    void BeginWalk(Location? start = null)
    {
        _session.Start(start ?? _home);
        _tracking.RaiseStateChanged(TrackingState.Tracking);
    }

    /// <summary>Raises the map event the real map service raises when the user drags the map.</summary>
    void UserPansTheMap() => _map.UserMovedMap += Raise.Event();

    // ---------------------------------------------------------------- Construction

    [TestMethod]
    public void Constructor_StartsIdleWithZeroedStats()
    {
        Assert.AreEqual(TrackingState.Idle, _vm.State);
        Assert.IsFalse(_vm.IsTracking);
        Assert.IsFalse(_vm.IsStatsVisible);
        Assert.IsFalse(_vm.IsInitialized);
        Assert.AreEqual("Initializing...", _vm.StartStopText);
        Assert.AreEqual("00:00:00", _vm.ElapsedText);
        Assert.AreEqual(DistanceFormatter.Format(0), _vm.DistanceText);
        Assert.AreEqual(SpeedFormatter.NoSpeedText, _vm.SpeedText);
    }

    [TestMethod]
    public void Constructor_AdoptsTheTrackingServiceState()
    {
        _tracking.State = TrackingState.Tracking;

        using var vm = CreateViewModel();

        Assert.AreEqual(TrackingState.Tracking, vm.State);
        Assert.IsTrue(vm.IsTracking);
        Assert.IsTrue(vm.IsStatsVisible);
        Assert.AreEqual("Stop", vm.StartStopText);
    }

    [TestMethod]
    public void Constructor_CommandsAreDisabledUntilInitialized()
    {
        Assert.IsFalse(_vm.StartStopCommand.CanExecute(null));
        Assert.IsFalse(_vm.RecenterCommand.CanExecute(null));
    }

    // ---------------------------------------------------------------- InitializeAsync

    [TestMethod]
    public async Task InitializeAsync_Success_ShowsAndCentersOnTheCurrentLocation()
    {
        await _vm.InitializeAsync();

        Assert.IsTrue(_vm.IsInitialized);
        _map.Received(1).ShowMyLocation(_home);
        _map.Received(1).CenterAndZoomTo(_home);
        VerifyNoAlert();
    }

    [TestMethod]
    public async Task InitializeAsync_Success_EnablesCommandsAndRaisesCanExecuteChanged()
    {
        var startStopChanged = 0;
        var recenterChanged = 0;
        var changed = new List<string?>();
        _vm.StartStopCommand.CanExecuteChanged += (_, _) => startStopChanged++;
        _vm.RecenterCommand.CanExecuteChanged += (_, _) => recenterChanged++;
        _vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        await _vm.InitializeAsync();

        Assert.IsTrue(_vm.StartStopCommand.CanExecute(null));
        Assert.IsTrue(_vm.RecenterCommand.CanExecute(null));
        Assert.AreEqual("Start", _vm.StartStopText);
        Assert.IsGreaterThan(0, startStopChanged);
        Assert.IsGreaterThan(0, recenterChanged);
        CollectionAssert.Contains(changed, nameof(MainViewModel.StartStopText));
    }

    [TestMethod]
    public async Task InitializeAsync_PermissionDenied_ShowsAlertAndStaysUninitialized()
    {
        _permissions.RequestLocationWhenInUseAsync().Returns(false);

        await _vm.InitializeAsync();

        Assert.IsFalse(_vm.IsInitialized);
        Assert.AreEqual("Initializing...", _vm.StartStopText);
        Assert.AreEqual(0, _tracking.GetCurrentLocationCalls);
        VerifyAlert(LocationErrorMessages.PermissionRequired);
        _map.DidNotReceiveWithAnyArgs().ShowMyLocation(default!);
        Assert.IsFalse(_vm.StartStopCommand.CanExecute(null));
    }

    [TestMethod]
    public async Task InitializeAsync_NoLocationAvailable_ShowsAlertAndStaysUninitialized()
    {
        _tracking.CurrentLocation = null;

        await _vm.InitializeAsync();

        Assert.IsFalse(_vm.IsInitialized);
        VerifyAlert(LocationErrorMessages.LocationNotDetermined);
        _map.DidNotReceiveWithAnyArgs().ShowMyLocation(default!);
        _map.DidNotReceiveWithAnyArgs().CenterAndZoomTo(default!);
    }

    [TestMethod]
    [DataRow(typeof(FeatureNotSupportedException))]
    [DataRow(typeof(FeatureNotEnabledException))]
    [DataRow(typeof(PermissionException))]
    public async Task InitializeAsync_LocationException_ShowsInitializeMessage(Type exceptionType)
    {
        var exception = (Exception)Activator.CreateInstance(exceptionType, "boom")!;
        _tracking.GetCurrentLocationException = exception;

        await _vm.InitializeAsync();

        Assert.IsFalse(_vm.IsInitialized);
        VerifyAlert(LocationErrorMessages.ForException(exception, LocationOperation.Initialize));
    }

    [TestMethod]
    public async Task InitializeAsync_AfterAFailure_RetriesOnTheNextCall()
    {
        _permissions.RequestLocationWhenInUseAsync().Returns(false, true);

        await _vm.InitializeAsync();
        Assert.IsFalse(_vm.IsInitialized);

        await _vm.InitializeAsync();

        Assert.IsTrue(_vm.IsInitialized);
        _map.Received(1).CenterAndZoomTo(_home);
    }

    [TestMethod]
    public async Task InitializeAsync_AlreadyInitialized_DoesNothing()
    {
        await InitializeAsync();
        _permissions.ClearReceivedCalls();
        _tracking.CurrentLocation = LocationBuilder.At(41.0, -74.0);

        await _vm.InitializeAsync();

        _ = _permissions.DidNotReceive().RequestLocationWhenInUseAsync();
        Assert.AreEqual(1, _tracking.GetCurrentLocationCalls);
        _map.DidNotReceiveWithAnyArgs().ShowMyLocation(default!);
    }

    [TestMethod]
    public async Task InitializeAsync_Success_ChecksForUpdatesOnce()
    {
        var updates = Substitute.For<IAppUpdateService>();
        using var vm = new MainViewModel(_tracking, _permissions, _dialogs, _map, _ticker, _saved, updates: updates);

        await vm.InitializeAsync();
        await vm.InitializeAsync();

        await updates.Received(1).CheckForUpdateAsync(Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public async Task InitializeAsync_Failure_DoesNotCheckForUpdatesUntilRetrySucceeds()
    {
        _permissions.RequestLocationWhenInUseAsync().Returns(false, true);
        var updates = Substitute.For<IAppUpdateService>();
        using var vm = new MainViewModel(_tracking, _permissions, _dialogs, _map, _ticker, _saved, updates: updates);

        await vm.InitializeAsync();
        await updates.DidNotReceiveWithAnyArgs().CheckForUpdateAsync(default);

        await vm.InitializeAsync();
        await updates.Received(1).CheckForUpdateAsync(Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public async Task InitializeAsync_UpdateCheckThrows_StillCompletesInitialization()
    {
        var updates = Substitute.For<IAppUpdateService>();
        updates.CheckForUpdateAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromException<bool>(new InvalidOperationException("boom")));
        using var vm = new MainViewModel(_tracking, _permissions, _dialogs, _map, _ticker, _saved, updates: updates);

        await vm.InitializeAsync();

        Assert.IsTrue(vm.IsInitialized);
    }

    [TestMethod]
    public async Task InitializeAsync_WhileAnotherCallIsInFlight_IsIgnored()
    {
        var permission = new TaskCompletionSource<bool>();
        _permissions.RequestLocationWhenInUseAsync().Returns(permission.Task);

        var first = _vm.InitializeAsync();
        await _vm.InitializeAsync();

        _ = _permissions.Received(1).RequestLocationWhenInUseAsync();

        permission.SetResult(true);
        await first;

        Assert.IsTrue(_vm.IsInitialized);
        _map.Received(1).CenterAndZoomTo(_home);
    }

    [TestMethod]
    public async Task InitializeAsync_UnexpectedException_PropagatesAndAllowsRetry()
    {
        _tracking.GetCurrentLocationException = new InvalidOperationException("bug");

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => _vm.InitializeAsync());

        Assert.IsFalse(_vm.IsInitialized);
        VerifyNoAlert();

        _tracking.GetCurrentLocationException = null;
        await _vm.InitializeAsync();

        Assert.IsTrue(_vm.IsInitialized);
    }

    // ---------------------------------------------------------------- Page visibility & GPS pre-warming

    [TestMethod]
    public async Task OnPageVisibleAsync_InitializesAndStartsWarmup()
    {
        await _vm.OnPageVisibleAsync();

        Assert.IsTrue(_vm.IsInitialized);
        Assert.AreEqual(1, _tracking.StartWarmupCalls);
    }

    [TestMethod]
    public async Task OnPageVisibleAsync_WhenInitializationFails_DoesNotStartWarmup()
    {
        _permissions.RequestLocationWhenInUseAsync().Returns(false);

        await _vm.OnPageVisibleAsync();

        Assert.IsFalse(_vm.IsInitialized);
        Assert.AreEqual(0, _tracking.StartWarmupCalls);
    }

    [TestMethod]
    public async Task OnPageVisibleAsync_WhenAlreadyInitialized_StartsWarmupWithoutReinitializing()
    {
        await InitializeAsync();
        _permissions.ClearReceivedCalls();

        await _vm.OnPageVisibleAsync();

        _ = _permissions.DidNotReceive().RequestLocationWhenInUseAsync();
        Assert.AreEqual(1, _tracking.GetCurrentLocationCalls);
        Assert.AreEqual(1, _tracking.StartWarmupCalls);
    }

    [TestMethod]
    [DataRow(typeof(FeatureNotSupportedException))]
    [DataRow(typeof(FeatureNotEnabledException))]
    [DataRow(typeof(PermissionException))]
    public async Task OnPageVisibleAsync_WarmupThrowsLocationException_SwallowsWithoutAlert(Type exceptionType)
    {
        _tracking.StartWarmupException = (Exception)Activator.CreateInstance(exceptionType, "boom")!;

        await _vm.OnPageVisibleAsync();

        Assert.IsTrue(_vm.IsInitialized);
        Assert.AreEqual(1, _tracking.StartWarmupCalls);
        VerifyNoAlert();
    }

    [TestMethod]
    public async Task OnPageVisibleAsync_PageHiddenWhileInitializing_DoesNotStartWarmup()
    {
        var gate = new TaskCompletionSource();
        _tracking.GetCurrentLocationGate = gate.Task;

        var visibleTask = _vm.OnPageVisibleAsync();
        _vm.OnPageHidden();

        gate.SetResult();
        await visibleTask;

        Assert.IsTrue(_vm.IsInitialized);
        Assert.AreEqual(0, _tracking.StartWarmupCalls);
        Assert.AreEqual(1, _tracking.StopWarmupCalls);
    }

    [TestMethod]
    public void OnPageHidden_StopsWarmup()
    {
        _vm.OnPageHidden();

        Assert.AreEqual(1, _tracking.StopWarmupCalls);
    }

    [TestMethod]
    public void OnUnloaded_StopsWarmup()
    {
        _vm.OnUnloaded();

        Assert.AreEqual(1, _tracking.StopWarmupCalls);
    }

    // ---------------------------------------------------------------- StartStopCommand

    [TestMethod]
    public async Task StartStop_WhenIdle_StartsTracking()
    {
        await InitializeAsync();

        await _vm.StartStopCommand.ExecuteAsync(null);

        Assert.AreEqual(1, _tracking.StartCalls);
        Assert.AreEqual(0, _tracking.StopCalls);
        VerifyNoAlert();
    }

    [TestMethod]
    public async Task StartStop_LocationNotConfirmed_ShowsGpsAlert()
    {
        await InitializeAsync();
        _tracking.NextStartResult = StartResult.LocationNotConfirmed;

        await _vm.StartStopCommand.ExecuteAsync(null);

        VerifyAlert(LocationErrorMessages.GpsNotConfirmed);
        Assert.AreEqual(0, _tracking.StopCalls);
    }

    [TestMethod]
    public async Task StartStop_ListeningFailedToStart_ShowsUpdatesAlert()
    {
        await InitializeAsync();
        _tracking.NextStartResult = StartResult.ListeningFailedToStart;

        await _vm.StartStopCommand.ExecuteAsync(null);

        VerifyAlert(LocationErrorMessages.UpdatesNotStarted);
        Assert.AreEqual(0, _tracking.StopCalls);
    }

    [TestMethod]
    public async Task StartStop_WhenTracking_StopsInsteadOfStarting()
    {
        await InitializeAsync();
        BeginWalk();

        await _vm.StartStopCommand.ExecuteAsync(null);

        Assert.AreEqual(1, _tracking.StopCalls);
        Assert.AreEqual(0, _tracking.StartCalls);
        VerifyNoAlert();
    }

    [TestMethod]
    [DataRow(typeof(FeatureNotSupportedException))]
    [DataRow(typeof(FeatureNotEnabledException))]
    [DataRow(typeof(PermissionException))]
    public async Task StartStop_LocationException_StopsAndShowsTrackMessage(Type exceptionType)
    {
        await InitializeAsync();
        var exception = (Exception)Activator.CreateInstance(exceptionType, "boom")!;
        _tracking.StartException = exception;

        await _vm.StartStopCommand.ExecuteAsync(null);

        Assert.AreEqual(1, _tracking.StopCalls);
        VerifyAlert(LocationErrorMessages.ForException(exception, LocationOperation.Track));
    }

    [TestMethod]
    public async Task StartStop_UnexpectedException_Propagates()
    {
        await InitializeAsync();
        _tracking.StartException = new InvalidOperationException("bug");

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => _vm.StartStopCommand.ExecuteAsync(null));

        VerifyNoAlert();
    }

    [TestMethod]
    public async Task StartStop_WhenIdle_RequestsNotificationPermissionBeforeStarting()
    {
        await InitializeAsync();

        await _vm.StartStopCommand.ExecuteAsync(null);

        _ = _permissions.Received(1).RequestNotificationsAsync();
        Assert.AreEqual(1, _tracking.StartCalls);
        VerifyNoAlert();
    }

    [TestMethod]
    public async Task StartStop_NotificationPermissionDenied_ShowsExplanationAndStillStarts()
    {
        await InitializeAsync();
        _permissions.RequestNotificationsAsync().Returns(false);

        await _vm.StartStopCommand.ExecuteAsync(null);

        VerifyAlert(NotificationMessages.PermissionDenied);
        Assert.AreEqual(1, _tracking.StartCalls);
    }

    [TestMethod]
    public async Task StartStop_NotificationPermissionDeniedAgain_WarnsOnlyOncePerRun()
    {
        await InitializeAsync();
        _permissions.RequestNotificationsAsync().Returns(false);

        await _vm.StartStopCommand.ExecuteAsync(null);
        await _vm.StartStopCommand.ExecuteAsync(null);

        VerifyAlert(NotificationMessages.PermissionDenied);
        Assert.AreEqual(2, _tracking.StartCalls);
    }

    [TestMethod]
    public async Task StartStop_WhenTracking_DoesNotRequestNotificationPermission()
    {
        await InitializeAsync();
        BeginWalk();

        await _vm.StartStopCommand.ExecuteAsync(null);

        _ = _permissions.DidNotReceive().RequestNotificationsAsync();
    }

    // ---------------------------------------------------------------- ZoomToWalkCommand

    [TestMethod]
    public void ZoomToWalk_WhileViewingASavedWalk_FitsThatWalk()
    {
        var walk = SavedWalk();
        _vm.ShowWalk(walk);
        _map.ClearReceivedCalls();

        _vm.ZoomToWalkCommand.Execute(null);

        _map.Received(1).ZoomToFit(walk.Points);
        Assert.IsFalse(_vm.IsLocationLocked);
    }

    [TestMethod]
    public void ZoomToWalk_WhileTracking_FitsTheLiveWalkAndRelocksTheLocation()
    {
        BeginWalk();
        _session.Process(_home.MetersNorthOf(100, accuracy: 5));
        UserPansTheMap();
        _map.ClearReceivedCalls();

        _vm.ZoomToWalkCommand.Execute(null);

        _map.Received(1).ZoomToFitCenteredOn(_session.Points, _session.Points[^1]);
        _map.DidNotReceiveWithAnyArgs().ZoomToFit(default!);
        Assert.IsTrue(_vm.IsLocationLocked);
    }

    [TestMethod]
    public void ZoomToWalk_AfterStartingFromHistory_FitsTheLiveWalkInsteadOfTheOldWalk()
    {
        var savedWalk = SavedWalk();
        _vm.ShowWalk(savedWalk);
        BeginWalk();
        _map.ClearReceivedCalls();

        _vm.ZoomToWalkCommand.Execute(null);

        _map.Received(1).ZoomToFitCenteredOn(_session.Points, _session.Points[^1]);
        _map.DidNotReceive().ZoomToFit(savedWalk.Points);
    }

    [TestMethod]
    public void CanZoomToWalk_IsOnlyTrueForALiveOrSavedWalk()
    {
        Assert.IsFalse(_vm.CanZoomToWalk);

        _vm.ShowWalk(SavedWalk());
        Assert.IsTrue(_vm.CanZoomToWalk);

        _vm.CloseWalkCommand.Execute(null);
        BeginWalk();
        Assert.IsTrue(_vm.CanZoomToWalk);
    }

    // ---------------------------------------------------------------- RecenterCommand

    [TestMethod]
    public async Task Recenter_WhenIdle_FetchesAndCentersOnTheFreshLocation()
    {
        await InitializeAsync();
        var moved = LocationBuilder.At(41.0, -74.0);
        _tracking.CurrentLocation = moved;

        await _vm.RecenterCommand.ExecuteAsync(null);

        Assert.AreEqual(2, _tracking.GetCurrentLocationCalls);
        _map.Received(1).ShowMyLocation(moved);
        _map.Received(1).CenterOn(moved);
        _map.DidNotReceiveWithAnyArgs().CenterAndZoomTo(default!);
    }

    [TestMethod]
    public async Task Recenter_WhenIdleAndNoLocation_DoesNothing()
    {
        await InitializeAsync();
        _tracking.CurrentLocation = null;

        await _vm.RecenterCommand.ExecuteAsync(null);

        _map.DidNotReceiveWithAnyArgs().ShowMyLocation(default!);
        _map.DidNotReceiveWithAnyArgs().CenterOn(default!);
        VerifyNoAlert();
    }

    [TestMethod]
    public async Task Recenter_WhileTracking_CentersOnTheLastKnownPositionWithoutANewLookup()
    {
        await InitializeAsync();
        BeginWalk();
        var latest = _home.MetersNorthOf(20, accuracy: 5);
        _tracking.RaisePositionUpdated(latest);
        UserPansTheMap();
        _map.ClearReceivedCalls();

        await _vm.RecenterCommand.ExecuteAsync(null);

        Assert.AreEqual(1, _tracking.GetCurrentLocationCalls);
        _map.Received(1).CenterOn(latest);
        _map.DidNotReceiveWithAnyArgs().ShowMyLocation(default!);
    }

    [TestMethod]
    [DataRow(typeof(FeatureNotSupportedException))]
    [DataRow(typeof(FeatureNotEnabledException))]
    [DataRow(typeof(PermissionException))]
    public async Task Recenter_LocationException_ShowsRecenterMessage(Type exceptionType)
    {
        await InitializeAsync();
        var exception = (Exception)Activator.CreateInstance(exceptionType, "boom")!;
        _tracking.GetCurrentLocationException = exception;

        await _vm.RecenterCommand.ExecuteAsync(null);

        VerifyAlert(LocationErrorMessages.ForException(exception, LocationOperation.Recenter));
        _map.DidNotReceiveWithAnyArgs().CenterOn(default!);
    }

    // ---------------------------------------------------------------- Location lock

    [TestMethod]
    public void LocationLock_StartsOff()
    {
        Assert.IsFalse(_vm.IsLocationLocked);
    }

    [TestMethod]
    public void LocationLock_EngagesWhenTrackingStarts()
    {
        BeginWalk();

        Assert.IsTrue(_vm.IsLocationLocked);
    }

    [TestMethod]
    public void LocationLock_StaysOffWhileLocating()
    {
        _tracking.RaiseStateChanged(TrackingState.Locating);

        Assert.IsFalse(_vm.IsLocationLocked);
    }

    [TestMethod]
    public void LocationLock_ClearsWhenTrackingStops()
    {
        BeginWalk();

        _session.Stop();
        _tracking.RaiseStateChanged(TrackingState.Idle);

        Assert.IsFalse(_vm.IsLocationLocked);
    }

    [TestMethod]
    public void LocationLock_StaysOffWhenStartingFails()
    {
        _tracking.RaiseStateChanged(TrackingState.Locating);
        _tracking.RaiseStateChanged(TrackingState.Idle);

        Assert.IsFalse(_vm.IsLocationLocked);
    }

    [TestMethod]
    public void LocationLock_ClearsWhenTheUserPansTheMap()
    {
        BeginWalk();

        UserPansTheMap();

        Assert.IsFalse(_vm.IsLocationLocked);
    }

    [TestMethod]
    public void LocationLock_RaisesPropertyChanged()
    {
        var changed = new List<string?>();
        _vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        BeginWalk();
        UserPansTheMap();

        Assert.AreEqual(2, changed.Count(name => name == nameof(MainViewModel.IsLocationLocked)));
    }

    [TestMethod]
    public void PositionUpdated_WhileLocked_FollowsTheLocation()
    {
        BeginWalk();
        _map.ClearReceivedCalls();
        var fix = _home.MetersNorthOf(20, accuracy: 5);

        _tracking.RaisePositionUpdated(fix);

        _map.Received(1).ShowMyLocation(fix);
        _map.Received(1).CenterOn(fix);
        _map.DidNotReceiveWithAnyArgs().CenterAndZoomTo(default!);
    }

    [TestMethod]
    public void PositionUpdated_AfterTheUserPans_NoLongerFollows()
    {
        BeginWalk();
        UserPansTheMap();
        _map.ClearReceivedCalls();
        var fix = _home.MetersNorthOf(20, accuracy: 5);

        _tracking.RaisePositionUpdated(fix);

        _map.Received(1).ShowMyLocation(fix);
        _map.DidNotReceiveWithAnyArgs().CenterOn(default!);
    }

    [TestMethod]
    public async Task Recenter_WhileLocked_UnlocksWithoutMovingTheMap()
    {
        await InitializeAsync();
        BeginWalk();
        _map.ClearReceivedCalls();

        await _vm.RecenterCommand.ExecuteAsync(null);

        Assert.IsFalse(_vm.IsLocationLocked);
        Assert.AreEqual(1, _tracking.GetCurrentLocationCalls);
        _map.DidNotReceiveWithAnyArgs().CenterOn(default!);
    }

    [TestMethod]
    public async Task Recenter_WhileTrackingAfterAPan_RelocksAndFollowsAgain()
    {
        await InitializeAsync();
        BeginWalk();
        UserPansTheMap();

        await _vm.RecenterCommand.ExecuteAsync(null);
        _map.ClearReceivedCalls();
        var fix = _home.MetersNorthOf(20, accuracy: 5);
        _tracking.RaisePositionUpdated(fix);

        Assert.IsTrue(_vm.IsLocationLocked);
        _map.Received(1).CenterOn(fix);
    }

    [TestMethod]
    public async Task Recenter_WhenIdle_DoesNotLockTheMap()
    {
        await InitializeAsync();

        await _vm.RecenterCommand.ExecuteAsync(null);
        _map.ClearReceivedCalls();
        _tracking.RaisePositionUpdated(_home.MetersNorthOf(20, accuracy: 5));

        Assert.IsFalse(_vm.IsLocationLocked);
        _map.DidNotReceiveWithAnyArgs().CenterOn(default!);
    }

    [TestMethod]
    public async Task Recenter_LookupFinishingAfterTheWalkEnded_DoesNotLock()
    {
        await InitializeAsync();
        var lookup = new TaskCompletionSource();
        _tracking.GetCurrentLocationGate = lookup.Task;
        var recenter = _vm.RecenterCommand.ExecuteAsync(null);

        BeginWalk();
        _session.Stop();
        _tracking.RaiseStateChanged(TrackingState.Idle);
        lookup.SetResult();
        await recenter;

        Assert.IsFalse(_vm.IsLocationLocked);
    }

    // ---------------------------------------------------------------- State changes

    [TestMethod]
    public void StateChanged_ToLocating_ShowsLocatingAndKeepsTickerStopped()
    {
        _tracking.RaiseStateChanged(TrackingState.Locating);

        Assert.AreEqual(TrackingState.Locating, _vm.State);
        Assert.AreEqual("Locating...", _vm.StartStopText);
        Assert.IsFalse(_vm.IsTracking);
        Assert.IsFalse(_ticker.IsRunning);
    }

    [TestMethod]
    public void StateChanged_ToTracking_ShowsStopAndStartsTheTickerEverySecond()
    {
        _tracking.RaiseStateChanged(TrackingState.Tracking);

        Assert.AreEqual(TrackingState.Tracking, _vm.State);
        Assert.AreEqual("Stop", _vm.StartStopText);
        Assert.IsTrue(_vm.IsTracking);
        Assert.IsTrue(_ticker.IsRunning);
        Assert.AreEqual(TimeSpan.FromSeconds(1), _ticker.Interval);
    }

    [TestMethod]
    public async Task StateChanged_BackToIdle_ShowsStartAndStopsTheTicker()
    {
        await InitializeAsync();
        BeginWalk();

        _session.Stop();
        _tracking.RaiseStateChanged(TrackingState.Idle);

        Assert.AreEqual("Start", _vm.StartStopText);
        Assert.IsFalse(_vm.IsTracking);
        Assert.IsFalse(_ticker.IsRunning);
    }

    [TestMethod]
    public void StateChanged_RaisesPropertyChangedForDerivedProperties()
    {
        var changed = new List<string?>();
        _vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        _tracking.RaiseStateChanged(TrackingState.Tracking);

        CollectionAssert.Contains(changed, nameof(MainViewModel.State));
        CollectionAssert.Contains(changed, nameof(MainViewModel.StartStopText));
        CollectionAssert.Contains(changed, nameof(MainViewModel.IsTracking));
    }

    [TestMethod]
    public void StateChanged_ToIdleAfterAWalk_KeepsTheFinalStatTexts()
    {
        BeginWalk();
        _session.Process(_home.MetersNorthOf(DistanceFormatter.MetersPerMile, accuracy: 5));
        _time.Advance(TimeSpan.FromMinutes(20));

        _session.Stop();
        _tracking.RaiseStateChanged(TrackingState.Idle);

        Assert.AreEqual("00:20:00", _vm.ElapsedText);
        Assert.AreEqual(DistanceFormatter.Format(_session.TotalMeters), _vm.DistanceText);
        Assert.AreNotEqual(DistanceFormatter.Format(0), _vm.DistanceText);
    }

    // ---------------------------------------------------------------- Service events

    [TestMethod]
    public void StartLocationConfirmed_ShowsAndCentersOnTheLocation()
    {
        var fix = LocationBuilder.At(40.5, -75.5);

        _tracking.RaiseStartLocationConfirmed(fix);

        _map.Received(1).ShowMyLocation(fix);
        _map.Received(1).CenterOn(fix);
    }

    [TestMethod]
    public void PositionUpdated_MovesTheMarkerWithoutRecentering()
    {
        var fix = LocationBuilder.At(40.5, -75.5);

        _tracking.RaisePositionUpdated(fix);

        _map.Received(1).ShowMyLocation(fix);
        _map.DidNotReceiveWithAnyArgs().CenterOn(default!);
        _map.DidNotReceiveWithAnyArgs().CenterAndZoomTo(default!);
    }

    [TestMethod]
    public void TrackUpdated_WithASinglePoint_ClearsTheTrack()
    {
        _session.Start(_home);

        _tracking.RaiseTrackUpdated();

        _map.Received(1).ClearTrack();
        _map.DidNotReceiveWithAnyArgs().SetTrack(default!, default!, default);
    }

    [TestMethod]
    public void TrackUpdated_WithTwoOrMorePoints_DrawsTheTrackAndUpdatesDistance()
    {
        _session.Start(_home);
        _session.Process(_home.MetersNorthOf(DistanceFormatter.MetersPerMile, accuracy: 5));

        _tracking.RaiseTrackUpdated();

        _map.Received(1).SetTrack(_session.Points, _session.ResumeIndexes, false);
        _map.DidNotReceive().ClearTrack();
        Assert.AreEqual(DistanceFormatter.Format(_session.TotalMeters), _vm.DistanceText);
        Assert.AreNotEqual(DistanceFormatter.Format(0), _vm.DistanceText);
    }

    [TestMethod]
    public void TrackUpdated_AfterAResume_DrawsTheTrackWithItsGaps()
    {
        var earlier = WalkBuilder.Create(points: [_home, _home.MetersNorthOf(100, accuracy: 5)]);
        var here = _home.MetersNorthOf(5000, accuracy: 5);
        _session.Resume(earlier, here);
        _session.Process(here.MetersNorthOf(30, accuracy: 5, secondsLater: 20));

        _tracking.RaiseTrackUpdated();

        _map.Received(1).SetTrack(
            _session.Points,
            Arg.Is<IReadOnlyList<int>>(gaps => gaps.SequenceEqual(new[] { 2 })),
            false);
    }

    [TestMethod]
    public void TrackUpdated_DrawsTheStopsOfTheWalkUnderWay()
    {
        _session.Start(_home);
        StandStill(65);
        Assert.HasCount(1, _session.Stops);

        _tracking.RaiseTrackUpdated();

        _map.Received(1).SetStops(_session.Stops);
    }

    [TestMethod]
    public void TrackUpdated_WithoutStops_ClearsTheStopMarkers()
    {
        _session.Start(_home);
        _session.Process(_home.MetersNorthOf(DistanceFormatter.MetersPerMile, accuracy: 5));

        _tracking.RaiseTrackUpdated();

        _map.Received(1).SetStops(Arg.Is<IReadOnlyList<WalkStop>>(stops => stops.Count == 0));
    }

    [TestMethod]
    public void TrackUpdated_DrawsTheUTurnsOfTheWalkUnderWay()
    {
        WalkOutAndBack();

        _tracking.RaiseTrackUpdated();

        _map.Received(1).SetUTurns(Arg.Is<IReadOnlyList<Location>>(uTurns => IsTheFarEnd(uTurns)));
    }

    [TestMethod]
    public void TrackUpdated_WithoutUTurns_ClearsTheUTurnMarkers()
    {
        _session.Start(_home);
        _session.Process(_home.MetersNorthOf(DistanceFormatter.MetersPerMile, accuracy: 5));

        _tracking.RaiseTrackUpdated();

        _map.Received(1).SetUTurns(Arg.Is<IReadOnlyList<Location>>(uTurns => uTurns.Count == 0));
    }

    [TestMethod]
    public void TrackUpdated_WhenTheWalkHasNotChanged_ReusesTheUTurns()
    {
        WalkOutAndBack();
        var shown = new List<IReadOnlyList<Location>>();
        _map.When(map => map.SetUTurns(Arg.Any<IReadOnlyList<Location>>())).Do(call => shown.Add(call.Arg<IReadOnlyList<Location>>()));

        _tracking.RaiseTrackUpdated();
        _tracking.RaiseTrackUpdated();

        Assert.HasCount(2, shown);
        Assert.AreSame(shown[0], shown[1]);
    }

    [TestMethod]
    public void TrackUpdated_WhenTheWalkHasChanged_WorksTheUTurnsOutAgain()
    {
        WalkOutAndBack();
        var shown = new List<IReadOnlyList<Location>>();
        _map.When(map => map.SetUTurns(Arg.Any<IReadOnlyList<Location>>())).Do(call => shown.Add(call.Arg<IReadOnlyList<Location>>()));

        _tracking.RaiseTrackUpdated();
        _session.Process(_home.MetersNorthOf(-4, accuracy: 5, secondsLater: 1000));
        _tracking.RaiseTrackUpdated();

        Assert.HasCount(2, shown);
        Assert.AreNotSame(shown[0], shown[1]);
    }

    // A walk straight north and straight back again, so the far end is a U-turn. Steps of 4 m are short enough that
    // the track filters do not take the turning point for a GPS glitch.
    Location[] OutAndBackPoints()
    {
        const int stepsOut = 75;
        var points = new Location[2 * stepsOut + 1];
        for (var step = 0; step < points.Length; step++)
        {
            var north = (step <= stepsOut ? step : 2 * stepsOut - step) * 4;
            points[step] = _home.MetersNorthOf(north, accuracy: 5, secondsLater: step * 4);
        }

        return points;
    }

    void WalkOutAndBack()
    {
        var points = OutAndBackPoints();
        _session.Start(points[0]);
        foreach (var point in points.Skip(1))
            _session.Process(point);
    }

    bool IsTheFarEnd(IReadOnlyList<Location> uTurns) =>
        uTurns.Count == 1 && uTurns[0].DistanceMetersTo(_home.MetersNorthOf(300)) < 10;

    // A person standing still: GPS jitter of up to 4 m either side of home, one fix a second.
    void StandStill(int seconds)
    {
        for (var second = 1; second <= seconds; second++)
        {
            var wobble = (second % 4) switch { 1 => 4, 3 => -4, _ => 0 };
            _session.Process(_home.MetersNorthOf(wobble, accuracy: 5, secondsLater: second));
        }
    }

    [TestMethod]
    public void ListeningFailed_ShowsTrackingStoppedAlert()
    {
        _tracking.RaiseListeningFailed(GeolocationError.PositionUnavailable);

        VerifyAlert(LocationErrorMessages.TrackingStopped(GeolocationError.PositionUnavailable));
    }

    // ---------------------------------------------------------------- Ticker

    [TestMethod]
    public void Tick_WhileTracking_RefreshesElapsedTime()
    {
        BeginWalk();
        Assert.AreEqual("00:00:00", _vm.ElapsedText);

        _time.Advance(TimeSpan.FromSeconds(75));
        _ticker.RaiseTick();

        Assert.AreEqual("00:01:15", _vm.ElapsedText);
    }

    [TestMethod]
    public void Tick_AfterTrackingEnds_NoLongerRefreshes()
    {
        BeginWalk();
        _time.Advance(TimeSpan.FromSeconds(10));
        _session.Stop();
        _tracking.RaiseStateChanged(TrackingState.Idle);

        _time.Advance(TimeSpan.FromSeconds(30));
        _ticker.RaiseTick();

        Assert.AreEqual("00:00:10", _vm.ElapsedText);
    }

    // ---------------------------------------------------------------- Current speed

    /// <summary>Feeds a fix through the session and raises the position event the real service raises for it.</summary>
    void ReceiveFix(Location fix)
    {
        _session.Process(fix);
        _tracking.RaisePositionUpdated(fix);
    }

    [TestMethod]
    public void PositionUpdated_WhileTracking_ShowsTheCurrentSpeed()
    {
        BeginWalk();

        ReceiveFix(_home.MetersNorthOf(10, accuracy: 5, secondsLater: 7, speed: 1.4));

        Assert.AreEqual(SpeedFormatter.Format(1.4), _vm.SpeedText);
        Assert.AreNotEqual(SpeedFormatter.NoSpeedText, _vm.SpeedText);
    }

    [TestMethod]
    public void PositionUpdated_WithoutReportedSpeed_ShowsTheSpeedWorkedOutFromTheFixes()
    {
        BeginWalk();

        ReceiveFix(_home.MetersNorthOf(10, accuracy: 5, secondsLater: 5));

        Assert.AreEqual(SpeedFormatter.Format(2), _vm.SpeedText);
    }

    [TestMethod]
    public void PositionUpdated_RaisesPropertyChangedForSpeedText()
    {
        BeginWalk();
        var changed = new List<string?>();
        _vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        ReceiveFix(_home.MetersNorthOf(10, accuracy: 5, secondsLater: 7, speed: 1.4));

        CollectionAssert.Contains(changed, nameof(MainViewModel.SpeedText));
    }

    [TestMethod]
    public void PositionUpdated_WhileStandingStill_ShowsThePlaceholder()
    {
        BeginWalk();
        ReceiveFix(_home.MetersNorthOf(10, accuracy: 5, secondsLater: 7, speed: 1.4));
        Assert.AreNotEqual(SpeedFormatter.NoSpeedText, _vm.SpeedText);

        ReceiveFix(_home.MetersNorthOf(10.5, accuracy: 5, secondsLater: 8, speed: 0));

        Assert.AreEqual(SpeedFormatter.NoSpeedText, _vm.SpeedText);
    }

    [TestMethod]
    public void Tick_WhenNoFixHasArrivedForAWhile_ShowsThePlaceholder()
    {
        BeginWalk();
        ReceiveFix(_home.MetersNorthOf(10, accuracy: 5, secondsLater: 7, speed: 1.4));
        Assert.AreNotEqual(SpeedFormatter.NoSpeedText, _vm.SpeedText);

        _time.Advance(_options.SpeedStaleAfter + TimeSpan.FromSeconds(1));
        _ticker.RaiseTick();

        Assert.AreEqual(SpeedFormatter.NoSpeedText, _vm.SpeedText);
    }

    [TestMethod]
    public void Tick_WhileFixesKeepArriving_KeepsShowingTheSpeed()
    {
        BeginWalk();
        ReceiveFix(_home.MetersNorthOf(10, accuracy: 5, secondsLater: 7, speed: 1.4));

        _time.Advance(TimeSpan.FromSeconds(1));
        _ticker.RaiseTick();

        Assert.AreEqual(SpeedFormatter.Format(1.4), _vm.SpeedText);
    }

    [TestMethod]
    public void TrackUpdated_RefreshesTheSpeedWithTheOtherStats()
    {
        BeginWalk();
        _session.Process(_home.MetersNorthOf(10, accuracy: 5, secondsLater: 7, speed: 1.4));

        _tracking.RaiseTrackUpdated();

        Assert.AreEqual(SpeedFormatter.Format(1.4), _vm.SpeedText);
    }

    [TestMethod]
    public void StateChanged_ToIdleAfterAWalk_ResetsTheSpeedButKeepsTheFinalStats()
    {
        BeginWalk();
        ReceiveFix(_home.MetersNorthOf(DistanceFormatter.MetersPerMile, accuracy: 5, secondsLater: 600, speed: 2.7));
        Assert.AreNotEqual(SpeedFormatter.NoSpeedText, _vm.SpeedText);
        _time.Advance(TimeSpan.FromMinutes(10));

        _session.Stop();
        _tracking.RaiseStateChanged(TrackingState.Idle);

        Assert.AreEqual(SpeedFormatter.NoSpeedText, _vm.SpeedText);
        Assert.AreEqual("00:10:00", _vm.ElapsedText);
        Assert.AreEqual(DistanceFormatter.Format(_session.TotalMeters), _vm.DistanceText);
    }

    [TestMethod]
    public void StateChanged_ToTracking_StartsWithThePlaceholder()
    {
        BeginWalk();

        Assert.AreEqual(SpeedFormatter.NoSpeedText, _vm.SpeedText);
    }

    // ---------------------------------------------------------------- Whole-number speed (compass display)

    [TestMethod]
    public void PositionUpdated_WhileTracking_ShowsTheWholeSpeed()
    {
        BeginWalk();

        // 1.4 m/s is 3.1 mph.
        ReceiveFix(_home.MetersNorthOf(10, accuracy: 5, secondsLater: 7, speed: 1.4));

        Assert.AreEqual("3", _vm.WholeSpeedText);
        Assert.AreEqual(SpeedFormatter.FormatWholeOrEmpty(1.4), _vm.WholeSpeedText);
    }

    [TestMethod]
    public void PositionUpdated_WithoutReportedSpeed_ShowsTheWholeSpeedWorkedOutFromTheFixes()
    {
        BeginWalk();

        // 10 m in 5 s is 2 m/s, which is 4.5 mph.
        ReceiveFix(_home.MetersNorthOf(10, accuracy: 5, secondsLater: 5));

        Assert.AreEqual("4", _vm.WholeSpeedText);
    }

    [TestMethod]
    public void PositionUpdated_RaisesPropertyChangedForWholeSpeedText()
    {
        BeginWalk();
        var changed = new List<string?>();
        _vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        ReceiveFix(_home.MetersNorthOf(10, accuracy: 5, secondsLater: 7, speed: 1.4));

        CollectionAssert.Contains(changed, nameof(MainViewModel.WholeSpeedText));
    }

    [TestMethod]
    public void PositionUpdated_WhileStandingStill_HidesTheWholeSpeed()
    {
        BeginWalk();
        ReceiveFix(_home.MetersNorthOf(10, accuracy: 5, secondsLater: 7, speed: 1.4));
        Assert.AreEqual("3", _vm.WholeSpeedText);

        ReceiveFix(_home.MetersNorthOf(10.5, accuracy: 5, secondsLater: 8, speed: 0));

        Assert.AreEqual(string.Empty, _vm.WholeSpeedText);
    }

    [TestMethod]
    public void Tick_WhenNoFixHasArrivedForAWhile_HidesTheWholeSpeed()
    {
        BeginWalk();
        ReceiveFix(_home.MetersNorthOf(10, accuracy: 5, secondsLater: 7, speed: 1.4));
        Assert.AreEqual("3", _vm.WholeSpeedText);

        _time.Advance(_options.SpeedStaleAfter + TimeSpan.FromSeconds(1));
        _ticker.RaiseTick();

        Assert.AreEqual(string.Empty, _vm.WholeSpeedText);
    }

    [TestMethod]
    public void Tick_WhileFixesKeepArriving_KeepsShowingTheWholeSpeed()
    {
        BeginWalk();
        ReceiveFix(_home.MetersNorthOf(10, accuracy: 5, secondsLater: 7, speed: 1.4));

        _time.Advance(TimeSpan.FromSeconds(1));
        _ticker.RaiseTick();

        Assert.AreEqual("3", _vm.WholeSpeedText);
    }

    [TestMethod]
    public void StateChanged_ToIdleAfterAWalk_ClearsTheWholeSpeed()
    {
        BeginWalk();
        ReceiveFix(_home.MetersNorthOf(DistanceFormatter.MetersPerMile, accuracy: 5, secondsLater: 600, speed: 2.7));
        Assert.AreNotEqual(string.Empty, _vm.WholeSpeedText);
        _time.Advance(TimeSpan.FromMinutes(10));

        _session.Stop();
        _tracking.RaiseStateChanged(TrackingState.Idle);

        Assert.AreEqual(string.Empty, _vm.WholeSpeedText);
    }

    [TestMethod]
    public void StateChanged_ToTracking_StartsWithNoWholeSpeed()
    {
        Assert.AreEqual(string.Empty, _vm.WholeSpeedText);

        BeginWalk();

        Assert.AreEqual(string.Empty, _vm.WholeSpeedText);
    }

    // ---------------------------------------------------------------- Elevation

    /// <summary>
    /// Starts a walk and walks north in 10 m steps, one accepted fix per altitude (the first is the start fix),
    /// then raises the track update the real service raises.
    /// </summary>
    void WalkWithAltitudes(params double?[] altitudes)
    {
        var start = LocationBuilder.At(40.0, -75.0, accuracy: 5, altitude: altitudes[0]);
        BeginWalk(start);

        for (var i = 1; i < altitudes.Length; i++)
            _session.Process(start.MetersNorthOf(i * 10, accuracy: 5, secondsLater: i * 5, altitude: altitudes[i]));

        _tracking.RaiseTrackUpdated();
    }

    [TestMethod]
    public void Constructor_HasNoElevation()
    {
        Assert.IsFalse(_vm.HasElevationData);
        Assert.AreSame(ElevationProfile.Empty, _vm.Elevation);
        Assert.AreEqual(ElevationTrend.None, _vm.ElevationTrend);
        Assert.IsFalse(_vm.IsCompassElevationVisible);
        Assert.IsTrue(_vm.IsElevationCurrentLabelVisible);
        Assert.AreEqual(ElevationFormatter.NoElevationText, _vm.MinElevationText);
        Assert.AreEqual(ElevationFormatter.NoElevationText, _vm.MaxElevationText);
        Assert.AreEqual(ElevationFormatter.NoElevationText, _vm.CurrentElevationText);
    }

    [TestMethod]
    public void StateChanged_ToTracking_HasNoElevationYet()
    {
        BeginWalk(LocationBuilder.At(40.0, -75.0, accuracy: 5, altitude: 100));

        Assert.IsFalse(_vm.HasElevationData);
        Assert.AreEqual(ElevationFormatter.NoElevationText, _vm.CurrentElevationText);
    }

    [TestMethod]
    public void TrackUpdated_WithAltitudes_ShowsTheProfileAndItsRangeInFeet()
    {
        // 100 m is 328.084 ft.
        WalkWithAltitudes(100, 100, 100);

        Assert.IsTrue(_vm.HasElevationData);
        Assert.AreEqual(3, _vm.Elevation.Samples.Count);
        Assert.AreEqual("328 ft", _vm.MinElevationText);
        Assert.AreEqual("328 ft", _vm.MaxElevationText);
        Assert.AreEqual("328 ft", _vm.CurrentElevationText);
    }

    [TestMethod]
    public void TrackUpdated_WithAClimb_ShowsTheLowestAndHighestSmoothedElevation()
    {
        WalkWithAltitudes(100, 110, 120, 130, 140, 150, 160, 170, 180, 190);

        var profile = ElevationProfile.From(_session.Points);
        Assert.AreEqual(ElevationFormatter.Format(profile.MinMeters), _vm.MinElevationText);
        Assert.AreEqual(ElevationFormatter.Format(profile.MaxMeters), _vm.MaxElevationText);
        Assert.AreNotEqual(_vm.MinElevationText, _vm.MaxElevationText);
    }

    [TestMethod]
    public void TrackUpdated_CurrentElevationFollowsTheLatestPoint()
    {
        // Up to 100 m and back down again: the walk ends well below its high point.
        WalkWithAltitudes(0, 20, 40, 60, 80, 100, 80, 60, 40, 20, 0);

        var profile = ElevationProfile.From(_session.Points);
        Assert.AreEqual(ElevationFormatter.Format(profile.Samples[^1].ElevationMeters), _vm.CurrentElevationText);
        Assert.AreNotEqual(_vm.MaxElevationText, _vm.CurrentElevationText);
    }

    [TestMethod]
    public void TrackUpdated_AfterAResume_ElevationDoesNotCountTheGapDistance()
    {
        var earlier = WalkBuilder.Create(points:
        [
            _home.MetersNorthOf(0, accuracy: 5, altitude: 100),
            _home.MetersNorthOf(10, accuracy: 5, altitude: 105),
        ]);
        var resumedAt = _home.MetersNorthOf(5000, accuracy: 5, altitude: 130);
        _session.Resume(earlier, resumedAt);
        _session.Process(resumedAt.MetersNorthOf(10, accuracy: 5, secondsLater: 5, altitude: 135));

        _tracking.RaiseTrackUpdated();

        Assert.IsTrue(_vm.HasElevationData);
        Assert.HasCount(4, _vm.Elevation.Samples);
        Assert.AreEqual(20, _vm.Elevation.TotalDistanceMeters, 0.5);
    }

    [TestMethod]
    public void TrackUpdated_WithoutAltitudes_KeepsThePlaceholders()
    {
        WalkWithAltitudes(null, null, null);

        Assert.IsFalse(_vm.HasElevationData);
        Assert.AreSame(ElevationProfile.Empty, _vm.Elevation);
        Assert.AreEqual(ElevationFormatter.NoElevationText, _vm.MinElevationText);
        Assert.AreEqual(ElevationFormatter.NoElevationText, _vm.MaxElevationText);
        Assert.AreEqual(ElevationFormatter.NoElevationText, _vm.CurrentElevationText);
    }

    [TestMethod]
    public void TrackUpdated_WithASingleAltitude_KeepsThePlaceholders()
    {
        WalkWithAltitudes(100, null, null);

        Assert.IsFalse(_vm.HasElevationData);
        Assert.AreEqual(ElevationFormatter.NoElevationText, _vm.CurrentElevationText);
    }

    [TestMethod]
    public void TrackUpdated_RaisesPropertyChangedForTheElevation()
    {
        BeginWalk(LocationBuilder.At(40.0, -75.0, accuracy: 5, altitude: 100));
        var changed = new List<string?>();
        _vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        _session.Process(_session.Points[0].MetersNorthOf(10, accuracy: 5, secondsLater: 5, altitude: 100));
        _tracking.RaiseTrackUpdated();

        CollectionAssert.Contains(changed, nameof(MainViewModel.Elevation));
        CollectionAssert.Contains(changed, nameof(MainViewModel.HasElevationData));
        CollectionAssert.Contains(changed, nameof(MainViewModel.ElevationTrend));
        CollectionAssert.Contains(changed, nameof(MainViewModel.IsCompassElevationVisible));
        CollectionAssert.Contains(changed, nameof(MainViewModel.MinElevationText));
        CollectionAssert.Contains(changed, nameof(MainViewModel.MaxElevationText));
        CollectionAssert.Contains(changed, nameof(MainViewModel.CurrentElevationText));
    }

    [TestMethod]
    public void TrackUpdated_ExtendsTheProfileAsTheWalkGrows()
    {
        WalkWithAltitudes(100, 100, 100);
        var before = _vm.Elevation;

        _session.Process(_session.Points[0].MetersNorthOf(30, accuracy: 5, secondsLater: 15, altitude: 100));
        _tracking.RaiseTrackUpdated();

        Assert.AreEqual(3, before.Samples.Count);
        Assert.AreEqual(4, _vm.Elevation.Samples.Count);
        Assert.IsGreaterThan(before.TotalDistanceMeters, _vm.Elevation.TotalDistanceMeters);
    }

    [TestMethod]
    public void StateChanged_ToIdleAfterAWalk_KeepsTheFinalElevation()
    {
        WalkWithAltitudes(100, 100, 100);

        _session.Stop();
        _tracking.RaiseStateChanged(TrackingState.Idle);

        Assert.IsTrue(_vm.HasElevationData);
        Assert.AreEqual("328 ft", _vm.CurrentElevationText);
    }

    [TestMethod]
    public void StateChanged_ToLocating_ClearsTheElevationOfThePreviousWalk()
    {
        WalkWithAltitudes(100, 100, 100);
        _session.Stop();
        _tracking.RaiseStateChanged(TrackingState.Idle);

        _tracking.RaiseStateChanged(TrackingState.Locating);

        Assert.IsFalse(_vm.HasElevationData);
        Assert.AreSame(ElevationProfile.Empty, _vm.Elevation);
        Assert.AreEqual(ElevationFormatter.NoElevationText, _vm.MinElevationText);
        Assert.AreEqual(ElevationFormatter.NoElevationText, _vm.MaxElevationText);
        Assert.AreEqual(ElevationFormatter.NoElevationText, _vm.CurrentElevationText);
    }

    [TestMethod]
    public void Constructor_WhileAlreadyTrackingWithAltitudes_ShowsTheElevationFromTheSession()
    {
        var start = LocationBuilder.At(40.0, -75.0, accuracy: 5, altitude: 100);
        _session.Start(start);
        _session.Process(start.MetersNorthOf(10, accuracy: 5, secondsLater: 5, altitude: 100));
        _tracking.State = TrackingState.Tracking;

        using var vm = CreateViewModel();

        Assert.IsTrue(vm.HasElevationData);
        Assert.AreEqual("328 ft", vm.CurrentElevationText);
    }

    [TestMethod]
    public void TrackUpdated_ExposesRecentElevationTrend()
    {
        WalkWithAltitudes(100, 102, 104, 106, 108, 110);
        Assert.AreEqual(ElevationTrend.Up, _vm.ElevationTrend);

        _session.Stop();
        WalkWithAltitudes(110, 108, 106, 104, 102, 100);
        Assert.AreEqual(ElevationTrend.Down, _vm.ElevationTrend);

        _session.Stop();
        WalkWithAltitudes(100, 100, 100, 100, 100, 100);
        Assert.AreEqual(ElevationTrend.Steady, _vm.ElevationTrend);
    }

    [TestMethod]
    public void ToggleOrientation_WhileTrackingWithElevation_ShowsCompassElevationAndHidesSmallCurrentLabel()
    {
        WalkWithAltitudes(100, 102, 104, 106, 108, 110);

        Assert.IsFalse(_vm.IsCompassElevationVisible);
        Assert.IsTrue(_vm.IsElevationCurrentLabelVisible);

        var changed = new List<string?>();
        _vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        _vm.ToggleOrientationCommand.Execute(null);

        Assert.IsTrue(_vm.IsCompassElevationVisible);
        Assert.IsFalse(_vm.IsElevationCurrentLabelVisible);
        CollectionAssert.Contains(changed, nameof(MainViewModel.IsCompassElevationVisible));
        CollectionAssert.Contains(changed, nameof(MainViewModel.IsElevationCurrentLabelVisible));

        _vm.ToggleOrientationCommand.Execute(null);

        Assert.IsFalse(_vm.IsCompassElevationVisible);
        Assert.IsTrue(_vm.IsElevationCurrentLabelVisible);
    }

    [TestMethod]
    public void ToggleOrientation_WithoutElevationData_ShowsCompassElevationOnlyOnceDataArrives()
    {
        var start = LocationBuilder.At(40.0, -75.0, accuracy: 5, altitude: 100);
        BeginWalk(start);

        _vm.ToggleOrientationCommand.Execute(null);

        Assert.IsTrue(_vm.IsCompassOverlayVisible);
        Assert.IsFalse(_vm.IsCompassElevationVisible);
        Assert.IsFalse(_vm.IsElevationCurrentLabelVisible);

        _session.Process(start.MetersNorthOf(10, accuracy: 5, secondsLater: 5, altitude: 100));
        _tracking.RaiseTrackUpdated();

        Assert.IsTrue(_vm.IsCompassElevationVisible);
        Assert.AreEqual(ElevationTrend.Steady, _vm.ElevationTrend);
    }

    [TestMethod]
    public void StateChanged_ToIdleFromCompassMode_HidesCompassElevationAndRestoresSmallCurrentLabel()
    {
        WalkWithAltitudes(100, 102, 104, 106, 108, 110);
        _vm.ToggleOrientationCommand.Execute(null);
        Assert.IsTrue(_vm.IsCompassElevationVisible);

        _session.Stop();
        _tracking.RaiseStateChanged(TrackingState.Idle);

        Assert.IsFalse(_vm.IsCompassElevationVisible);
        Assert.IsTrue(_vm.IsElevationCurrentLabelVisible);
    }

    // ---------------------------------------------------------------- OnUnloaded

    [TestMethod]
    public void OnUnloaded_WhileTracking_StopsTheWalk()
    {
        _tracking.State = TrackingState.Tracking;

        _vm.OnUnloaded();

        Assert.AreEqual(1, _tracking.StopCalls);
    }

    [TestMethod]
    [DataRow(TrackingState.Idle)]
    [DataRow(TrackingState.Locating)]
    public void OnUnloaded_WhenNotTracking_DoesNotStop(TrackingState state)
    {
        _tracking.State = state;

        _vm.OnUnloaded();

        Assert.AreEqual(0, _tracking.StopCalls);
    }

    // ---------------------------------------------------------------- Showing a saved walk

    static WalkSummary SavedWalk(double distanceMeters = DistanceFormatter.MetersPerMile) =>
        WalkBuilder.Create(distanceMeters: distanceMeters);

    [TestMethod]
    public void Constructor_IsNotViewingAWalk()
    {
        Assert.IsNull(_vm.WalkDetail);
        Assert.IsFalse(_vm.IsViewingWalk);
        Assert.IsTrue(_vm.IsLivePanelVisible);
        Assert.IsTrue(_vm.CanShowWalk);
    }

    [TestMethod]
    public void ShowWalk_ShowsTheSummaryInPlaceOfTheLivePanel()
    {
        var walk = SavedWalk();

        _vm.ShowWalk(walk);

        Assert.AreEqual(WalkDetailSummary.From(walk), _vm.WalkDetail);
        Assert.IsTrue(_vm.IsViewingWalk);
        Assert.IsFalse(_vm.IsLivePanelVisible);
    }

    [TestMethod]
    public void ShowWalk_DrawsTheTrackThenZoomsToFitIt()
    {
        var walk = SavedWalk();

        _vm.ShowWalk(walk);

        Received.InOrder(() =>
        {
            _map.SetTrack(walk.Points, walk.ResumeIndexes, true);
            _map.ZoomToFit(walk.Points);
        });
    }

    [TestMethod]
    public void MarkerTapped_ShowsElapsedTimeDistanceAndStopDuration()
    {
        var start = LocationBuilder.At(timestamp: WalkBuilder.StartedAt);
        var stopPoint = start.MetersNorthOf(100, secondsLater: 60);
        var end = stopPoint.MetersNorthOf(100, secondsLater: 120);
        var walk = WalkBuilder.Create(points: [start, stopPoint, end]);
        var stopDuration = TimeSpan.FromSeconds(90);
        _vm.ShowWalk(walk);

        _map.MarkerTapped += Raise.Event<EventHandler<MapMarker>>(
            _map,
            new MapMarker(MapMarkerKind.Stop, stopPoint, stopPoint.Timestamp, stopDuration));

        Assert.IsTrue(_vm.IsMapPointVisible);
        Assert.AreEqual("Stop", _vm.SelectedMapPoint!.Title);
        Assert.AreEqual("00:01:00", _vm.SelectedMapPoint.ElapsedText);
        Assert.AreEqual(DistanceFormatter.Format(start.DistanceMetersTo(stopPoint)), _vm.SelectedMapPoint.DistanceText);
        Assert.AreEqual("00:01:30", _vm.SelectedMapPoint.StopDurationText);
        Assert.AreSame(stopPoint, _vm.SelectedMapPoint.Location);
    }

    /// <summary>Raises the map event for a tap on a stop marker at <paramref name="point"/>.</summary>
    void TapMarkerAt(Location point) =>
        _map.MarkerTapped += Raise.Event<EventHandler<MapMarker>>(
            _map,
            new MapMarker(MapMarkerKind.Stop, point, point.Timestamp, TimeSpan.FromSeconds(30)));

    /// <summary>
    /// Three stretches of walking, each two points 100 m apart, with 5 km gaps between them (the walk was resumed at
    /// the first point of the second and third stretch).
    /// </summary>
    static WalkSummary WalkResumedTwice()
    {
        var first = LocationBuilder.At(timestamp: WalkBuilder.StartedAt);
        var second = first.MetersNorthOf(100, secondsLater: 60);
        var third = second.MetersNorthOf(5000, secondsLater: 3600);
        var fourth = third.MetersNorthOf(100, secondsLater: 60);
        var fifth = fourth.MetersNorthOf(5000, secondsLater: 3600);
        var sixth = fifth.MetersNorthOf(100, secondsLater: 60);

        return WalkBuilder.Create(points: [first, second, third, fourth, fifth, sixth], resumeIndexes: [2, 4]);
    }

    [TestMethod]
    public void MarkerTapped_ResumedWalk_DoesNotCountTheGapInTheDistance()
    {
        var walk = WalkResumedTwice();
        _vm.ShowWalk(walk);

        TapMarkerAt(walk.Points[3]);

        var walked = walk.Points[0].DistanceMetersTo(walk.Points[1]) + walk.Points[2].DistanceMetersTo(walk.Points[3]);
        Assert.AreEqual(DistanceFormatter.Format(walked), _vm.SelectedMapPoint!.DistanceText);
    }

    [TestMethod]
    public void MarkerTapped_WalkResumedSeveralTimes_DoesNotCountAnyOfTheGaps()
    {
        var walk = WalkResumedTwice();
        _vm.ShowWalk(walk);

        TapMarkerAt(walk.Points[5]);

        var walked = walk.Points[0].DistanceMetersTo(walk.Points[1])
            + walk.Points[2].DistanceMetersTo(walk.Points[3])
            + walk.Points[4].DistanceMetersTo(walk.Points[5]);
        Assert.AreEqual(DistanceFormatter.Format(walked), _vm.SelectedMapPoint!.DistanceText);
    }

    [TestMethod]
    public void MarkerTapped_AtThePointWhereAWalkWasResumed_HasWalkedOnlyTheDistanceBeforeTheGap()
    {
        var walk = WalkResumedTwice();
        _vm.ShowWalk(walk);

        TapMarkerAt(walk.Points[4]);

        var walked = walk.Points[0].DistanceMetersTo(walk.Points[1]) + walk.Points[2].DistanceMetersTo(walk.Points[3]);
        Assert.AreEqual(DistanceFormatter.Format(walked), _vm.SelectedMapPoint!.DistanceText);
    }

    [TestMethod]
    public void MarkerTapped_ResumedWalk_BeforeTheGap_IsNotAffectedByIt()
    {
        var walk = WalkResumedTwice();
        _vm.ShowWalk(walk);

        TapMarkerAt(walk.Points[1]);

        Assert.AreEqual(
            DistanceFormatter.Format(walk.Points[0].DistanceMetersTo(walk.Points[1])),
            _vm.SelectedMapPoint!.DistanceText);
    }

    [TestMethod]
    public void MarkerTapped_WhileAResumedWalkIsBeingRecorded_DoesNotCountTheGapInTheDistance()
    {
        var earlier = WalkBuilder.Create(points: [_home, _home.MetersNorthOf(100, accuracy: 5)]);
        var resumedAt = _home.MetersNorthOf(5000, accuracy: 5);
        var latest = resumedAt.MetersNorthOf(30, accuracy: 5, secondsLater: 20);
        _session.Resume(earlier, resumedAt);
        _tracking.RaiseStateChanged(TrackingState.Tracking);
        _session.Process(latest);

        TapMarkerAt(latest);

        var walked = earlier.Points[0].DistanceMetersTo(earlier.Points[1]) + resumedAt.DistanceMetersTo(latest);
        Assert.AreEqual(DistanceFormatter.Format(walked), _vm.SelectedMapPoint!.DistanceText);
    }

    // WalkResumedTwice has a point a minute into each stretch of walking, and an hour passing in each gap.
    [TestMethod]
    [DataRow(1, "00:01:00")]
    [DataRow(2, "00:01:00")]
    [DataRow(3, "00:02:00")]
    [DataRow(4, "00:02:00")]
    [DataRow(5, "00:03:00")]
    public void MarkerTapped_ResumedWalk_OnlyCountsTheTimeTheWalkWasRunning(int pointIndex, string expected)
    {
        var walk = WalkResumedTwice();
        _vm.ShowWalk(walk);

        TapMarkerAt(walk.Points[pointIndex]);

        Assert.AreEqual(expected, _vm.SelectedMapPoint!.ElapsedText);
    }

    [TestMethod]
    public void MarkerTapped_WhileAResumedWalkIsBeingRecorded_OnlyCountsTheTimeTheWalkWasRunning()
    {
        var first = LocationBuilder.At(accuracy: 5, timestamp: WalkBuilder.StartedAt);
        var second = first.MetersNorthOf(100, accuracy: 5, secondsLater: 60);
        var earlier = WalkBuilder.Create(points: [first, second]);
        var resumedAt = second.MetersNorthOf(5000, accuracy: 5, secondsLater: 3600);
        var latest = resumedAt.MetersNorthOf(30, accuracy: 5, secondsLater: 20);
        _session.Resume(earlier, resumedAt);
        _tracking.RaiseStateChanged(TrackingState.Tracking);
        _session.Process(latest);

        TapMarkerAt(latest);

        Assert.AreEqual("00:01:20", _vm.SelectedMapPoint!.ElapsedText);
    }

    [TestMethod]
    public void MarkerTapped_ResumedWalk_AtAnEarlyTimeStillStartsAtZero()
    {
        var walk = WalkResumedTwice();
        _vm.ShowWalk(walk);
        var beforeTheWalk = LocationBuilder.At(
            walk.Points[0].Latitude,
            walk.Points[0].Longitude,
            timestamp: walk.StartedAt.AddMinutes(-5));

        TapMarkerAt(beforeTheWalk);

        Assert.AreEqual("00:00:00", _vm.SelectedMapPoint!.ElapsedText);
    }

    [TestMethod]
    public void CloseWalk_HidesSelectedMarkerDetails()
    {
        var walk = SavedWalk();
        _vm.ShowWalk(walk);
        var stopPoint = walk.Points[0];

        _map.MarkerTapped += Raise.Event<EventHandler<MapMarker>>(
            _map,
            new MapMarker(MapMarkerKind.Stop, stopPoint, stopPoint.Timestamp, TimeSpan.FromMinutes(1)));
        Assert.IsTrue(_vm.IsMapPointVisible);

        _vm.CloseWalkCommand.Execute(null);

        Assert.IsFalse(_vm.IsMapPointVisible);
        Assert.IsNull(_vm.SelectedMapPoint);
    }

    [TestMethod]
    public void MapTapped_HidesSelectedMarkerDetails()
    {
        var walk = SavedWalk();
        _vm.ShowWalk(walk);
        var stopPoint = walk.Points[0];

        _map.MarkerTapped += Raise.Event<EventHandler<MapMarker>>(
            _map,
            new MapMarker(MapMarkerKind.Stop, stopPoint, stopPoint.Timestamp, TimeSpan.FromMinutes(1)));
        Assert.IsTrue(_vm.IsMapPointVisible);

        _map.MapTapped += Raise.Event();

        Assert.IsFalse(_vm.IsMapPointVisible);
        Assert.IsNull(_vm.SelectedMapPoint);
    }

    [TestMethod]
    public void MapTapped_WithoutSelectedMarker_ChangesNothing()
    {
        _vm.ShowWalk(SavedWalk());

        _map.MapTapped += Raise.Event();

        Assert.IsFalse(_vm.IsMapPointVisible);
        Assert.IsNull(_vm.SelectedMapPoint);
    }

    [TestMethod]
    public void ShowWalk_ShowsItsStopsAfterTheTrack()
    {
        var startedAt = WalkBuilder.StartedAt.AddMinutes(2);
        var stop = new WalkStop(LocationBuilder.At(40.0005, -75.0, timestamp: startedAt), startedAt, TimeSpan.FromSeconds(90));
        var walk = WalkBuilder.Create(stops: [stop]);

        _vm.ShowWalk(walk);

        Received.InOrder(() =>
        {
            _map.SetTrack(walk.Points, walk.ResumeIndexes, true);
            _map.SetStops(walk.Stops);
        });
    }

    [TestMethod]
    public void ShowWalk_WalkWithoutStops_ClearsTheStopsOfThePreviousWalk()
    {
        var walk = SavedWalk();

        _vm.ShowWalk(walk);

        _map.Received(1).SetStops(Arg.Is<IReadOnlyList<WalkStop>>(stops => stops.Count == 0));
    }

    [TestMethod]
    public void ShowWalk_ShowsItsUTurnsAfterTheStops()
    {
        var walk = WalkBuilder.Create(points: OutAndBackPoints());

        _vm.ShowWalk(walk);

        Received.InOrder(() =>
        {
            _map.SetStops(walk.Stops);
            _map.SetUTurns(Arg.Is<IReadOnlyList<Location>>(uTurns => IsTheFarEnd(uTurns)));
            _map.ZoomToFit(walk.Points);
        });
    }

    [TestMethod]
    public void ShowWalk_WalkWithoutUTurns_ClearsTheUTurnsOfThePreviousWalk()
    {
        var walk = SavedWalk();

        _vm.ShowWalk(walk);

        _map.Received(1).SetUTurns(Arg.Is<IReadOnlyList<Location>>(uTurns => uTurns.Count == 0));
    }

    [TestMethod]
    public void ShowWalk_UTurnAtAStop_LeavesItToTheStopMarker()
    {
        var farEnd = OutAndBackPoints()[75];
        var stop = new WalkStop(farEnd, farEnd.Timestamp, TimeSpan.FromSeconds(90));
        var walk = WalkBuilder.Create(points: OutAndBackPoints(), stops: [stop]);

        _vm.ShowWalk(walk);

        _map.Received(1).SetUTurns(Arg.Is<IReadOnlyList<Location>>(uTurns => uTurns.Count == 0));
    }

    [TestMethod]
    public void ShowWalk_WalkWithoutPoints_StillShowsTheSummaryAndLeavesTheMapToHandleIt()
    {
        var walk = WalkBuilder.Create(points: []);

        _vm.ShowWalk(walk);

        Assert.IsTrue(_vm.IsViewingWalk);
        _map.Received(1).SetTrack(walk.Points, walk.ResumeIndexes, true);
        _map.Received(1).ZoomToFit(walk.Points);
    }

    [TestMethod]
    public void ShowWalk_WhileAWalkIsAlreadyShown_ReplacesIt()
    {
        var first = SavedWalk(1000);
        var second = SavedWalk(2000);
        _vm.ShowWalk(first);

        _vm.ShowWalk(second);

        Assert.AreEqual(WalkDetailSummary.From(second), _vm.WalkDetail);
        _map.Received(1).SetTrack(second.Points, second.ResumeIndexes, true);
        _map.Received(1).ZoomToFit(second.Points);
    }

    [TestMethod]
    public void ShowWalk_ResumedWalk_DrawsItsGaps()
    {
        var walk = WalkBuilder.Create(
            points:
            [
                LocationBuilder.At(40.0, -75.0),
                LocationBuilder.At(40.001, -75.0),
                LocationBuilder.At(40.1, -75.0),
                LocationBuilder.At(40.101, -75.0),
            ],
            resumeIndexes: [2]);

        _vm.ShowWalk(walk);

        _map.Received(1).SetTrack(
            walk.Points,
            Arg.Is<IReadOnlyList<int>>(gaps => gaps.SequenceEqual(new[] { 2 })),
            true);
    }

    [TestMethod]
    [DataRow(TrackingState.Locating)]
    [DataRow(TrackingState.Tracking)]
    public void ShowWalk_WhileAWalkIsBeingRecorded_IsIgnored(TrackingState state)
    {
        _tracking.RaiseStateChanged(state);
        _map.ClearReceivedCalls();

        _vm.ShowWalk(SavedWalk());

        Assert.IsNull(_vm.WalkDetail);
        Assert.IsFalse(_vm.IsViewingWalk);
        Assert.IsEmpty(_map.ReceivedCalls());
    }

    [TestMethod]
    public void ShowWalk_WalkWithAltitudes_ShowsItsElevationProfile()
    {
        var origin = LocationBuilder.At(40.0, -75.0, accuracy: 5, altitude: 100);
        var walk = WalkBuilder.Create(points:
        [
            origin,
            origin.MetersNorthOf(10, accuracy: 5, altitude: 100),
            origin.MetersNorthOf(20, accuracy: 5, altitude: 100),
        ]);

        _vm.ShowWalk(walk);

        Assert.IsNotNull(_vm.WalkDetail);
        Assert.IsTrue(_vm.WalkDetail.HasElevation);
        Assert.AreEqual("328 ft", _vm.WalkDetail.MinElevationText);
        Assert.AreEqual("328 ft", _vm.WalkDetail.MaxElevationText);
    }

    [TestMethod]
    public void ShowWalk_WalkWithoutAltitudes_HasNoElevationToShow()
    {
        _vm.ShowWalk(SavedWalk());

        Assert.IsNotNull(_vm.WalkDetail);
        Assert.IsFalse(_vm.WalkDetail.HasElevation);
    }

    [TestMethod]
    public async Task CommitWalkName_SavesTrimmedNameWithoutANamePopup()
    {
        var walk = WalkBuilder.Create() with { Name = "Old name" };
        var naming = Substitute.For<IWalkNamedSource>();
        naming.RenameAsync(walk.Id, "New name", Arg.Any<CancellationToken>()).Returns(true);
        using var vm = new MainViewModel(_tracking, _permissions, _dialogs, _map, _ticker, _saved, naming);
        vm.ShowWalk(walk);
        vm.BeginRenameWalkCommand.Execute(null);
        vm.WalkNameDraft = "  New name  ";

        await vm.CommitWalkNameCommand.ExecuteAsync(null);

        _ = naming.Received(1).RenameAsync(walk.Id, "New name", Arg.Any<CancellationToken>());
        Assert.IsFalse(vm.IsEditingWalkName);
        _ = _dialogs.DidNotReceiveWithAnyArgs().ShowAlertAsync(default!, default!, default!);
    }

    [TestMethod]
    public async Task CommitWalkName_Whitespace_RestoresTitleAndShowsValidation()
    {
        var walk = WalkBuilder.Create() with { Name = "Old name" };
        var naming = Substitute.For<IWalkNamedSource>();
        using var vm = new MainViewModel(_tracking, _permissions, _dialogs, _map, _ticker, _saved, naming);
        vm.ShowWalk(walk);
        vm.BeginRenameWalkCommand.Execute(null);
        vm.WalkNameDraft = "   ";

        await vm.CommitWalkNameCommand.ExecuteAsync(null);

        _ = naming.DidNotReceiveWithAnyArgs().RenameAsync(default, default!, default);
        Assert.AreEqual("Old name", vm.WalkDetail?.TitleText);
        Assert.IsFalse(vm.IsEditingWalkName);
        VerifyAlert(HistoryMessages.NameRequired);
    }

    [TestMethod]
    public async Task CommitWalkName_SaveFails_KeepsTheDisplayedNameAndShowsAlert()
    {
        var walk = WalkBuilder.Create() with { Name = "Old name" };
        var naming = Substitute.For<IWalkNamedSource>();
        naming.RenameAsync(walk.Id, "New name", Arg.Any<CancellationToken>()).Returns(false);
        using var vm = new MainViewModel(_tracking, _permissions, _dialogs, _map, _ticker, _saved, naming);
        vm.ShowWalk(walk);
        vm.BeginRenameWalkCommand.Execute(null);
        vm.WalkNameDraft = "New name";

        await vm.CommitWalkNameCommand.ExecuteAsync(null);

        Assert.AreEqual("Old name", vm.WalkDetail?.TitleText);
        VerifyAlert(HistoryMessages.RenameFailed);
    }

    [TestMethod]
    public void ShowWalk_NullWalk_Throws() =>
        Assert.Throws<ArgumentNullException>(() => _vm.ShowWalk(null!));

    [TestMethod]
    public void ShowWalk_RaisesPropertyChangedForTheViewState()
    {
        var changed = new List<string?>();
        _vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        _vm.ShowWalk(SavedWalk());

        CollectionAssert.Contains(changed, nameof(MainViewModel.WalkDetail));
        CollectionAssert.Contains(changed, nameof(MainViewModel.IsViewingWalk));
        CollectionAssert.Contains(changed, nameof(MainViewModel.IsLivePanelVisible));
    }

    [TestMethod]
    [DataRow(TrackingState.Idle, true)]
    [DataRow(TrackingState.Locating, false)]
    [DataRow(TrackingState.Tracking, false)]
    public void CanShowWalk_FollowsTheTrackingState(TrackingState state, bool expected)
    {
        _tracking.RaiseStateChanged(state);

        Assert.AreEqual(expected, _vm.CanShowWalk);
    }

    [TestMethod]
    public void CanShowWalk_RaisesPropertyChangedWhenTheStateChanges()
    {
        var changed = new List<string?>();
        _vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        _tracking.RaiseStateChanged(TrackingState.Locating);

        CollectionAssert.Contains(changed, nameof(MainViewModel.CanShowWalk));
    }

    // ---------------------------------------------------------------- Resuming a saved walk

    [TestMethod]
    public async Task ResumeWalk_ResumesTheWalkOnShowInsteadOfStartingANewOne()
    {
        await InitializeAsync();
        var walk = SavedWalk();
        _vm.ShowWalk(walk);

        await _vm.ResumeWalkCommand.ExecuteAsync(null);

        Assert.AreEqual(1, _tracking.ResumeCalls);
        Assert.AreSame(walk, _tracking.ResumedWalk);
        Assert.AreEqual(0, _tracking.StartCalls);
        VerifyNoAlert();
    }

    [TestMethod]
    public async Task ResumeWalk_RequestsNotificationPermissionBeforeResuming()
    {
        await InitializeAsync();
        _vm.ShowWalk(SavedWalk());

        await _vm.ResumeWalkCommand.ExecuteAsync(null);

        _ = _permissions.Received(1).RequestNotificationsAsync();
    }

    [TestMethod]
    public async Task ResumeWalk_NotificationPermissionDenied_ShowsExplanationAndStillResumes()
    {
        await InitializeAsync();
        _permissions.RequestNotificationsAsync().Returns(false);
        _vm.ShowWalk(SavedWalk());

        await _vm.ResumeWalkCommand.ExecuteAsync(null);

        VerifyAlert(NotificationMessages.PermissionDenied);
        Assert.AreEqual(1, _tracking.ResumeCalls);
    }

    [TestMethod]
    public async Task ResumeWalk_WhileLocating_LeavesTheTrackOfTheWalkOnTheMap()
    {
        await InitializeAsync();
        var walk = SavedWalk();
        _vm.ShowWalk(walk);
        _tracking.OnResume = _ => _tracking.RaiseStateChanged(TrackingState.Locating);
        _map.ClearReceivedCalls();

        await _vm.ResumeWalkCommand.ExecuteAsync(null);

        Assert.IsNull(_vm.WalkDetail);
        Assert.IsTrue(_vm.IsLivePanelVisible);
        _map.DidNotReceive().ClearTrack();
        _map.DidNotReceiveWithAnyArgs().SetTrack(default!, default!, default);
    }

    [TestMethod]
    public async Task ResumeWalk_Started_DoesNotShowTheWalkAgain()
    {
        await InitializeAsync();
        _vm.ShowWalk(SavedWalk());
        _tracking.OnResume = _ =>
        {
            _tracking.RaiseStateChanged(TrackingState.Locating);
            _tracking.RaiseStateChanged(TrackingState.Tracking);
        };
        _map.ClearReceivedCalls();

        await _vm.ResumeWalkCommand.ExecuteAsync(null);

        Assert.IsNull(_vm.WalkDetail);
        Assert.IsTrue(_vm.IsTracking);
        _map.DidNotReceiveWithAnyArgs().ZoomToFit(default!);
    }

    [TestMethod]
    public async Task ResumeWalk_LocationNotConfirmed_ShowsGpsAlertAndShowsTheWalkAgain()
    {
        await InitializeAsync();
        var walk = SavedWalk();
        _vm.ShowWalk(walk);
        _tracking.NextStartResult = StartResult.LocationNotConfirmed;
        _tracking.OnResume = _ =>
        {
            _tracking.RaiseStateChanged(TrackingState.Locating);
            _tracking.RaiseStateChanged(TrackingState.Idle);
        };
        _map.ClearReceivedCalls();

        await _vm.ResumeWalkCommand.ExecuteAsync(null);

        VerifyAlert(LocationErrorMessages.GpsNotConfirmed);
        Assert.AreEqual(WalkDetailSummary.From(walk), _vm.WalkDetail);
        Assert.IsTrue(_vm.IsViewingWalk);
        _map.Received(1).SetTrack(walk.Points, walk.ResumeIndexes, true);
        Assert.IsTrue(_vm.ResumeWalkCommand.CanExecute(null));
    }

    [TestMethod]
    public async Task ResumeWalk_ListeningFailedToStart_ShowsUpdatesAlertAndShowsTheWalkAgain()
    {
        await InitializeAsync();
        var walk = SavedWalk();
        _vm.ShowWalk(walk);
        _tracking.NextStartResult = StartResult.ListeningFailedToStart;
        _tracking.OnResume = _ =>
        {
            _tracking.RaiseStateChanged(TrackingState.Locating);
            _tracking.RaiseStateChanged(TrackingState.Idle);
        };

        await _vm.ResumeWalkCommand.ExecuteAsync(null);

        VerifyAlert(LocationErrorMessages.UpdatesNotStarted);
        Assert.AreEqual(WalkDetailSummary.From(walk), _vm.WalkDetail);
    }

    [TestMethod]
    [DataRow(typeof(FeatureNotSupportedException))]
    [DataRow(typeof(FeatureNotEnabledException))]
    [DataRow(typeof(PermissionException))]
    public async Task ResumeWalk_LocationException_StopsShowsTrackMessageAndShowsTheWalkAgain(Type exceptionType)
    {
        await InitializeAsync();
        var walk = SavedWalk();
        _vm.ShowWalk(walk);
        var exception = (Exception)Activator.CreateInstance(exceptionType, "boom")!;
        _tracking.StartException = exception;
        _tracking.OnResume = _ =>
        {
            _tracking.RaiseStateChanged(TrackingState.Locating);
            _tracking.RaiseStateChanged(TrackingState.Idle);
        };

        await _vm.ResumeWalkCommand.ExecuteAsync(null);

        Assert.AreEqual(1, _tracking.StopCalls);
        VerifyAlert(LocationErrorMessages.ForException(exception, LocationOperation.Track));
        Assert.AreEqual(WalkDetailSummary.From(walk), _vm.WalkDetail);
    }

    [TestMethod]
    public async Task ResumeWalk_AfterAFailedResume_StartingTheNextWalkStillReplacesTheTrackOnTheMap()
    {
        await InitializeAsync();
        _vm.ShowWalk(SavedWalk());
        _tracking.NextStartResult = StartResult.LocationNotConfirmed;
        _tracking.OnResume = _ =>
        {
            _tracking.RaiseStateChanged(TrackingState.Locating);
            _tracking.RaiseStateChanged(TrackingState.Idle);
        };
        await _vm.ResumeWalkCommand.ExecuteAsync(null);
        _map.ClearReceivedCalls();

        _tracking.RaiseStateChanged(TrackingState.Locating);

        Assert.IsNull(_vm.WalkDetail);
        _map.Received(1).ClearTrack();
    }

    [TestMethod]
    public async Task ResumeWalkCommand_CanExecuteOnlyWhileASavedWalkIsShownAndTheViewModelIsInitialized()
    {
        Assert.IsFalse(_vm.ResumeWalkCommand.CanExecute(null));

        _vm.ShowWalk(SavedWalk());
        Assert.IsFalse(_vm.ResumeWalkCommand.CanExecute(null));

        await InitializeAsync();
        Assert.IsTrue(_vm.CanResumeWalk);
        Assert.IsTrue(_vm.ResumeWalkCommand.CanExecute(null));

        _vm.CloseWalkCommand.Execute(null);
        Assert.IsFalse(_vm.CanResumeWalk);
        Assert.IsFalse(_vm.ResumeWalkCommand.CanExecute(null));
    }

    [TestMethod]
    [DataRow(TrackingState.Locating)]
    [DataRow(TrackingState.Tracking)]
    public async Task ResumeWalkCommand_CannotExecuteWhileAWalkIsBeingRecorded(TrackingState state)
    {
        await InitializeAsync();
        _vm.ShowWalk(SavedWalk());

        _tracking.RaiseStateChanged(state);

        Assert.IsFalse(_vm.ResumeWalkCommand.CanExecute(null));
    }

    [TestMethod]
    public async Task ResumeWalkCommand_RaisesCanExecuteChangedWhenAWalkIsShownAndClosed()
    {
        await InitializeAsync();
        var changed = 0;
        _vm.ResumeWalkCommand.CanExecuteChanged += (_, _) => changed++;

        _vm.ShowWalk(SavedWalk());
        Assert.AreEqual(1, changed);

        _vm.CloseWalkCommand.Execute(null);
        Assert.AreEqual(2, changed);
    }

    [TestMethod]
    public async Task ResumeWalk_WithoutAWalkOnShow_DoesNothing()
    {
        await InitializeAsync();

        await _vm.ResumeWalkCommand.ExecuteAsync(null);

        Assert.AreEqual(0, _tracking.ResumeCalls);
        Assert.AreEqual(0, _tracking.StartCalls);
    }

    // ---------------------------------------------------------------- A walk that has just been saved

    /// <summary>Ends the walk in progress the way the real service does: the state goes idle, then the walk is saved.</summary>
    void EndWalkAndSave(WalkSummary walk)
    {
        BeginWalk();
        _session.Stop();
        _tracking.RaiseStateChanged(TrackingState.Idle);
        _map.ClearReceivedCalls();

        _saved.Raise(walk);
    }

    [TestMethod]
    public void WalkSaved_AfterTheWalkEnds_ShowsItInPlaceOfTheLivePanel()
    {
        var walk = SavedWalk();

        EndWalkAndSave(walk);

        Assert.AreEqual(WalkDetailSummary.From(walk), _vm.WalkDetail);
        Assert.IsTrue(_vm.IsViewingWalk);
        Assert.IsFalse(_vm.IsLivePanelVisible);
    }

    [TestMethod]
    public void WalkSaved_AfterTheWalkEnds_DrawsTheTrackThenZoomsToFitIt()
    {
        var walk = SavedWalk();

        EndWalkAndSave(walk);

        Received.InOrder(() =>
        {
            _map.SetTrack(walk.Points, walk.ResumeIndexes, true);
            _map.ZoomToFit(walk.Points);
        });
    }

    [TestMethod]
    public void WalkSaved_WhenNoWalkIsInProgress_ShowsIt()
    {
        var walk = SavedWalk();

        _saved.Raise(walk);

        Assert.AreEqual(WalkDetailSummary.From(walk), _vm.WalkDetail);
    }

    [TestMethod]
    [DataRow(TrackingState.Locating)]
    [DataRow(TrackingState.Tracking)]
    public void WalkSaved_WhileANewWalkIsBeingRecorded_IsIgnored(TrackingState state)
    {
        _tracking.RaiseStateChanged(state);
        _map.ClearReceivedCalls();

        _saved.Raise(SavedWalk());

        Assert.IsNull(_vm.WalkDetail);
        Assert.IsTrue(_vm.IsLivePanelVisible);
        Assert.IsEmpty(_map.ReceivedCalls());
    }

    [TestMethod]
    public void WalkSaved_WhileAnotherWalkIsShown_KeepsThatWalk()
    {
        var opened = SavedWalk(1000);
        _vm.ShowWalk(opened);
        _map.ClearReceivedCalls();

        _saved.Raise(SavedWalk(2000));

        Assert.AreEqual(WalkDetailSummary.From(opened), _vm.WalkDetail);
        Assert.IsEmpty(_map.ReceivedCalls());
    }

    [TestMethod]
    public void WalkSaved_ThenCloseWalk_BringsBackTheLivePanel()
    {
        EndWalkAndSave(SavedWalk());

        _vm.CloseWalkCommand.Execute(null);

        Assert.IsNull(_vm.WalkDetail);
        Assert.IsFalse(_vm.IsViewingWalk);
        Assert.IsTrue(_vm.IsLivePanelVisible);
    }

    [TestMethod]
    public void WalkSaved_ThenANewWalkStarts_BringsBackTheLivePanel()
    {
        EndWalkAndSave(SavedWalk());

        BeginWalk();

        Assert.IsNull(_vm.WalkDetail);
        Assert.IsTrue(_vm.IsLivePanelVisible);
    }

    [TestMethod]
    public void WalkSaved_RaisesPropertyChangedForTheViewState()
    {
        var changed = new List<string?>();
        _vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        _saved.Raise(SavedWalk());

        CollectionAssert.Contains(changed, nameof(MainViewModel.WalkDetail));
        CollectionAssert.Contains(changed, nameof(MainViewModel.IsViewingWalk));
        CollectionAssert.Contains(changed, nameof(MainViewModel.IsLivePanelVisible));
    }

    // ---------------------------------------------------------------- Live stats visibility

    [TestMethod]
    [DataRow(TrackingState.Idle, false)]
    [DataRow(TrackingState.Locating, true)]
    [DataRow(TrackingState.Tracking, true)]
    public void IsStatsVisible_FollowsTheTrackingState(TrackingState state, bool expected)
    {
        _tracking.RaiseStateChanged(state);

        Assert.AreEqual(expected, _vm.IsStatsVisible);
    }

    [TestMethod]
    public void IsStatsVisible_HidesAgainWhenTheWalkEnds()
    {
        BeginWalk();
        Assert.IsTrue(_vm.IsStatsVisible);

        _tracking.RaiseStateChanged(TrackingState.Idle);

        Assert.IsFalse(_vm.IsStatsVisible);
    }

    [TestMethod]
    public void IsStatsVisible_RaisesPropertyChangedWhenTheStateChanges()
    {
        var changed = new List<string?>();
        _vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        _tracking.RaiseStateChanged(TrackingState.Locating);

        CollectionAssert.Contains(changed, nameof(MainViewModel.IsStatsVisible));
    }

    [TestMethod]
    public void WalkStarting_WhileAWalkIsShown_BringsBackTheLivePanelAndTrack()
    {
        _vm.ShowWalk(SavedWalk());
        _map.ClearReceivedCalls();

        BeginWalk();

        Assert.IsNull(_vm.WalkDetail);
        Assert.IsTrue(_vm.IsLivePanelVisible);
        _map.Received(1).ClearTrack();
    }

    [TestMethod]
    public void WalkLocating_WhileAWalkIsShown_BringsBackTheLivePanel()
    {
        _vm.ShowWalk(SavedWalk());

        _tracking.RaiseStateChanged(TrackingState.Locating);

        Assert.IsNull(_vm.WalkDetail);
        Assert.IsTrue(_vm.IsLivePanelVisible);
    }

    [TestMethod]
    public void WalkEnding_WhileAWalkIsShown_KeepsShowingIt()
    {
        var walk = SavedWalk();
        _vm.ShowWalk(walk);
        _map.ClearReceivedCalls();

        _tracking.RaiseStateChanged(TrackingState.Idle);

        Assert.AreEqual(WalkDetailSummary.From(walk), _vm.WalkDetail);
        Assert.IsEmpty(_map.ReceivedCalls());
    }

    [TestMethod]
    public async Task DeleteWalkCommand_AfterConfirmation_DeletesAndClosesTheWalk()
    {
        var repository = Substitute.For<IWalkRepository>();
        var vm = new MainViewModel(
            _tracking, _permissions, _dialogs, _map, _ticker, _saved, repository: repository);
        var walk = WalkBuilder.Create();
        vm.ShowWalk(walk);
        _dialogs.ShowConfirmationAsync(Arg.Any<string>(), Arg.Any<string>(), "Delete", "Cancel").Returns(true);

        await vm.DeleteWalkCommand.ExecuteAsync(null);

        _ = repository.Received(1).DeleteAsync(
            Arg.Is<IEnumerable<Guid>>(ids => ids.SequenceEqual(new[] { walk.Id })),
            Arg.Any<CancellationToken>());
        Assert.IsFalse(vm.IsViewingWalk);
        _map.Received(1).ClearTrack();
    }

    [TestMethod]
    public async Task DeleteWalkCommand_WhenCancelled_LeavesTheWalkVisible()
    {
        var repository = Substitute.For<IWalkRepository>();
        var vm = new MainViewModel(
            _tracking, _permissions, _dialogs, _map, _ticker, _saved, repository: repository);
        vm.ShowWalk(WalkBuilder.Create());

        await vm.DeleteWalkCommand.ExecuteAsync(null);

        await repository.DidNotReceiveWithAnyArgs().DeleteAsync(default!, default);
        Assert.IsTrue(vm.IsViewingWalk);
    }

    [TestMethod]
    public async Task DeleteWalkCommand_WhenPersistenceFails_ShowsAnErrorAndKeepsTheWalkVisible()
    {
        var repository = Substitute.For<IWalkRepository>();
        var vm = new MainViewModel(
            _tracking, _permissions, _dialogs, _map, _ticker, _saved, repository: repository);
        vm.ShowWalk(WalkBuilder.Create());
        _dialogs.ShowConfirmationAsync(Arg.Any<string>(), Arg.Any<string>(), "Delete", "Cancel").Returns(true);
        repository.DeleteAsync(Arg.Any<IEnumerable<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new IOException("disk failure")));

        await vm.DeleteWalkCommand.ExecuteAsync(null);

        VerifyAlert(HistoryMessages.DeleteFailed);
        Assert.IsTrue(vm.IsViewingWalk);
    }

    [TestMethod]
    public async Task CloseWalkCommand_BringsBackTheLivePanelAndCentersOnTheUser()
    {
        await InitializeAsync();
        _vm.ShowWalk(SavedWalk());
        _map.ClearReceivedCalls();

        _vm.CloseWalkCommand.Execute(null);

        Assert.IsNull(_vm.WalkDetail);
        Assert.IsFalse(_vm.IsViewingWalk);
        Assert.IsTrue(_vm.IsLivePanelVisible);
        _map.Received(1).CenterAndZoomTo(_home);
    }

    [TestMethod]
    public async Task CloseWalkCommand_ClearsTheSavedTrackWhenThereIsNoLiveTrack()
    {
        await InitializeAsync();
        _vm.ShowWalk(SavedWalk());
        _map.ClearReceivedCalls();

        _vm.CloseWalkCommand.Execute(null);

        _map.Received(1).ClearTrack();
        _map.DidNotReceiveWithAnyArgs().SetTrack(default!, default!, default);
    }

    [TestMethod]
    public async Task CloseWalkCommand_ClearsTheTrackEvenWhenTheFinishedSessionStillHasPoints()
    {
        await InitializeAsync();
        _session.Start(_home);
        _session.Process(_home.MetersNorthOf(DistanceFormatter.MetersPerMile, accuracy: 5));
        _vm.ShowWalk(SavedWalk());
        _map.ClearReceivedCalls();

        _vm.CloseWalkCommand.Execute(null);

        _map.Received(1).ClearTrack();
        _map.DidNotReceiveWithAnyArgs().SetTrack(default!, default!, default);
    }

    [TestMethod]
    public void CloseWalkCommand_WithoutAKnownLocation_DoesNotMoveTheMap()
    {
        _vm.ShowWalk(SavedWalk());
        _map.ClearReceivedCalls();

        _vm.CloseWalkCommand.Execute(null);

        Assert.IsNull(_vm.WalkDetail);
        _map.DidNotReceiveWithAnyArgs().CenterAndZoomTo(default!);
        _map.DidNotReceiveWithAnyArgs().CenterOn(default!);
    }

    [TestMethod]
    public async Task CloseWalkCommand_WhenNoWalkIsShown_DoesNothing()
    {
        await InitializeAsync();

        _vm.CloseWalkCommand.Execute(null);

        Assert.IsEmpty(_map.ReceivedCalls());
    }

    [TestMethod]
    public async Task InitializeAsync_WhileAWalkIsShown_ShowsTheUserButKeepsTheWalkInView()
    {
        _vm.ShowWalk(SavedWalk());
        _map.ClearReceivedCalls();

        await _vm.InitializeAsync();

        Assert.IsTrue(_vm.IsInitialized);
        _map.Received(1).ShowMyLocation(_home);
        _map.DidNotReceiveWithAnyArgs().CenterAndZoomTo(default!);
        Assert.IsTrue(_vm.IsViewingWalk);
    }

    [TestMethod]
    public async Task CloseWalkCommand_AfterInitializingWhileAWalkWasShown_CentersOnTheUser()
    {
        _vm.ShowWalk(SavedWalk());
        await _vm.InitializeAsync();
        _map.ClearReceivedCalls();

        _vm.CloseWalkCommand.Execute(null);

        _map.Received(1).CenterAndZoomTo(_home);
    }

    [TestMethod]
    public void MainViewModel_IsTheWalkDetailPresenter() =>
        Assert.IsInstanceOfType<IWalkDetailPresenter>(_vm);

    // ---------------------------------------------------------------- Dispose

    [TestMethod]
    public void Dispose_UnsubscribesFromTheTrackingService()
    {
        Assert.IsTrue(_tracking.HasSubscribers);

        _vm.Dispose();

        Assert.IsFalse(_tracking.HasSubscribers);
    }

    [TestMethod]
    public void Dispose_UnsubscribesFromTheWalkSavedSource()
    {
        Assert.IsTrue(_saved.HasSubscribers);

        _vm.Dispose();

        Assert.IsFalse(_saved.HasSubscribers);
    }

    [TestMethod]
    public void Dispose_IgnoresAWalkSavedLater()
    {
        _vm.Dispose();
        _map.ClearReceivedCalls();

        _saved.Raise(SavedWalk());

        Assert.IsNull(_vm.WalkDetail);
        Assert.IsEmpty(_map.ReceivedCalls());
    }

    [TestMethod]
    public void Dispose_StopsTheTickerAndIgnoresLaterEvents()
    {
        BeginWalk();

        _vm.Dispose();
        _map.ClearReceivedCalls();
        _time.Advance(TimeSpan.FromSeconds(30));
        _ticker.Start(TimeSpan.FromSeconds(1));
        _ticker.RaiseTick();
        _tracking.RaisePositionUpdated(LocationBuilder.At(41.0, -74.0));
        _tracking.RaiseStartLocationConfirmed(LocationBuilder.At(41.0, -74.0));
        _tracking.RaiseTrackUpdated();
        _tracking.RaiseListeningFailed(GeolocationError.PositionUnavailable);

        Assert.AreEqual("00:00:00", _vm.ElapsedText);
        Assert.IsEmpty(_map.ReceivedCalls());
        VerifyNoAlert();
    }

    [TestMethod]
    public void Dispose_StopsListeningForUserMapMoves()
    {
        BeginWalk();

        _vm.Dispose();
        UserPansTheMap();

        Assert.IsTrue(_vm.IsLocationLocked);
    }

    [TestMethod]
    public void Dispose_StopsARunningTicker()
    {
        BeginWalk();
        Assert.IsTrue(_ticker.IsRunning);

        _vm.Dispose();

        Assert.IsFalse(_ticker.IsRunning);
    }

    // ---------------------------------------------------------------- Compass heading

    ICompassService CreateCompass(bool supported)
    {
        var compass = Substitute.For<ICompassService>();
        compass.IsSupported.Returns(supported);
        return compass;
    }

    MainViewModel CreateViewModel(ICompassService compass) =>
        new(_tracking, _permissions, _dialogs, _map, _ticker, _saved, compass: compass);

    static void RaiseHeading(ICompassService compass, double heading) =>
        compass.HeadingChanged += Raise.Event<EventHandler<double>>(compass, heading);

    [TestMethod]
    public void Compass_NotSupported_NeverStartsAndKeepsTheDot()
    {
        var compass = CreateCompass(supported: false);
        using var vm = CreateViewModel(compass);

        BeginWalk();
        RaiseHeading(compass, 90);

        compass.DidNotReceive().Start();
        _map.DidNotReceiveWithAnyArgs().ShowHeading(default);
    }

    [TestMethod]
    public void Compass_Idle_IsNotStarted()
    {
        var compass = CreateCompass(supported: true);
        using var vm = CreateViewModel(compass);

        compass.DidNotReceive().Start();
    }

    [TestMethod]
    public void Compass_Tracking_StartsAndShowsTheDotUntilTheFirstHeading()
    {
        var compass = CreateCompass(supported: true);
        using var vm = CreateViewModel(compass);

        BeginWalk();

        compass.Received(1).Start();
        _map.DidNotReceiveWithAnyArgs().ShowHeading(default);

        RaiseHeading(compass, 135);

        _map.Received(1).ShowHeading(135);
    }

    [TestMethod]
    public void Compass_Locating_IsNotStarted()
    {
        var compass = CreateCompass(supported: true);
        using var vm = CreateViewModel(compass);

        _tracking.RaiseStateChanged(TrackingState.Locating);

        compass.DidNotReceive().Start();
    }

    [TestMethod]
    public void Compass_TrackingStops_StopsTheCompassAndRestoresTheDot()
    {
        var compass = CreateCompass(supported: true);
        using var vm = CreateViewModel(compass);
        BeginWalk();

        _tracking.RaiseStateChanged(TrackingState.Idle);

        compass.Received(1).Stop();
        _map.Received(1).ClearHeading();

        _map.ClearReceivedCalls();
        RaiseHeading(compass, 45);
        _map.DidNotReceiveWithAnyArgs().ShowHeading(default);
    }

    [TestMethod]
    public void Compass_AlreadyTrackingWhenCreated_Starts()
    {
        _tracking.State = TrackingState.Tracking;
        var compass = CreateCompass(supported: true);

        using var vm = CreateViewModel(compass);

        compass.Received(1).Start();
    }

    [TestMethod]
    public void Compass_Dispose_StopsTheCompassAndIgnoresLaterHeadings()
    {
        var compass = CreateCompass(supported: true);
        var vm = CreateViewModel(compass);
        BeginWalk();

        vm.Dispose();

        compass.Received(1).Stop();
        _map.ClearReceivedCalls();
        RaiseHeading(compass, 10);
        _map.DidNotReceiveWithAnyArgs().ShowHeading(default);
    }

    // ---------------------------------------------------------------- Track-up

    static Location Moving(double latitude, double longitude, double course) =>
        new(latitude, longitude) { Speed = 1.5, Course = course, Accuracy = 5 };

    [TestMethod]
    public void TrackUp_CannotToggleWhenIdle()
    {
        Assert.IsFalse(_vm.ToggleOrientationCommand.CanExecute(null));
        Assert.IsFalse(_vm.IsCompassOverlayVisible);
    }

    [TestMethod]
    public void TrackUp_Toggle_LocksLocationAndRotatesToBearing()
    {
        BeginWalk();
        _tracking.RaisePositionUpdated(Moving(40.001, -75, 90));
        UserPansTheMap();
        _map.ClearReceivedCalls();

        _vm.ToggleOrientationCommand.Execute(null);

        Assert.IsTrue(_vm.IsTrackUp);
        Assert.IsTrue(_vm.IsCompassOverlayVisible);
        Assert.IsTrue(_vm.IsLocationLocked);
        _map.Received(1).SetRotation(90);
    }

    [TestMethod]
    public void TrackUp_PositionUpdates_RotateMapOnlyInTrackUp()
    {
        BeginWalk();
        _tracking.RaisePositionUpdated(Moving(40.001, -75, 45));
        _map.DidNotReceiveWithAnyArgs().SetRotation(default);
        Assert.AreEqual(45, _vm.TrackBearing, 0.001);

        _vm.ToggleOrientationCommand.Execute(null);
        _map.ClearReceivedCalls();
        _tracking.RaisePositionUpdated(Moving(40.002, -75, 45));
        _tracking.RaisePositionUpdated(Moving(40.003, -75, 135));

        _map.Received(1).SetRotation(Arg.Any<double>());
        Assert.AreEqual(90, _vm.TrackBearing, 0.001);
    }

    [TestMethod]
    public void TrackUp_WhileStandingStill_DoesNotRotateTheMap()
    {
        BeginWalk();
        _vm.ToggleOrientationCommand.Execute(null);
        StandStill(65);
        Assert.IsTrue(_session.IsStopped);
        _map.ClearReceivedCalls();

        _tracking.RaisePositionUpdated(Moving(40.001, -75, 135));

        _map.DidNotReceiveWithAnyArgs().SetRotation(default);
        Assert.AreEqual(0, _vm.TrackBearing, 0.001);
    }

    [TestMethod]
    public void TrackUp_ToggleOff_ResetsRotation()
    {
        BeginWalk();
        _vm.ToggleOrientationCommand.Execute(null);

        _vm.ToggleOrientationCommand.Execute(null);

        Assert.IsFalse(_vm.IsTrackUp);
        _map.Received(1).ResetRotation();
    }

    [TestMethod]
    public void TrackUp_UserPan_KeepsTrackUpButUnlocks()
    {
        BeginWalk();
        _vm.ToggleOrientationCommand.Execute(null);

        UserPansTheMap();

        Assert.IsTrue(_vm.IsTrackUp);
        Assert.IsFalse(_vm.IsLocationLocked);
    }

    [TestMethod]
    public void TrackUp_StoppingWalk_ReturnsToNorthUp()
    {
        BeginWalk();
        _vm.ToggleOrientationCommand.Execute(null);

        _tracking.RaiseStateChanged(TrackingState.Idle);

        Assert.IsFalse(_vm.IsTrackUp);
        Assert.IsFalse(_vm.IsCompassOverlayVisible);
        _map.Received(1).ResetRotation();
    }

    // ---------------------------------------------------------------- Return to start

    const int StepMeters = 4;

    /// <summary>
    /// Begins a walk and takes it <paramref name="steps"/> steps north at 1 m/s, the way <see cref="OutAndBackPoints"/>
    /// does; the user is then at the last fix, which the view model has been told about. The fake clock is not moved.
    /// </summary>
    Location WalkNorth(int steps)
    {
        BeginWalk();

        var latest = _home;
        for (var step = 1; step <= steps; step++)
        {
            latest = _home.MetersNorthOf(step * StepMeters, accuracy: 5, secondsLater: step * StepMeters);
            _session.Process(latest);
        }

        _tracking.RaisePositionUpdated(latest);
        _map.ClearReceivedCalls();
        return latest;
    }

    /// <summary>Remembers every route the view model gives the map, newest last.</summary>
    List<IReadOnlyList<Location>> CaptureReturnRoutes()
    {
        var routes = new List<IReadOnlyList<Location>>();
        _map.When(map => map.SetReturnRoute(Arg.Any<IReadOnlyList<Location>>()))
            .Do(call => routes.Add(call.Arg<IReadOnlyList<Location>>()));
        return routes;
    }

    [TestMethod]
    public void ReturnToStart_CannotToggleWhenIdle()
    {
        Assert.IsFalse(_vm.ToggleReturnToStartCommand.CanExecute(null));
        Assert.IsFalse(_vm.IsReturnToStartOn);
        Assert.IsFalse(_vm.IsReturnInfoVisible);
    }

    [TestMethod]
    public void ReturnToStart_CanToggleWhileTracking()
    {
        BeginWalk();

        Assert.IsTrue(_vm.ToggleReturnToStartCommand.CanExecute(null));
        Assert.IsFalse(_vm.IsReturnToStartOn);
        Assert.AreEqual("--", _vm.ReturnDistanceText);
        Assert.AreEqual("--", _vm.ReturnTimeText);
        Assert.AreEqual("--", _vm.ReturnArrivalText);
    }

    [TestMethod]
    public void ReturnToStart_Toggle_ShowsTheWayBackOnTheMapAndInTheStats()
    {
        WalkNorth(75);
        var routes = CaptureReturnRoutes();

        _vm.ToggleReturnToStartCommand.Execute(null);

        Assert.IsTrue(_vm.IsReturnToStartOn);
        Assert.IsTrue(_tracking.IsReturnToStartActive);
        Assert.IsTrue(_vm.IsReturnInfoVisible);
        Assert.HasCount(1, routes);
        Assert.AreSame(_session.Points[^1], routes[0][0]);
        Assert.AreSame(_session.Points[0], routes[0][^1]);
        Assert.AreEqual(DistanceFormatter.Format(300), _vm.ReturnDistanceText);
    }

    [TestMethod]
    public void ReturnToStart_Toggle_WithTheWalkedPaceUnknown_EstimatesTheTimeAtThreeMilesAnHour()
    {
        WalkNorth(75);

        _vm.ToggleReturnToStartCommand.Execute(null);

        // No time has passed on the clock, so there is no average to use: 300 m at 1.341 m/s is a little under 4 min.
        // At 08:30:00, adding 3 min 43.7 s arrives at 08:33:43.7, which rounds to 08:34.
        Assert.AreEqual("4 min", _vm.ReturnTimeText);
        Assert.AreEqual(new DateTimeOffset(2025, 1, 15, 8, 34, 0, TimeSpan.Zero).ToString("t"), _vm.ReturnArrivalText);
    }

    [TestMethod]
    public void ReturnToStart_Toggle_AfterEnoughMovingTime_EstimatesFromTheAverageSpeed()
    {
        WalkNorth(75);
        _time.Advance(TimeSpan.FromSeconds(300));

        _vm.ToggleReturnToStartCommand.Execute(null);

        // 300 m in 300 s is 1 m/s, so 300 m back takes 5 min: 08:35 + 5 min = 08:40.
        Assert.AreEqual("5 min", _vm.ReturnTimeText);
        Assert.AreEqual(new DateTimeOffset(2025, 1, 15, 8, 40, 0, TimeSpan.Zero).ToString("t"), _vm.ReturnArrivalText);
    }

    [TestMethod]
    public void ReturnToStart_Tick_RefreshesTheTimeEstimateWithoutWorkingTheRouteOutAgain()
    {
        WalkNorth(75);
        var routes = CaptureReturnRoutes();
        _vm.ToggleReturnToStartCommand.Execute(null);
        Assert.AreEqual("4 min", _vm.ReturnTimeText);
        Assert.AreEqual(new DateTimeOffset(2025, 1, 15, 8, 34, 0, TimeSpan.Zero).ToString("t"), _vm.ReturnArrivalText);

        _time.Advance(TimeSpan.FromSeconds(300));
        _ticker.RaiseTick();

        Assert.AreEqual("5 min", _vm.ReturnTimeText);
        Assert.AreEqual(new DateTimeOffset(2025, 1, 15, 8, 40, 0, TimeSpan.Zero).ToString("t"), _vm.ReturnArrivalText);
        Assert.HasCount(1, routes);
    }

    [TestMethod]
    public void ReturnToStart_ArrivalTime_UsesLocalTimeZoneAndUpdatesAsClockAdvances()
    {
        var pacific = TimeZoneInfo.CreateCustomTimeZone("Test-UTC-8", TimeSpan.FromHours(-8), "Test", "Test");
        _time.SetLocalTimeZone(pacific);
        WalkNorth(75);
        _time.Advance(TimeSpan.FromSeconds(300));

        _vm.ToggleReturnToStartCommand.Execute(null);

        // 08:35 UTC in UTC-8 is 00:35 local; 5 min back gives 00:40 local.
        Assert.AreEqual(new DateTimeOffset(2025, 1, 15, 0, 40, 0, pacific.BaseUtcOffset).ToString("t"), _vm.ReturnArrivalText);

        // Advancing another 60 s (300 m in 360 s = 6 min back): 00:36 local + 6 min = 00:42 local.
        _time.Advance(TimeSpan.FromSeconds(60));
        _ticker.RaiseTick();

        Assert.AreEqual(new DateTimeOffset(2025, 1, 15, 0, 42, 0, pacific.BaseUtcOffset).ToString("t"), _vm.ReturnArrivalText);
    }

    [TestMethod]
    public void ReturnToStart_Toggle_ZoomsOnceToFitTheWayBackAndTheUser()
    {
        var latest = WalkNorth(75);
        IReadOnlyList<Location>? zoomedTo = null;
        var zooms = 0;
        _map.When(map => map.ZoomToFit(Arg.Any<IReadOnlyList<Location>>())).Do(call =>
        {
            zoomedTo = call.Arg<IReadOnlyList<Location>>();
            zooms++;
        });
        var routes = CaptureReturnRoutes();

        _vm.ToggleReturnToStartCommand.Execute(null);

        Assert.AreEqual(1, zooms);
        Assert.IsNotNull(zoomedTo);
        Assert.AreEqual(routes[0].Count + 1, zoomedTo.Count);
        Assert.AreSame(_session.Points[0], zoomedTo[routes[0].Count - 1]);
        Assert.AreSame(latest, zoomedTo[^1]);
    }

    [TestMethod]
    public void ReturnToStart_Toggle_StopsTheMapFollowingTheUser()
    {
        WalkNorth(75);
        Assert.IsTrue(_vm.IsLocationLocked);

        _vm.ToggleReturnToStartCommand.Execute(null);

        Assert.IsFalse(_vm.IsLocationLocked);
    }

    [TestMethod]
    public void ReturnToStart_Toggle_SwitchesATrackUpMapToNorthUpBeforeZooming()
    {
        WalkNorth(75);
        _vm.ToggleOrientationCommand.Execute(null);
        Assert.IsTrue(_vm.IsTrackUp);
        _map.ClearReceivedCalls();
        var calls = new List<string>();
        _map.When(map => map.ResetRotation()).Do(_ => calls.Add("north-up"));
        _map.When(map => map.ZoomToFit(Arg.Any<IReadOnlyList<Location>>())).Do(_ => calls.Add("zoom"));

        _vm.ToggleReturnToStartCommand.Execute(null);

        Assert.IsFalse(_vm.IsTrackUp);
        Assert.IsFalse(_vm.IsCompassOverlayVisible);
        CollectionAssert.AreEqual(new[] { "north-up", "zoom" }, calls);
    }

    [TestMethod]
    public void ReturnToStart_Toggle_WhenAlreadyNorthUp_DoesNotResetTheRotation()
    {
        WalkNorth(75);

        _vm.ToggleReturnToStartCommand.Execute(null);

        _map.DidNotReceive().ResetRotation();
    }

    [TestMethod]
    public void ReturnToStart_PositionUpdates_DoNotZoomOrFollowAgain()
    {
        WalkNorth(75);
        _vm.ToggleReturnToStartCommand.Execute(null);
        _map.ClearReceivedCalls();

        _tracking.RaisePositionUpdated(_home.MetersNorthOf(304, accuracy: 5, secondsLater: 304));
        _tracking.RaiseTrackUpdated();

        _map.DidNotReceiveWithAnyArgs().ZoomToFit(default!);
        _map.DidNotReceiveWithAnyArgs().CenterOn(default!);
        Assert.IsFalse(_vm.IsLocationLocked);
    }

    [TestMethod]
    public void ReturnToStart_TrackUpdate_WorksTheWayBackOutAgain()
    {
        WalkNorth(75);
        var routes = CaptureReturnRoutes();
        _vm.ToggleReturnToStartCommand.Execute(null);

        _session.Process(_home.MetersNorthOf(304, accuracy: 5, secondsLater: 304));
        _tracking.RaiseTrackUpdated();

        Assert.HasCount(2, routes);
        Assert.AreSame(_session.Points[^1], routes[1][0]);
        Assert.AreEqual(DistanceFormatter.Format(304), _vm.ReturnDistanceText);
    }

    [TestMethod]
    public void ReturnToStart_WhenTheTrackHasNotChanged_DoesNotWorkTheWayBackOutAgain()
    {
        WalkNorth(75);
        var routes = CaptureReturnRoutes();
        _vm.ToggleReturnToStartCommand.Execute(null);

        _tracking.RaiseTrackUpdated();
        _tracking.RaiseTrackUpdated();
        _ticker.RaiseTick();

        Assert.HasCount(1, routes);
    }

    [TestMethod]
    public void ReturnToStart_WalkThatEndedWhereItBegan_ShowsNoDistanceAndLessThanAMinute()
    {
        WalkOutAndBack();
        _tracking.RaiseStateChanged(TrackingState.Tracking);

        _vm.ToggleReturnToStartCommand.Execute(null);

        Assert.IsTrue(_vm.IsReturnToStartOn);
        Assert.AreEqual(DistanceFormatter.Format(0), _vm.ReturnDistanceText);
        Assert.AreEqual("< 1 min", _vm.ReturnTimeText);
        Assert.AreEqual(new DateTimeOffset(2025, 1, 15, 8, 30, 0, TimeSpan.Zero).ToString("t"), _vm.ReturnArrivalText);
    }

    [TestMethod]
    public void ReturnToStart_BeforeThereIsATrack_ShowsPlaceholders()
    {
        BeginWalk();

        _vm.ToggleReturnToStartCommand.Execute(null);

        Assert.IsTrue(_vm.IsReturnToStartOn);
        Assert.IsTrue(_vm.IsReturnInfoVisible);
        Assert.AreEqual("--", _vm.ReturnDistanceText);
        Assert.AreEqual("--", _vm.ReturnTimeText);
        Assert.AreEqual("--", _vm.ReturnArrivalText);
    }

    [TestMethod]
    public void ReturnToStart_WhenTheTrackGrowsFromASinglePoint_ShowsTheWayBackOnceThereIsOne()
    {
        BeginWalk();
        _vm.ToggleReturnToStartCommand.Execute(null);

        _session.Process(_home.MetersNorthOf(StepMeters, accuracy: 5, secondsLater: StepMeters));
        _tracking.RaiseTrackUpdated();

        Assert.AreEqual(DistanceFormatter.Format(StepMeters), _vm.ReturnDistanceText);
        Assert.AreNotEqual("--", _vm.ReturnTimeText);
        Assert.AreNotEqual("--", _vm.ReturnArrivalText);
    }

    [TestMethod]
    public void ReturnToStart_ToggleOff_RemovesTheWayBackAndHidesTheStats()
    {
        WalkNorth(75);
        _vm.ToggleReturnToStartCommand.Execute(null);
        _map.ClearReceivedCalls();

        _vm.ToggleReturnToStartCommand.Execute(null);

        Assert.IsFalse(_vm.IsReturnToStartOn);
        Assert.IsFalse(_tracking.IsReturnToStartActive);
        Assert.IsFalse(_vm.IsReturnInfoVisible);
        Assert.AreEqual("--", _vm.ReturnDistanceText);
        Assert.AreEqual("--", _vm.ReturnTimeText);
        Assert.AreEqual("--", _vm.ReturnArrivalText);
        _map.Received(1).ClearReturnRoute();
        _map.DidNotReceiveWithAnyArgs().ZoomToFit(default!);
    }

    [TestMethod]
    public void ReturnToStart_AfterToggleOff_NoLongerFollowsTheTrack()
    {
        WalkNorth(75);
        _vm.ToggleReturnToStartCommand.Execute(null);
        _vm.ToggleReturnToStartCommand.Execute(null);
        _map.ClearReceivedCalls();

        _session.Process(_home.MetersNorthOf(304, accuracy: 5, secondsLater: 304));
        _tracking.RaiseTrackUpdated();
        _ticker.RaiseTick();

        _map.DidNotReceiveWithAnyArgs().SetReturnRoute(default!);
    }

    [TestMethod]
    public void ReturnToStart_ToggleOffAndOn_WorksTheWayBackOutAgainAndZoomsAgain()
    {
        WalkNorth(75);
        var routes = CaptureReturnRoutes();
        _vm.ToggleReturnToStartCommand.Execute(null);
        _vm.ToggleReturnToStartCommand.Execute(null);
        _map.ClearReceivedCalls();

        _vm.ToggleReturnToStartCommand.Execute(null);

        Assert.IsTrue(_vm.IsReturnToStartOn);
        Assert.HasCount(2, routes);
        _map.Received(1).ZoomToFit(Arg.Any<IReadOnlyList<Location>>());
    }

    [TestMethod]
    public void ReturnToStart_StaysOnWhileTheWalkGoesOn()
    {
        WalkNorth(75);
        _vm.ToggleReturnToStartCommand.Execute(null);

        _tracking.RaiseTrackUpdated();
        _ticker.RaiseTick();
        UserPansTheMap();

        Assert.IsTrue(_vm.IsReturnToStartOn);
        Assert.IsTrue(_vm.IsReturnInfoVisible);
    }

    [TestMethod]
    public void ReturnToStart_StoppingTheWalk_TurnsItOffAndRemovesTheWayBack()
    {
        WalkNorth(75);
        _vm.ToggleReturnToStartCommand.Execute(null);
        _map.ClearReceivedCalls();

        _tracking.RaiseStateChanged(TrackingState.Idle);

        Assert.IsFalse(_vm.IsReturnToStartOn);
        Assert.IsFalse(_tracking.IsReturnToStartActive);
        Assert.IsFalse(_vm.IsReturnInfoVisible);
        Assert.AreEqual("--", _vm.ReturnDistanceText);
        Assert.AreEqual("--", _vm.ReturnTimeText);
        Assert.AreEqual("--", _vm.ReturnArrivalText);
        _map.Received(1).ClearReturnRoute();
        Assert.IsFalse(_vm.ToggleReturnToStartCommand.CanExecute(null));
    }

    [TestMethod]
    public void ReturnToStart_AfterAWalkEnds_IsOffForTheNextWalk()
    {
        WalkNorth(75);
        _vm.ToggleReturnToStartCommand.Execute(null);
        _tracking.RaiseStateChanged(TrackingState.Idle);
        _session.Stop();

        BeginWalk();

        Assert.IsFalse(_vm.IsReturnToStartOn);
        Assert.IsFalse(_vm.IsReturnInfoVisible);
    }

    [TestMethod]
    public void ReturnToStart_WhileLocating_IsNotShown()
    {
        WalkNorth(75);
        _vm.ToggleReturnToStartCommand.Execute(null);

        _tracking.RaiseStateChanged(TrackingState.Locating);

        Assert.IsFalse(_vm.IsReturnToStartOn);
        Assert.IsFalse(_vm.IsReturnInfoVisible);
    }

    // ---------------------------------------------------------------- Distance legend (scale bar)

    void RaiseMapScale(double? metersPerPixel) =>
        _map.ScaleChanged += Raise.Event<EventHandler<double?>>(_map, metersPerPixel);

    [TestMethod]
    public void ScaleBar_StartsEmptyAndHiddenWhenIdle()
    {
        Assert.AreEqual(MapScaleBar.Empty, _vm.ScaleBar);
        Assert.IsFalse(_vm.IsScaleBarVisible);
    }

    [TestMethod]
    public void ScaleBar_RemainsHiddenWhenIdleEvenAfterMapReportsScale()
    {
        RaiseMapScale(1.4);

        Assert.IsTrue(_vm.ScaleBar.HasData);
        Assert.IsFalse(_vm.IsScaleBarVisible);
    }

    [TestMethod]
    public void ScaleBar_IsVisibleWhileTrackingOnceScaleIsKnown()
    {
        BeginWalk();
        Assert.IsFalse(_vm.IsScaleBarVisible);

        RaiseMapScale(1.4);

        Assert.IsTrue(_vm.IsScaleBarVisible);
        Assert.AreEqual(
            MapScaleBar.Calculate(1.4, MapScaleBar.DefaultMaxWidthPixels, TrackingStatusFormatter.DisplayUnit),
            _vm.ScaleBar);
    }

    [TestMethod]
    public void ScaleBar_UpdatesAsMapZoomsInAndOut()
    {
        BeginWalk();
        RaiseMapScale(1.4);
        var zoomedIn = _vm.ScaleBar;

        RaiseMapScale(15.0);
        var zoomedOut = _vm.ScaleBar;

        Assert.IsTrue(_vm.IsScaleBarVisible);
        Assert.AreNotEqual(zoomedIn.Label, zoomedOut.Label);
        Assert.IsGreaterThan(zoomedIn.DistanceMeters, zoomedOut.DistanceMeters);
    }

    [TestMethod]
    public void ScaleBar_IsVisibleWhenViewingSavedWalkAndHidesOnClose()
    {
        RaiseMapScale(2.0);
        Assert.IsFalse(_vm.IsScaleBarVisible);

        _vm.ShowWalk(SavedWalk());
        Assert.IsTrue(_vm.IsScaleBarVisible);

        _vm.CloseWalkCommand.Execute(null);
        Assert.IsFalse(_vm.IsScaleBarVisible);
    }

    [TestMethod]
    public void ScaleBar_AdoptsExistingMapScaleInConstructor()
    {
        _map.MetersPerPixel.Returns(1.4);
        using var vm = CreateViewModel();

        Assert.IsTrue(vm.ScaleBar.HasData);
        Assert.IsFalse(vm.IsScaleBarVisible);

        vm.ShowWalk(SavedWalk());
        Assert.IsTrue(vm.IsScaleBarVisible);
    }

    [TestMethod]
    public void ScaleBar_HidesWhenScaleBecomesNull()
    {
        BeginWalk();
        RaiseMapScale(1.4);
        Assert.IsTrue(_vm.IsScaleBarVisible);

        RaiseMapScale(null);

        Assert.AreEqual(MapScaleBar.Empty, _vm.ScaleBar);
        Assert.IsFalse(_vm.IsScaleBarVisible);
    }

    [TestMethod]
    public void ScaleBar_NotShownWhileLocating()
    {
        RaiseMapScale(1.4);

        _tracking.RaiseStateChanged(TrackingState.Locating);

        Assert.IsFalse(_vm.IsScaleBarVisible);
    }

    [TestMethod]
    public void ScaleBar_RaisesPropertyChangedWhenVisibilityOrScaleChanges()
    {
        var changed = new List<string?>();
        _vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        RaiseMapScale(1.4);
        BeginWalk();

        CollectionAssert.Contains(changed, nameof(MainViewModel.ScaleBar));
        CollectionAssert.Contains(changed, nameof(MainViewModel.IsScaleBarVisible));
    }

    [TestMethod]
    public void Dispose_StopsListeningForMapScaleChanges()
    {
        BeginWalk();
        RaiseMapScale(1.4);
        var before = _vm.ScaleBar;

        _vm.Dispose();
        RaiseMapScale(25.0);

        Assert.AreEqual(before, _vm.ScaleBar);
    }

    // ---------------------------------------------------------------- Auto-stop on return to start

    [TestMethod]
    public void IsAutoStopOnReturnEnabled_DefaultsToTrueAndForwardsChangesToTrackingService()
    {
        Assert.IsTrue(_vm.IsAutoStopOnReturnEnabled);
        Assert.IsTrue(_tracking.AutoStopOnReturn);

        _vm.IsAutoStopOnReturnEnabled = false;

        Assert.IsFalse(_tracking.AutoStopOnReturn);

        _vm.IsAutoStopOnReturnEnabled = true;

        Assert.IsTrue(_tracking.AutoStopOnReturn);
    }

    [TestMethod]
    public void StateChanged_SyncsIsAutoStopOnReturnEnabledFromTrackingService()
    {
        _vm.IsAutoStopOnReturnEnabled = false;
        Assert.IsFalse(_tracking.AutoStopOnReturn);

        // The real service resets AutoStopOnReturn to true whenever a new walk starts.
        _tracking.AutoStopOnReturn = true;
        _tracking.RaiseStateChanged(TrackingState.Tracking);

        Assert.IsTrue(_vm.IsAutoStopOnReturnEnabled);
    }

    [TestMethod]
    public void AutoStopped_BuzzesAndPostsNotificationWithoutShowingAlertWhenNotificationSucceeds()
    {
        _vm.Dispose();
        var walk = SavedWalk(distanceMeters: DistanceFormatter.MetersPerMile * 2.5) with
        {
            Duration = TimeSpan.FromMinutes(45),
        };
        var expectedMessage = WalkMessages.AutoStopped(walk, TrackingStatusFormatter.DisplayUnit);
        var notifications = Substitute.For<IUserNotificationService>();
        var vibration = Substitute.For<IVibrationService>();
        notifications.TryNotify(expectedMessage, Arg.Any<int>()).Returns(true);
        using var vm = new MainViewModel(
            _tracking, _permissions, _dialogs, _map, _ticker, _saved,
            notifications: notifications, vibration: vibration);

        _tracking.RaiseAutoStopped(walk);

        vibration.Received(1).Vibrate(Arg.Is<TimeSpan>(d => d > TimeSpan.Zero));
        notifications.Received(1).TryNotify(expectedMessage, Arg.Any<int>());
        VerifyNoAlert();
    }

    [TestMethod]
    public void AutoStopped_NotificationUnavailable_StillBuzzesAndFallsBackToAlert()
    {
        _vm.Dispose();
        var walk = SavedWalk();
        var expectedMessage = WalkMessages.AutoStopped(walk, TrackingStatusFormatter.DisplayUnit);
        var notifications = Substitute.For<IUserNotificationService>();
        var vibration = Substitute.For<IVibrationService>();
        notifications.TryNotify(Arg.Any<UserMessage>(), Arg.Any<int>()).Returns(false);
        using var vm = new MainViewModel(
            _tracking, _permissions, _dialogs, _map, _ticker, _saved,
            notifications: notifications, vibration: vibration);

        _tracking.RaiseAutoStopped(walk);

        vibration.Received(1).Vibrate(Arg.Is<TimeSpan>(d => d > TimeSpan.Zero));
        notifications.Received(1).TryNotify(expectedMessage, Arg.Any<int>());
        VerifyAlert(expectedMessage);
    }

    [TestMethod]
    public void AutoStopped_VibrationThrows_StillShowsNotification()
    {
        _vm.Dispose();
        var walk = SavedWalk();
        var expectedMessage = WalkMessages.AutoStopped(walk, TrackingStatusFormatter.DisplayUnit);
        var notifications = Substitute.For<IUserNotificationService>();
        var vibration = Substitute.For<IVibrationService>();
        vibration.When(v => v.Vibrate(Arg.Any<TimeSpan>())).Do(_ => throw new InvalidOperationException("no motor"));
        notifications.TryNotify(expectedMessage, Arg.Any<int>()).Returns(true);
        using var vm = new MainViewModel(
            _tracking, _permissions, _dialogs, _map, _ticker, _saved,
            notifications: notifications, vibration: vibration);

        _tracking.RaiseAutoStopped(walk);

        notifications.Received(1).TryNotify(expectedMessage, Arg.Any<int>());
        VerifyNoAlert();
    }

    [TestMethod]
    public void AutoStopped_NotificationThrows_FallsBackToAlert()
    {
        _vm.Dispose();
        var walk = SavedWalk();
        var expectedMessage = WalkMessages.AutoStopped(walk, TrackingStatusFormatter.DisplayUnit);
        var notifications = Substitute.For<IUserNotificationService>();
        var vibration = Substitute.For<IVibrationService>();
        notifications.When(n => n.TryNotify(Arg.Any<UserMessage>(), Arg.Any<int>()))
            .Do(_ => throw new InvalidOperationException("boom"));
        using var vm = new MainViewModel(
            _tracking, _permissions, _dialogs, _map, _ticker, _saved,
            notifications: notifications, vibration: vibration);

        _tracking.RaiseAutoStopped(walk);

        vibration.Received(1).Vibrate(Arg.Is<TimeSpan>(d => d > TimeSpan.Zero));
        VerifyAlert(expectedMessage);
    }
}
