using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Networking;
using Microsoft.Maui.Storage;
using Traxxer2.Core.Abstractions;
using Traxxer2.Core.Messaging;

namespace Traxxer2.Core.Updates;

/// <summary>
/// Periodically checks GitHub Releases for a newer immutable release tag and prompts the user at most once per tag to
/// open its GitHub release page. Network failures and offline launches are ignored silently. Must be called from the
/// UI thread because it displays confirmation dialogs and launches external links.
/// </summary>
public sealed class AppUpdateService : IAppUpdateService
{
    /// <summary>Preference key storing the UTC ticks of the last successful release check.</summary>
    public const string LastCheckedUtcTicksKey = "updates.last_checked_utc_ticks";

    /// <summary>Preference key storing the immutable release tag the user was last prompted about.</summary>
    public const string PromptedTagKey = "updates.prompted_tag";

    /// <summary>Preference key storing the most recently discovered release tag.</summary>
    public const string LatestTagKey = "updates.latest_tag";

    /// <summary>Preference key storing the release page URL of the most recently discovered release.</summary>
    public const string LatestUrlKey = "updates.latest_url";

    readonly ILatestReleaseClient _releaseClient;
    readonly IAppInfo _appInfo;
    readonly IConnectivity _connectivity;
    readonly IPreferences _preferences;
    readonly IDialogService _dialogs;
    readonly ILauncher _launcher;
    readonly TimeProvider _time;
    readonly AppUpdateOptions _options;

    int _isChecking;
    AppUpdateStatus _status;
    LatestRelease? _availableUpdate;

    public AppUpdateStatus Status => _status;

    public LatestRelease? AvailableUpdate => _availableUpdate;

    public event EventHandler? AvailableUpdateChanged;

    public AppUpdateService(
        ILatestReleaseClient releaseClient,
        IAppInfo appInfo,
        IConnectivity connectivity,
        IPreferences preferences,
        IDialogService dialogs,
        ILauncher launcher,
        TimeProvider time,
        AppUpdateOptions options)
    {
        ArgumentNullException.ThrowIfNull(releaseClient);
        ArgumentNullException.ThrowIfNull(appInfo);
        ArgumentNullException.ThrowIfNull(connectivity);
        ArgumentNullException.ThrowIfNull(preferences);
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(launcher);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(options);

        _releaseClient = releaseClient;
        _appInfo = appInfo;
        _connectivity = connectivity;
        _preferences = preferences;
        _dialogs = dialogs;
        _launcher = launcher;
        _time = time;
        _options = options;
    }

    public async Task<bool> CheckForUpdateAsync(CancellationToken cancellationToken = default)
    {
        if (Interlocked.CompareExchange(ref _isChecking, 1, 0) != 0)
            return false;

        try
        {
            if (!ReleaseTagParser.TryParseVersion(_appInfo.VersionString, out var currentVersion))
                return false;

            var now = _time.GetUtcNow();

            // Preferences touches Android SharedPreferences on disk; keep every IPreferences call off the UI thread.
            var (cachedRelease, isWithinCheckInterval) = await Task.Run(
                () => (LoadCachedRelease(), IsWithinCheckInterval(now)),
                cancellationToken);

            if (cachedRelease is not null && cachedRelease.Version > currentVersion)
                SetUpdateState(AppUpdateStatus.UpdateAvailable, cachedRelease);
            else if (isWithinCheckInterval && cachedRelease is not null)
                SetUpdateState(AppUpdateStatus.UpToDate, null);
            else
                SetUpdateState(AppUpdateStatus.Unknown, null);

            if (isWithinCheckInterval)
                return false;

            if (_connectivity.NetworkAccess != NetworkAccess.Internet)
                return false;

            var latest = await _releaseClient.GetLatestReleaseAsync(cancellationToken);
            if (latest is null)
                return false;

            var isNewer = latest.Version > currentVersion;
            var shouldPrompt = await Task.Run(() =>
            {
                _preferences.Set(LastCheckedUtcTicksKey, _time.GetUtcNow().UtcTicks);
                _preferences.Set(LatestTagKey, latest.Tag);
                _preferences.Set(LatestUrlKey, latest.ReleasePageUri.AbsoluteUri);

                if (!isNewer)
                    return false;

                var promptedTag = _preferences.Get(PromptedTagKey, string.Empty);
                if (string.Equals(promptedTag, latest.Tag, StringComparison.OrdinalIgnoreCase))
                    return false;

                // Record before showing the dialog so tapping "View release" (or closing the app mid-prompt) never
                // re-prompts for the same immutable tag.
                _preferences.Set(PromptedTagKey, latest.Tag);
                return true;
            });

            SetUpdateState(
                isNewer ? AppUpdateStatus.UpdateAvailable : AppUpdateStatus.UpToDate,
                isNewer ? latest : null);

            if (!shouldPrompt)
                return false;

            var message = UpdateMessages.UpdateAvailable(latest.Tag, _appInfo.VersionString);
            var openReleasePage = await _dialogs.ShowConfirmationAsync(
                message.Title,
                message.Body,
                UpdateMessages.OpenReleasePageAction,
                UpdateMessages.DismissAction);

            if (openReleasePage)
                await OpenReleasePageAsync(latest.ReleasePageUri);

            return true;
        }
        finally
        {
            Volatile.Write(ref _isChecking, 0);
        }
    }

    bool IsWithinCheckInterval(DateTimeOffset now)
    {
        if (_options.CheckInterval <= TimeSpan.Zero)
            return false;

        var lastCheckedTicks = _preferences.Get(LastCheckedUtcTicksKey, 0L);
        if (lastCheckedTicks <= 0)
            return false;

        var lastChecked = new DateTimeOffset(lastCheckedTicks, TimeSpan.Zero);
        return now >= lastChecked && now - lastChecked < _options.CheckInterval;
    }

    LatestRelease? LoadCachedRelease()
    {
        var cachedUrl = _preferences.Get(LatestUrlKey, string.Empty);
        if (!Uri.TryCreate(cachedUrl, UriKind.Absolute, out var uri))
            return null;

        if (!ReleaseTagParser.TryParseRedirect(_options.LatestReleaseUri, uri, out var release))
            return null;

        var cachedTag = _preferences.Get(LatestTagKey, string.Empty);
        if (!string.IsNullOrWhiteSpace(cachedTag) &&
            !string.Equals(cachedTag, release.Tag, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return release;
    }

    void SetUpdateState(AppUpdateStatus status, LatestRelease? update)
    {
        if (_status == status && Equals(_availableUpdate, update))
            return;

        _status = status;
        _availableUpdate = update;
        AvailableUpdateChanged?.Invoke(this, EventArgs.Empty);
    }

    async Task OpenReleasePageAsync(Uri releasePageUri)
    {
        bool opened;
        try
        {
            opened = await _launcher.TryOpenAsync(releasePageUri);
        }
        catch
        {
            opened = false;
        }

        if (!opened)
        {
            var failed = AboutMessages.LinkOpenFailed(releasePageUri.AbsoluteUri);
            await _dialogs.ShowAlertAsync(failed.Title, failed.Body);
        }
    }
}
