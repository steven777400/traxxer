using Microsoft.Maui.Devices.Sensors;

namespace Traxxer2.Core.Tracking;

/// <summary>
/// Orchestrates recording a walk: confirming a starting fix, listening for updates, filtering them into a
/// <see cref="TrackingSession"/>, and cleaning up. All members must be used from the UI thread.
/// </summary>
public interface ITrackingService
{
    TrackingState State { get; }

    /// <summary>The current (or most recent) session. Never null; replaced with a fresh one on each start.</summary>
    TrackingSession Session { get; }

    event EventHandler? StateChanged;

    /// <summary>Raised once an accurate starting fix has been obtained, before updates are started.</summary>
    event EventHandler<Location>? StartLocationConfirmed;

    /// <summary>Raised when a fix passes accuracy filtering, so the position marker should move.</summary>
    event EventHandler<Location>? PositionUpdated;

    /// <summary>Raised when the session was reset or its track/distance changed.</summary>
    event EventHandler? TrackUpdated;

    /// <summary>Raised when location updates fail mid-walk. Tracking has already been stopped.</summary>
    event EventHandler<GeolocationError>? ListeningFailed;

    /// <summary>Raised whenever a walk ends, however it ends. Subscribe here to persist or export walks.</summary>
    event EventHandler<WalkSummary>? WalkFinished;

    /// <summary>One-off "where am I": a fresh fix, falling back to the last known location.</summary>
    /// <exception cref="Microsoft.Maui.ApplicationModel.FeatureNotSupportedException"/>
    /// <exception cref="Microsoft.Maui.ApplicationModel.FeatureNotEnabledException"/>
    /// <exception cref="Microsoft.Maui.ApplicationModel.PermissionException"/>
    Task<Location?> GetCurrentLocationAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Starts a walk. Platform location exceptions propagate after the service has returned to
    /// <see cref="TrackingState.Idle"/>.
    /// </summary>
    Task<StartResult> StartAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Resumes a saved walk from the current location, behaving like <see cref="StartAsync"/> otherwise. The new fixes
    /// extend <paramref name="walk"/>; the way from its last point to the current location, and the time in between,
    /// are not counted. <see cref="WalkFinished"/> then reports the whole walk under its original id, so saving it
    /// replaces the stored one.
    /// </summary>
    Task<StartResult> ResumeAsync(WalkSummary walk, CancellationToken cancellationToken = default);

    /// <summary>Ends the walk. Safe to call when not tracking.</summary>
    void Stop();
}
