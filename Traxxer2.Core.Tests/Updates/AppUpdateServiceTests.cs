using System.Collections.Concurrent;
using Microsoft.Extensions.Time.Testing;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Networking;
using Microsoft.Maui.Storage;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Traxxer2.Core.Abstractions;
using Traxxer2.Core.Messaging;
using Traxxer2.Core.Tests.Fakes;
using Traxxer2.Core.Updates;

namespace Traxxer2.Core.Tests.Updates;

[TestClass]
public class AppUpdateServiceTests
{
    static readonly Uri ReleasePageV11 = new("https://github.com/steven777400/traxxer/releases/tag/v2026.12.11");
    static readonly Uri ReleasePageV12 = new("https://github.com/steven777400/traxxer/releases/tag/v2026.12.12");
    static readonly Uri ReleasePageV13 = new("https://github.com/steven777400/traxxer/releases/tag/v2026.12.13");

    readonly ILatestReleaseClient _client = Substitute.For<ILatestReleaseClient>();
    readonly IAppInfo _appInfo = Substitute.For<IAppInfo>();
    readonly IConnectivity _connectivity = Substitute.For<IConnectivity>();
    readonly FakePreferences _preferences = new();
    readonly IDialogService _dialogs = Substitute.For<IDialogService>();
    readonly ILauncher _launcher = Substitute.For<ILauncher>();
    readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 12, 12, 0, 0, TimeSpan.Zero));
    readonly AppUpdateOptions _options = new() { CheckInterval = TimeSpan.FromHours(24) };

    public AppUpdateServiceTests()
    {
        _appInfo.VersionString.Returns("2026.12.11");
        _connectivity.NetworkAccess.Returns(NetworkAccess.Internet);
        _dialogs.ShowConfirmationAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
            .Returns(false);
        _launcher.TryOpenAsync(Arg.Any<Uri>()).Returns(true);
    }

    AppUpdateService CreateService(AppUpdateOptions? options = null) => new(
        _client,
        _appInfo,
        _connectivity,
        _preferences,
        _dialogs,
        _launcher,
        _time,
        options ?? _options);

    [TestMethod]
    public async Task CheckForUpdateAsync_NewerReleaseAccepted_PromptsAndOpensReleasePage()
    {
        var release = new LatestRelease("v2026.12.12", new Version(2026, 12, 12, 0), ReleasePageV12);
        _client.GetLatestReleaseAsync(Arg.Any<CancellationToken>()).Returns(release);
        _dialogs.ShowConfirmationAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
            .Returns(true);

        var service = CreateService();

        var prompted = await service.CheckForUpdateAsync();

        Assert.IsTrue(prompted);
        var expected = UpdateMessages.UpdateAvailable("v2026.12.12", "2026.12.11");
        await _dialogs.Received(1).ShowConfirmationAsync(
            expected.Title,
            expected.Body,
            UpdateMessages.OpenReleasePageAction,
            UpdateMessages.DismissAction);
        await _launcher.Received(1).TryOpenAsync(ReleasePageV12);
        Assert.AreEqual("v2026.12.12", _preferences.Get(AppUpdateService.PromptedTagKey, string.Empty));
        Assert.AreEqual(_time.GetUtcNow().UtcTicks, _preferences.Get(AppUpdateService.LastCheckedUtcTicksKey, 0L));
    }

    [TestMethod]
    public async Task CheckForUpdateAsync_NewerReleaseDismissed_DoesNotOpenPageAndRemembersTag()
    {
        var release = new LatestRelease("v2026.12.12", new Version(2026, 12, 12, 0), ReleasePageV12);
        _client.GetLatestReleaseAsync(Arg.Any<CancellationToken>()).Returns(release);

        var service = CreateService();

        Assert.IsTrue(await service.CheckForUpdateAsync());
        await _launcher.DidNotReceiveWithAnyArgs().TryOpenAsync(default(Uri)!);

        // Even after the check interval passes, the same immutable release must not prompt again.
        _time.Advance(TimeSpan.FromHours(25));
        Assert.IsFalse(await service.CheckForUpdateAsync());

        await _client.Received(2).GetLatestReleaseAsync(Arg.Any<CancellationToken>());
        await _dialogs.Received(1).ShowConfirmationAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<string>());
    }

    [TestMethod]
    public async Task CheckForUpdateAsync_StillNewerReleaseLater_PromptsAgain()
    {
        _client.GetLatestReleaseAsync(Arg.Any<CancellationToken>())
            .Returns(new LatestRelease("v2026.12.12", new Version(2026, 12, 12, 0), ReleasePageV12));

        var service = CreateService();
        Assert.IsTrue(await service.CheckForUpdateAsync());

        _time.Advance(TimeSpan.FromHours(25));
        _client.GetLatestReleaseAsync(Arg.Any<CancellationToken>())
            .Returns(new LatestRelease("v2026.12.13", new Version(2026, 12, 13, 0), ReleasePageV13));

        Assert.IsTrue(await service.CheckForUpdateAsync());

        Assert.AreEqual("v2026.12.13", _preferences.Get(AppUpdateService.PromptedTagKey, string.Empty));
        await _dialogs.Received(2).ShowConfirmationAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<string>());
    }

    [TestMethod]
    public async Task CheckForUpdateAsync_LauncherFailsOrThrows_ShowsLinkOpenFailedAlert()
    {
        var release = new LatestRelease("v2026.12.12", new Version(2026, 12, 12, 0), ReleasePageV12);
        _client.GetLatestReleaseAsync(Arg.Any<CancellationToken>()).Returns(release);
        _dialogs.ShowConfirmationAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
            .Returns(true);
        _launcher.TryOpenAsync(ReleasePageV12).ThrowsAsync(new InvalidOperationException("no browser"));

        var service = CreateService();

        Assert.IsTrue(await service.CheckForUpdateAsync());

        var expected = AboutMessages.LinkOpenFailed(ReleasePageV12.AbsoluteUri);
        await _dialogs.Received(1).ShowAlertAsync(expected.Title, expected.Body, "OK");
    }

    [TestMethod]
    public async Task CheckForUpdateAsync_SameOrOlderVersion_DoesNotPromptAndRecordsCheckTime()
    {
        _client.GetLatestReleaseAsync(Arg.Any<CancellationToken>())
            .Returns(new LatestRelease("v2026.12.11", new Version(2026, 12, 11, 0), ReleasePageV12));

        var service = CreateService();

        Assert.IsFalse(await service.CheckForUpdateAsync());
        await _dialogs.DidNotReceiveWithAnyArgs().ShowConfirmationAsync(default!, default!, default!, default!);
        Assert.AreEqual(_time.GetUtcNow().UtcTicks, _preferences.Get(AppUpdateService.LastCheckedUtcTicksKey, 0L));
    }

    [TestMethod]
    public async Task CheckForUpdateAsync_SameDayFourthSegmentUpdate_Prompts()
    {
        var release = new LatestRelease(
            "v2026.12.11.1",
            new Version(2026, 12, 11, 1),
            new Uri("https://github.com/steven777400/traxxer/releases/tag/v2026.12.11.1"));
        _client.GetLatestReleaseAsync(Arg.Any<CancellationToken>()).Returns(release);

        var service = CreateService();

        Assert.IsTrue(await service.CheckForUpdateAsync());
    }

    [TestMethod]
    public async Task CheckForUpdateAsync_WithinCheckInterval_SkipsNetworkCall()
    {
        _client.GetLatestReleaseAsync(Arg.Any<CancellationToken>())
            .Returns(new LatestRelease("v2026.12.11", new Version(2026, 12, 11, 0), ReleasePageV12));

        var service = CreateService();
        await service.CheckForUpdateAsync();

        _time.Advance(TimeSpan.FromHours(23));
        await service.CheckForUpdateAsync();

        await _client.Received(1).GetLatestReleaseAsync(Arg.Any<CancellationToken>());

        _time.Advance(TimeSpan.FromHours(2));
        await service.CheckForUpdateAsync();

        await _client.Received(2).GetLatestReleaseAsync(Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public async Task CheckForUpdateAsync_ClockMovesBackward_DoesNotGetStuck()
    {
        _preferences.Set(
            AppUpdateService.LastCheckedUtcTicksKey,
            _time.GetUtcNow().AddHours(5).UtcTicks);
        _client.GetLatestReleaseAsync(Arg.Any<CancellationToken>())
            .Returns(new LatestRelease("v2026.12.12", new Version(2026, 12, 12, 0), ReleasePageV12));

        var service = CreateService();

        Assert.IsTrue(await service.CheckForUpdateAsync());
        await _client.Received(1).GetLatestReleaseAsync(Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public async Task CheckForUpdateAsync_Offline_SkipsNetworkAndDoesNotRecordCheckTime()
    {
        _connectivity.NetworkAccess.Returns(NetworkAccess.None);
        var service = CreateService();

        Assert.IsFalse(await service.CheckForUpdateAsync());
        await _client.DidNotReceiveWithAnyArgs().GetLatestReleaseAsync(default);
        Assert.AreEqual(0L, _preferences.Get(AppUpdateService.LastCheckedUtcTicksKey, 0L));
    }

    [TestMethod]
    public async Task CheckForUpdateAsync_ClientReturnsNull_DoesNotPromptOrRecordCheckTime()
    {
        _client.GetLatestReleaseAsync(Arg.Any<CancellationToken>()).Returns((LatestRelease?)null);
        var service = CreateService();

        Assert.IsFalse(await service.CheckForUpdateAsync());
        await _dialogs.DidNotReceiveWithAnyArgs().ShowConfirmationAsync(default!, default!, default!, default!);
        Assert.AreEqual(0L, _preferences.Get(AppUpdateService.LastCheckedUtcTicksKey, 0L));
    }

    [TestMethod]
    public async Task CheckForUpdateAsync_UnparseableInstalledVersion_SkipsNetwork()
    {
        _appInfo.VersionString.Returns("dev");
        var service = CreateService();

        Assert.IsFalse(await service.CheckForUpdateAsync());
        await _client.DidNotReceiveWithAnyArgs().GetLatestReleaseAsync(default);
    }

    [TestMethod]
    public async Task CheckForUpdateAsync_ConcurrentCalls_RunsOnlyOnce()
    {
        var releaseReady = new TaskCompletionSource<LatestRelease?>();
        _client.GetLatestReleaseAsync(Arg.Any<CancellationToken>()).Returns(releaseReady.Task);

        var service = CreateService();
        var first = service.CheckForUpdateAsync();
        var second = service.CheckForUpdateAsync();

        Assert.IsFalse(await second);

        releaseReady.SetResult(new LatestRelease("v2026.12.12", new Version(2026, 12, 12, 0), ReleasePageV12));
        Assert.IsTrue(await first);

        await _client.Received(1).GetLatestReleaseAsync(Arg.Any<CancellationToken>());
        await _dialogs.Received(1).ShowConfirmationAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<string>());
    }

    [TestMethod]
    public async Task CheckForUpdateAsync_NewerRelease_SetsAvailableUpdateRaisesEventAndSurvivesRestart()
    {
        var release = new LatestRelease("v2026.12.12", new Version(2026, 12, 12, 0), ReleasePageV12);
        _client.GetLatestReleaseAsync(Arg.Any<CancellationToken>()).Returns(release);

        var service = CreateService();
        var changedCount = 0;
        service.AvailableUpdateChanged += (_, _) => changedCount++;

        Assert.IsNull(service.AvailableUpdate);
        Assert.AreEqual(AppUpdateStatus.Unknown, service.Status);

        await service.CheckForUpdateAsync();

        Assert.AreEqual(release, service.AvailableUpdate);
        Assert.AreEqual(AppUpdateStatus.UpdateAvailable, service.Status);
        Assert.AreEqual(1, changedCount);

        // A fresh service instance (next app launch within the throttle window) loads the cached update without hitting
        // the network.
        var restarted = CreateService();
        var restartedChangedCount = 0;
        restarted.AvailableUpdateChanged += (_, _) => restartedChangedCount++;

        Assert.IsFalse(await restarted.CheckForUpdateAsync());
        Assert.AreEqual(release, restarted.AvailableUpdate);
        Assert.AreEqual(AppUpdateStatus.UpdateAvailable, restarted.Status);
        Assert.AreEqual(1, restartedChangedCount);
        await _client.Received(1).GetLatestReleaseAsync(Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public async Task CheckForUpdateAsync_CachedReleaseNowInstalled_HidesAvailableUpdateAndShowsUpToDate()
    {
        var release = new LatestRelease("v2026.12.12", new Version(2026, 12, 12, 0), ReleasePageV12);
        _client.GetLatestReleaseAsync(Arg.Any<CancellationToken>()).Returns(release);

        var service = CreateService();
        await service.CheckForUpdateAsync();
        Assert.AreEqual(release, service.AvailableUpdate);
        Assert.AreEqual(AppUpdateStatus.UpdateAvailable, service.Status);

        // After installing 2026.12.12, the cached v2026.12.12 release is no longer newer.
        _appInfo.VersionString.Returns("2026.12.12");
        var upgraded = CreateService();
        await upgraded.CheckForUpdateAsync();
        Assert.IsNull(upgraded.AvailableUpdate);
        Assert.AreEqual(AppUpdateStatus.UpToDate, upgraded.Status);
    }

    [TestMethod]
    public async Task CheckForUpdateAsync_SameVersion_SetsUpToDateStatusAndSurvivesRestartWithinInterval()
    {
        var release = new LatestRelease("v2026.12.11", new Version(2026, 12, 11, 0), ReleasePageV11);
        _client.GetLatestReleaseAsync(Arg.Any<CancellationToken>()).Returns(release);

        var service = CreateService();
        var changedCount = 0;
        service.AvailableUpdateChanged += (_, _) => changedCount++;

        Assert.AreEqual(AppUpdateStatus.Unknown, service.Status);

        Assert.IsFalse(await service.CheckForUpdateAsync());
        Assert.IsNull(service.AvailableUpdate);
        Assert.AreEqual(AppUpdateStatus.UpToDate, service.Status);
        Assert.AreEqual(1, changedCount);

        var restarted = CreateService();
        var restartedChangedCount = 0;
        restarted.AvailableUpdateChanged += (_, _) => restartedChangedCount++;

        Assert.IsFalse(await restarted.CheckForUpdateAsync());
        Assert.IsNull(restarted.AvailableUpdate);
        Assert.AreEqual(AppUpdateStatus.UpToDate, restarted.Status);
        Assert.AreEqual(1, restartedChangedCount);
        await _client.Received(1).GetLatestReleaseAsync(Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public async Task CheckForUpdateAsync_InstalledVersionNewerThanLatestRelease_SetsUpToDateStatus()
    {
        _appInfo.VersionString.Returns("2026.12.13");
        _client.GetLatestReleaseAsync(Arg.Any<CancellationToken>())
            .Returns(new LatestRelease("v2026.12.11", new Version(2026, 12, 11, 0), ReleasePageV11));

        var service = CreateService();

        Assert.IsFalse(await service.CheckForUpdateAsync());
        Assert.IsNull(service.AvailableUpdate);
        Assert.AreEqual(AppUpdateStatus.UpToDate, service.Status);
    }

    [TestMethod]
    public async Task CheckForUpdateAsync_WhileInProgress_StatusRemainsUnknownUntilComplete()
    {
        var releaseReady = new TaskCompletionSource<LatestRelease?>();
        _client.GetLatestReleaseAsync(Arg.Any<CancellationToken>()).Returns(releaseReady.Task);

        var service = CreateService();
        var checkTask = service.CheckForUpdateAsync();

        Assert.AreEqual(AppUpdateStatus.Unknown, service.Status);

        releaseReady.SetResult(new LatestRelease("v2026.12.11", new Version(2026, 12, 11, 0), ReleasePageV11));
        Assert.IsFalse(await checkTask);
        Assert.AreEqual(AppUpdateStatus.UpToDate, service.Status);
    }

    [TestMethod]
    public async Task CheckForUpdateAsync_OfflineOrFailed_StatusRemainsUnknown()
    {
        _connectivity.NetworkAccess.Returns(NetworkAccess.None);
        var offlineService = CreateService();
        await offlineService.CheckForUpdateAsync();
        Assert.AreEqual(AppUpdateStatus.Unknown, offlineService.Status);

        _connectivity.NetworkAccess.Returns(NetworkAccess.Internet);
        _client.GetLatestReleaseAsync(Arg.Any<CancellationToken>()).Returns((LatestRelease?)null);
        var failedService = CreateService();
        await failedService.CheckForUpdateAsync();
        Assert.AreEqual(AppUpdateStatus.Unknown, failedService.Status);
    }

    [TestMethod]
    public async Task CheckForUpdateAsync_ExpiredUpToDateCacheWhenOffline_ResetsStatusToUnknown()
    {
        _client.GetLatestReleaseAsync(Arg.Any<CancellationToken>())
            .Returns(new LatestRelease("v2026.12.11", new Version(2026, 12, 11, 0), ReleasePageV11));

        var service = CreateService();
        await service.CheckForUpdateAsync();
        Assert.AreEqual(AppUpdateStatus.UpToDate, service.Status);

        _time.Advance(TimeSpan.FromHours(25));
        _connectivity.NetworkAccess.Returns(NetworkAccess.None);

        await service.CheckForUpdateAsync();
        Assert.AreEqual(AppUpdateStatus.Unknown, service.Status);

        var restarted = CreateService();
        await restarted.CheckForUpdateAsync();
        Assert.AreEqual(AppUpdateStatus.Unknown, restarted.Status);
    }

    [TestMethod]
    public async Task CheckForUpdateAsync_UntrustedCachedReleaseUrl_IsIgnored()
    {
        _preferences.Set(AppUpdateService.LatestTagKey, "v2026.12.12");
        _preferences.Set(AppUpdateService.LatestUrlKey, "https://evil.example/steven777400/traxxer/releases/tag/v2026.12.12");

        var service = CreateService();
        await service.CheckForUpdateAsync();

        Assert.IsNull(service.AvailableUpdate);
        Assert.AreEqual(AppUpdateStatus.Unknown, service.Status);
    }

    [TestMethod]
    public void Constructor_DoesNotAccessPreferences()
    {
        var trackingPreferences = new TrackingPreferences(_preferences);

        var service = new AppUpdateService(
            _client,
            _appInfo,
            _connectivity,
            trackingPreferences,
            _dialogs,
            _launcher,
            _time,
            _options);

        Assert.IsNull(service.AvailableUpdate);
        Assert.AreEqual(AppUpdateStatus.Unknown, service.Status);
        Assert.IsEmpty(trackingPreferences.Accesses);
    }

    [TestMethod]
    public void CheckForUpdateAsync_AccessesPreferencesOffCallingThreadAndRaisesCallbacksOnCallerContext()
    {
        var release = new LatestRelease("v2026.12.12", new Version(2026, 12, 12, 0), ReleasePageV12);
        _client.GetLatestReleaseAsync(Arg.Any<CancellationToken>()).Returns(release);

        var trackingPreferences = new TrackingPreferences(_preferences);
        int uiThreadId = -1;
        int? eventThreadId = null;
        int? dialogThreadId = null;
        int? launcherThreadId = null;

        _dialogs.ShowConfirmationAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
            .Returns(_ =>
            {
                dialogThreadId = Environment.CurrentManagedThreadId;
                return Task.FromResult(true);
            });
        _launcher.TryOpenAsync(ReleasePageV12)
            .Returns(_ =>
            {
                launcherThreadId = Environment.CurrentManagedThreadId;
                return Task.FromResult(true);
            });

        var prompted = RunOnSingleThreadContext(() =>
        {
            uiThreadId = Environment.CurrentManagedThreadId;
            var service = new AppUpdateService(
                _client,
                _appInfo,
                _connectivity,
                trackingPreferences,
                _dialogs,
                _launcher,
                _time,
                _options);
            service.AvailableUpdateChanged += (_, _) => eventThreadId = Environment.CurrentManagedThreadId;
            return service.CheckForUpdateAsync();
        });

        Assert.IsTrue(prompted);
        Assert.IsNotEmpty(trackingPreferences.Accesses);
        foreach (var access in trackingPreferences.Accesses)
        {
            Assert.IsTrue(access.IsThreadPoolThread, "IPreferences must be accessed on a thread-pool thread.");
            Assert.AreNotEqual(uiThreadId, access.ThreadId, "IPreferences must not be accessed on the UI thread.");
        }

        Assert.AreEqual(uiThreadId, eventThreadId);
        Assert.AreEqual(uiThreadId, dialogThreadId);
        Assert.AreEqual(uiThreadId, launcherThreadId);
    }

    static T RunOnSingleThreadContext<T>(Func<Task<T>> action)
    {
        Exception? failure = null;
        T result = default!;

        var thread = new Thread(() =>
        {
            using var context = new SingleThreadSynchronizationContext();
            SynchronizationContext.SetSynchronizationContext(context);
            try
            {
                var task = action();
                task.ContinueWith(_ => context.Complete(), TaskScheduler.Default);
                context.RunPump();
                result = task.GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(null);
            }
        });

        thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(10)), "Timed out waiting for single-thread pump.");

        if (failure is not null)
            throw failure;

        return result;
    }

    sealed class SingleThreadSynchronizationContext : SynchronizationContext, IDisposable
    {
        readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = [];

        public override void Post(SendOrPostCallback d, object? state) => _queue.Add((d, state));

        public void Complete() => _queue.CompleteAdding();

        public void RunPump()
        {
            foreach (var (callback, state) in _queue.GetConsumingEnumerable())
                callback(state);
        }

        public void Dispose() => _queue.Dispose();
    }

    sealed class TrackingPreferences(IPreferences inner) : IPreferences
    {
        public ConcurrentQueue<(int ThreadId, bool IsThreadPoolThread)> Accesses { get; } = new();

        void Record() => Accesses.Enqueue((Environment.CurrentManagedThreadId, Thread.CurrentThread.IsThreadPoolThread));

        public bool ContainsKey(string key, string? sharedName = null)
        {
            Record();
            return inner.ContainsKey(key, sharedName);
        }

        public void Remove(string key, string? sharedName = null)
        {
            Record();
            inner.Remove(key, sharedName);
        }

        public void Clear(string? sharedName = null)
        {
            Record();
            inner.Clear(sharedName);
        }

        public void Set<T>(string key, T value, string? sharedName = null)
        {
            Record();
            inner.Set(key, value, sharedName);
        }

        public T Get<T>(string key, T defaultValue, string? sharedName = null)
        {
            Record();
            return inner.Get(key, defaultValue, sharedName);
        }
    }
}
