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

    /// <summary>
    /// When true, returning to the walk's starting point stops tracking automatically. Reset to true at the start of
    /// each walk (and each resumed walk), so turning it off affects only the walk in progress.
    /// </summary>
    bool AutoStopOnReturn { get; set; }

    /// <summary>
    /// True while the user has the return-to-start path turned on for the walk in progress, so the background
    /// notification includes the estimated return time. Reset to false when a walk starts or ends.
    /// </summary>
    bool IsReturnToStartActive { get; set; }

    event EventHandler? StateChanged;

    /// <summary>Raised once an accurate starting fix has been obtained, right before tracking begins.</summary>
    event EventHandler<Location>? StartLocationConfirmed;

    /// <summary>Raised when a fix passes accuracy filtering, so the position marker should move.</summary>
    event EventHandler<Location>? PositionUpdated;

    /// <summary>Raised when the session was reset or its track/distance changed.</summary>
    event EventHandler? TrackUpdated;

    /// <summary>Raised when location updates fail mid-walk. Tracking has already been stopped.</summary>
    event EventHandler<GeolocationError>? ListeningFailed;

    /// <summary>Raised whenever a walk ends, however it ends. Subscribe here to persist or export walks.</summary>
    event EventHandler<WalkSummary>? WalkFinished;

    /// <summary>
    /// Raised right after <see cref="WalkFinished"/> when the walk was stopped automatically because the user returned
    /// to the start. Tracking has already been stopped.
    /// </summary>
    event EventHandler<WalkSummary>? AutoStopped;

    /// <summary>One-off "where am I": a fresh fix, falling back to the last known location.</summary>
    /// <exception cref="Microsoft.Maui.ApplicationModel.FeatureNotSupportedException"/>
    /// <exception cref="Microsoft.Maui.ApplicationModel.FeatureNotEnabledException"/>
    /// <exception cref="Microsoft.Maui.ApplicationModel.PermissionException"/>
    Task<Location?> GetCurrentLocationAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Begins listening for location updates while idle so the GPS receiver stays warm and a fresh fix is ready when
    /// a walk starts. Safe to call repeatedly or while a walk is already under way.
    /// </summary>
    Task StartWarmupAsync();

    /// <summary>
    /// Stops idle GPS pre-warming so location updates do not run while the app is not visible. Does not affect an
    /// active walk.
    /// </summary>
    void StopWarmup();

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
