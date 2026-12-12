using Microsoft.Extensions.Time.Testing;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Networking;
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

        await service.CheckForUpdateAsync();

        Assert.AreEqual(release, service.AvailableUpdate);
        Assert.AreEqual(1, changedCount);

        // A fresh service instance (next app launch within the throttle window) immediately knows about the update.
        var restarted = CreateService();
        Assert.AreEqual(release, restarted.AvailableUpdate);
    }

    [TestMethod]
    public async Task Constructor_CachedReleaseNowInstalled_HidesAvailableUpdate()
    {
        var release = new LatestRelease("v2026.12.12", new Version(2026, 12, 12, 0), ReleasePageV12);
        _client.GetLatestReleaseAsync(Arg.Any<CancellationToken>()).Returns(release);

        var service = CreateService();
        await service.CheckForUpdateAsync();
        Assert.AreEqual(release, service.AvailableUpdate);

        // After installing 2026.12.12, the cached v2026.12.12 release is no longer newer.
        _appInfo.VersionString.Returns("2026.12.12");
        var upgraded = CreateService();
        Assert.IsNull(upgraded.AvailableUpdate);
    }

    [TestMethod]
    public void Constructor_UntrustedCachedReleaseUrl_IsIgnored()
    {
        _preferences.Set(AppUpdateService.LatestTagKey, "v2026.12.12");
        _preferences.Set(AppUpdateService.LatestUrlKey, "https://evil.example/steven777400/traxxer/releases/tag/v2026.12.12");

        var service = CreateService();

        Assert.IsNull(service.AvailableUpdate);
    }
}
