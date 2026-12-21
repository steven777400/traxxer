using Microsoft.Maui.ApplicationModel;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Traxxer2.Core.Abstractions;
using Traxxer2.Core.Messaging;
using Traxxer2.Core.Navigation;
using Traxxer2.Core.Updates;
using Traxxer2.Core.ViewModels;

namespace Traxxer2.Core.Tests.ViewModels;

[TestClass]
public class AboutPageViewModelTests
{
    readonly INavigationService _navigation = Substitute.For<INavigationService>();
    readonly IAppInfo _appInfo = Substitute.For<IAppInfo>();
    readonly ILauncher _launcher = Substitute.For<ILauncher>();
    readonly IDialogService _dialogs = Substitute.For<IDialogService>();
    readonly AboutPageViewModel _vm;

    public AboutPageViewModelTests()
    {
        _appInfo.Name.Returns("Traxxer");
        _appInfo.VersionString.Returns("2026.12.11");
        _appInfo.BuildString.Returns("1021742");
        _navigation.NavigateToAsync(Arg.Any<string>()).Returns(Task.CompletedTask);
        _launcher.TryOpenAsync(Arg.Any<Uri>()).Returns(true);
        _dialogs.ShowAlertAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>()).Returns(Task.CompletedTask);

        _vm = new AboutPageViewModel(_navigation, _appInfo, _launcher, _dialogs);
    }

    // ---------------------------------------------------------------- Construction & content

    [TestMethod]
    public void Constructor_NullNavigation_Throws() =>
        Assert.Throws<ArgumentNullException>(() => new AboutPageViewModel(null!, _appInfo, _launcher, _dialogs));

    [TestMethod]
    public void Constructor_NullAppInfo_Throws() =>
        Assert.Throws<ArgumentNullException>(() => new AboutPageViewModel(_navigation, null!, _launcher, _dialogs));

    [TestMethod]
    public void Constructor_NullLauncher_Throws() =>
        Assert.Throws<ArgumentNullException>(() => new AboutPageViewModel(_navigation, _appInfo, null!, _dialogs));

    [TestMethod]
    public void Constructor_NullDialogs_Throws() =>
        Assert.Throws<ArgumentNullException>(() => new AboutPageViewModel(_navigation, _appInfo, _launcher, null!));

    [TestMethod]
    public void Properties_ExposeAppInfoDescriptionAiNoticeAndLinks()
    {
        Assert.AreEqual("Traxxer", _vm.AppName);
        Assert.AreEqual("Version 2026.12.11 (build 1021742)", _vm.VersionText);
        Assert.IsFalse(string.IsNullOrWhiteSpace(_vm.Description));
        StringAssert.Contains(_vm.AiGeneratedNotice, "AI generated");
        Assert.AreEqual("https://github.com/steven777400/traxxer", _vm.GitHubUrl);
        Assert.AreEqual("https://github.com/steven777400/traxxer/blob/main/PlayStore/privacy.md", _vm.PrivacyPolicyUrl);
        Assert.AreEqual("traxxer@kolls.net", _vm.ContactEmail);
        Assert.AreEqual(AboutMessages.Attribution, _vm.Attribution);
    }

    [TestMethod]
    public void Constructor_BlankAppName_FallsBackToTraxxer()
    {
        var appInfo = Substitute.For<IAppInfo>();
        appInfo.Name.Returns(" ");
        appInfo.VersionString.Returns("1.0");
        appInfo.BuildString.Returns(string.Empty);

        var vm = new AboutPageViewModel(_navigation, appInfo, _launcher, _dialogs);

        Assert.AreEqual("Traxxer", vm.AppName);
        Assert.AreEqual("Version 1.0", vm.VersionText);
    }

    [TestMethod]
    public void Constructor_MissingVersionAndBuild_ShowsUnknownVersion()
    {
        var appInfo = Substitute.For<IAppInfo>();
        appInfo.Name.Returns("Traxxer");
        appInfo.VersionString.Returns(string.Empty);
        appInfo.BuildString.Returns(string.Empty);

        var vm = new AboutPageViewModel(_navigation, appInfo, _launcher, _dialogs);

        Assert.AreEqual("Version unknown", vm.VersionText);
    }

    // ---------------------------------------------------------------- Close

    [TestMethod]
    public async Task CloseCommand_NavigatesBack()
    {
        await _vm.CloseCommand.ExecuteAsync(null);

        await _navigation.Received(1).NavigateToAsync(AppRoutes.Back);
    }

    [TestMethod]
    public async Task CloseCommand_WhileAlreadyClosing_IgnoresSecondTap()
    {
        var navigation = new TaskCompletionSource();
        _navigation.NavigateToAsync(AppRoutes.Back).Returns(navigation.Task);

        var first = _vm.CloseCommand.ExecuteAsync(null);
        await _vm.CloseCommand.ExecuteAsync(null);

        navigation.SetResult();
        await first;

        await _navigation.Received(1).NavigateToAsync(AppRoutes.Back);
    }

    // ---------------------------------------------------------------- Links

    [TestMethod]
    public async Task OpenGitHubCommand_LaunchesTheGitHubRepositoryUrl()
    {
        await _vm.OpenGitHubCommand.ExecuteAsync(null);

        await _launcher.Received(1).TryOpenAsync(new Uri("https://github.com/steven777400/traxxer"));
        await _dialogs.DidNotReceive().ShowAlertAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>());
    }

    [TestMethod]
    public async Task OpenPrivacyPolicyCommand_LaunchesThePrivacyPolicyUrl()
    {
        await _vm.OpenPrivacyPolicyCommand.ExecuteAsync(null);

        await _launcher.Received(1).TryOpenAsync(new Uri("https://github.com/steven777400/traxxer/blob/main/PlayStore/privacy.md"));
        await _dialogs.DidNotReceive().ShowAlertAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>());
    }

    [TestMethod]
    public async Task OpenContactEmailCommand_LaunchesMailtoLink()
    {
        await _vm.OpenContactEmailCommand.ExecuteAsync(null);

        await _launcher.Received(1).TryOpenAsync(new Uri("mailto:traxxer@kolls.net"));
        await _dialogs.DidNotReceive().ShowAlertAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>());
    }

    [TestMethod]
    public async Task OpenGitHubCommand_WhenLauncherReturnsFalse_ShowsAlert()
    {
        _launcher.TryOpenAsync(Arg.Any<Uri>()).Returns(false);

        await _vm.OpenGitHubCommand.ExecuteAsync(null);

        var expected = AboutMessages.LinkOpenFailed(AboutMessages.GitHubUrl);
        await _dialogs.Received(1).ShowAlertAsync(expected.Title, expected.Body, Arg.Any<string>());
    }

    [TestMethod]
    public async Task OpenContactEmailCommand_WhenLauncherThrows_ShowsAlertInsteadOfCrashing()
    {
        _launcher.TryOpenAsync(Arg.Any<Uri>()).ThrowsAsync(new InvalidOperationException("No mail app"));

        await _vm.OpenContactEmailCommand.ExecuteAsync(null);

        var expected = AboutMessages.LinkOpenFailed(AboutMessages.ContactEmail);
        await _dialogs.Received(1).ShowAlertAsync(expected.Title, expected.Body, Arg.Any<string>());
    }

    // ---------------------------------------------------------------- Update flag & link

    [TestMethod]
    public async Task UpdateFlag_WhenNoUpdateAvailable_IsHiddenAndCommandDoesNothing()
    {
        Assert.IsFalse(_vm.IsUpdateAvailable);
        Assert.IsFalse(_vm.IsUpToDate);
        Assert.AreEqual(string.Empty, _vm.UpdateFlagText);
        Assert.AreEqual(string.Empty, _vm.UpdateLinkText);
        Assert.AreEqual(string.Empty, _vm.UpToDateText);

        await _vm.OpenUpdateReleaseCommand.ExecuteAsync(null);

        await _launcher.DidNotReceiveWithAnyArgs().TryOpenAsync(default(Uri)!);
    }

    [TestMethod]
    public async Task UpdateFlag_WhenUpdateAvailableAtConstruction_ShowsFlagAndOpensReleasePage()
    {
        var releaseUri = new Uri("https://github.com/steven777400/traxxer/releases/tag/v2026.12.12");
        var release = new LatestRelease("v2026.12.12", new Version(2026, 12, 12, 0), releaseUri);
        var updates = Substitute.For<IAppUpdateService>();
        updates.Status.Returns(AppUpdateStatus.UpdateAvailable);
        updates.AvailableUpdate.Returns(release);

        using var vm = new AboutPageViewModel(_navigation, _appInfo, _launcher, _dialogs, updates);

        Assert.IsTrue(vm.IsUpdateAvailable);
        Assert.IsFalse(vm.IsUpToDate);
        Assert.AreEqual(UpdateMessages.AboutFlagText("v2026.12.12"), vm.UpdateFlagText);
        Assert.AreEqual(UpdateMessages.AboutLinkText, vm.UpdateLinkText);
        Assert.AreEqual(string.Empty, vm.UpToDateText);

        await vm.OpenUpdateReleaseCommand.ExecuteAsync(null);

        await _launcher.Received(1).TryOpenAsync(releaseUri);
        await _dialogs.DidNotReceive().ShowAlertAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>());
    }

    [TestMethod]
    public void UpdateStatus_WhenUpToDateAtConstruction_ShowsUpToDateAndHidesUpdateFlag()
    {
        var updates = Substitute.For<IAppUpdateService>();
        updates.Status.Returns(AppUpdateStatus.UpToDate);
        updates.AvailableUpdate.Returns((LatestRelease?)null);

        using var vm = new AboutPageViewModel(_navigation, _appInfo, _launcher, _dialogs, updates);

        Assert.IsFalse(vm.IsUpdateAvailable);
        Assert.IsTrue(vm.IsUpToDate);
        Assert.AreEqual(UpdateMessages.AboutUpToDateText, vm.UpToDateText);
        Assert.AreEqual(string.Empty, vm.UpdateFlagText);
        Assert.AreEqual(string.Empty, vm.UpdateLinkText);
    }

    [TestMethod]
    public void UpdateStatus_WhenUnknownAtConstruction_HidesBothBanners()
    {
        var updates = Substitute.For<IAppUpdateService>();
        updates.Status.Returns(AppUpdateStatus.Unknown);
        updates.AvailableUpdate.Returns((LatestRelease?)null);

        using var vm = new AboutPageViewModel(_navigation, _appInfo, _launcher, _dialogs, updates);

        Assert.IsFalse(vm.IsUpdateAvailable);
        Assert.IsFalse(vm.IsUpToDate);
        Assert.AreEqual(string.Empty, vm.UpToDateText);
    }

    [TestMethod]
    public void UpdateStatus_WhenStatusChangesToUpToDate_UpdatesBoundProperties()
    {
        var updates = Substitute.For<IAppUpdateService>();
        updates.Status.Returns(AppUpdateStatus.Unknown);
        updates.AvailableUpdate.Returns((LatestRelease?)null);

        using var vm = new AboutPageViewModel(_navigation, _appInfo, _launcher, _dialogs, updates);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        Assert.IsFalse(vm.IsUpToDate);
        Assert.IsFalse(vm.IsUpdateAvailable);

        updates.Status.Returns(AppUpdateStatus.UpToDate);
        updates.AvailableUpdateChanged += Raise.Event();

        Assert.IsTrue(vm.IsUpToDate);
        Assert.IsFalse(vm.IsUpdateAvailable);
        Assert.AreEqual(UpdateMessages.AboutUpToDateText, vm.UpToDateText);
        CollectionAssert.Contains(changed, nameof(AboutPageViewModel.IsUpToDate));
        CollectionAssert.Contains(changed, nameof(AboutPageViewModel.UpToDateText));
    }

    [TestMethod]
    public void UpdateFlag_WhenAvailableUpdateChanges_UpdatesBoundProperties()
    {
        var releaseUri = new Uri("https://github.com/steven777400/traxxer/releases/tag/v2026.12.13");
        var release = new LatestRelease("v2026.12.13", new Version(2026, 12, 13, 0), releaseUri);
        var updates = Substitute.For<IAppUpdateService>();
        updates.Status.Returns(AppUpdateStatus.Unknown);
        updates.AvailableUpdate.Returns((LatestRelease?)null);

        using var vm = new AboutPageViewModel(_navigation, _appInfo, _launcher, _dialogs, updates);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        Assert.IsFalse(vm.IsUpdateAvailable);
        Assert.IsFalse(vm.IsUpToDate);

        updates.Status.Returns(AppUpdateStatus.UpdateAvailable);
        updates.AvailableUpdate.Returns(release);
        updates.AvailableUpdateChanged += Raise.Event();

        Assert.IsTrue(vm.IsUpdateAvailable);
        Assert.IsFalse(vm.IsUpToDate);
        Assert.AreEqual(UpdateMessages.AboutFlagText("v2026.12.13"), vm.UpdateFlagText);
        Assert.AreEqual(UpdateMessages.AboutLinkText, vm.UpdateLinkText);
        CollectionAssert.Contains(changed, nameof(AboutPageViewModel.IsUpdateAvailable));
        CollectionAssert.Contains(changed, nameof(AboutPageViewModel.UpdateFlagText));
        CollectionAssert.Contains(changed, nameof(AboutPageViewModel.UpdateLinkText));
    }

    [TestMethod]
    public async Task OpenUpdateReleaseCommand_WhenLauncherReturnsFalse_ShowsAlert()
    {
        var releaseUri = new Uri("https://github.com/steven777400/traxxer/releases/tag/v2026.12.12");
        var release = new LatestRelease("v2026.12.12", new Version(2026, 12, 12, 0), releaseUri);
        var updates = Substitute.For<IAppUpdateService>();
        updates.Status.Returns(AppUpdateStatus.UpdateAvailable);
        updates.AvailableUpdate.Returns(release);
        _launcher.TryOpenAsync(releaseUri).Returns(false);

        using var vm = new AboutPageViewModel(_navigation, _appInfo, _launcher, _dialogs, updates);

        await vm.OpenUpdateReleaseCommand.ExecuteAsync(null);

        var expected = AboutMessages.LinkOpenFailed(releaseUri.AbsoluteUri);
        await _dialogs.Received(1).ShowAlertAsync(expected.Title, expected.Body, Arg.Any<string>());
    }

    [TestMethod]
    public void Dispose_UnsubscribesFromUpdateService()
    {
        var releaseUri = new Uri("https://github.com/steven777400/traxxer/releases/tag/v2026.12.14");
        var release = new LatestRelease("v2026.12.14", new Version(2026, 12, 14, 0), releaseUri);
        var updates = Substitute.For<IAppUpdateService>();
        updates.Status.Returns(AppUpdateStatus.Unknown);
        updates.AvailableUpdate.Returns((LatestRelease?)null);

        var vm = new AboutPageViewModel(_navigation, _appInfo, _launcher, _dialogs, updates);
        vm.Dispose();

        updates.Status.Returns(AppUpdateStatus.UpdateAvailable);
        updates.AvailableUpdate.Returns(release);
        updates.AvailableUpdateChanged += Raise.Event();

        Assert.IsFalse(vm.IsUpdateAvailable);
        Assert.IsFalse(vm.IsUpToDate);
    }
}
