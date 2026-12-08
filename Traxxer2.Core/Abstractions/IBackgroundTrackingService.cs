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

    /// <summary>Leaves background mode. Safe to call when not started.</summary>
    void Stop();
}
