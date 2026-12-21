namespace Traxxer2.Core.Updates;

/// <summary>Outcome of the latest check against GitHub Releases.</summary>
public enum AppUpdateStatus
{
    /// <summary>No update check has completed yet, or the check failed or could not run.</summary>
    Unknown,

    /// <summary>The installed version is the same as or newer than the latest published release.</summary>
    UpToDate,

    /// <summary>A published release newer than the installed version is available.</summary>
    UpdateAvailable,
}
