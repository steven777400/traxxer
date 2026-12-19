namespace Traxxer2.Core.Abstractions;

/// <summary>
/// Keeps the app alive while a walk is being tracked, so recording continues when the app is backgrounded or its
/// UI is closed. Implementations own all platform specifics (e.g. an Android foreground service with an ongoing
/// notification) and must never throw: if background mode cannot be entered, tracking simply continues without it.
/// </summary>
public interface IBackgroundTrackingService
{
    /// <summary>Enters background mode. Called on the UI thread once a walk has started.</summary>
    void Start();

    /// <summary>
    /// Refreshes the ongoing notification immediately when live tracking state changes. Safe to call when not started.
    /// </summary>
    void Refresh();

    /// <summary>Leaves background mode immediately. Safe to call when not started.</summary>
    void Stop();

    /// <summary>
    /// Leaves background mode after <paramref name="delay"/>, unless <see cref="Start"/> or <see cref="Stop"/> is
    /// called first. Keeps the foreground service alive briefly after an automatic stop so completion alerts (such as
    /// vibration while the screen is off) finish before the app drops out of foreground-service state.
    /// </summary>
    void StopAfter(TimeSpan delay);
}
