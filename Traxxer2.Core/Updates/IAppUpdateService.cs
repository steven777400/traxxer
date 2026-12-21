namespace Traxxer2.Core.Updates;

/// <summary>Checks for a newer GitHub release and prompts the user at most once per release tag.</summary>
public interface IAppUpdateService
{
    /// <summary>Current status of the update check (<see cref="AppUpdateStatus.Unknown"/> until a check succeeds or loads a valid cached result).</summary>
    AppUpdateStatus Status { get; }

    /// <summary>The newest known release that is newer than the installed version, or <c>null</c> when up to date or unknown.</summary>
    LatestRelease? AvailableUpdate { get; }

    /// <summary>Raised when <see cref="Status"/> or <see cref="AvailableUpdate"/> changes.</summary>
    event EventHandler? AvailableUpdateChanged;

    /// <summary>
    /// Checks for a newer release when online and due, prompting the user once per release tag to open its GitHub
    /// release page. Returns <c>true</c> if an update prompt was shown. Must be called from the UI thread.
    /// </summary>
    Task<bool> CheckForUpdateAsync(CancellationToken cancellationToken = default);
}
