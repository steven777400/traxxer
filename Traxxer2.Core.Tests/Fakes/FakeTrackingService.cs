using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Tests.Fakes;

/// <summary>
/// Scriptable <see cref="ITrackingService"/> for view-model tests. Set the result properties to script outcomes
/// and call the Raise* methods to simulate the service notifying the view model.
/// </summary>
public sealed class FakeTrackingService : ITrackingService
{
    public FakeTrackingService(TrackingSession session) => Session = session;

    public TrackingState State { get; set; }

    public TrackingSession Session { get; }

    public bool AutoStopOnReturn { get; set; } = true;

    public bool IsReturnToStartActive { get; set; }

    public event EventHandler? StateChanged;

    public event EventHandler<Location>? StartLocationConfirmed;

    public event EventHandler<Location>? PositionUpdated;

    public event EventHandler? TrackUpdated;

    public event EventHandler<GeolocationError>? ListeningFailed;

    public event EventHandler<WalkSummary>? WalkFinished;

    public event EventHandler<WalkSummary>? AutoStopped;

    /// <summary>Returned by <see cref="GetCurrentLocationAsync"/> (null simulates "no location available").</summary>
    public Location? CurrentLocation { get; set; }

    /// <summary>Thrown by <see cref="GetCurrentLocationAsync"/> when set.</summary>
    public Exception? GetCurrentLocationException { get; set; }

    /// <summary>When set, <see cref="GetCurrentLocationAsync"/> does not complete until this task does.</summary>
    public Task? GetCurrentLocationGate { get; set; }

    public StartResult NextStartResult { get; set; } = StartResult.Started;

    /// <summary>Thrown by <see cref="StartAsync"/> when set.</summary>
    public Exception? StartException { get; set; }

    /// <summary>Thrown by <see cref="StartWarmupAsync"/> when set.</summary>
    public Exception? StartWarmupException { get; set; }

    public int GetCurrentLocationCalls { get; private set; }

    public int StartWarmupCalls { get; private set; }

    public int StopWarmupCalls { get; private set; }

    public int StartCalls { get; private set; }

    public int ResumeCalls { get; private set; }

    /// <summary>The walk passed to the latest <see cref="ResumeAsync"/> call.</summary>
    public WalkSummary? ResumedWalk { get; private set; }

    /// <summary>Runs inside <see cref="ResumeAsync"/>, so a test can raise the events the real service raises while resuming.</summary>
    public Action<WalkSummary>? OnResume { get; set; }

    public int StopCalls { get; private set; }

    /// <summary>True while any view model handler is still attached to any event.</summary>
    public bool HasSubscribers =>
        StateChanged is not null
        || StartLocationConfirmed is not null
        || PositionUpdated is not null
        || TrackUpdated is not null
        || ListeningFailed is not null
        || WalkFinished is not null
        || AutoStopped is not null;

    public async Task<Location?> GetCurrentLocationAsync(CancellationToken cancellationToken = default)
    {
        GetCurrentLocationCalls++;

        if (GetCurrentLocationGate is { } gate)
            await gate;

        return GetCurrentLocationException is { } exception
            ? throw exception
            : CurrentLocation;
    }

    public Task StartWarmupAsync()
    {
        StartWarmupCalls++;

        return StartWarmupException is { } exception
            ? Task.FromException(exception)
            : Task.CompletedTask;
    }

    public void StopWarmup() => StopWarmupCalls++;

    public Task<StartResult> StartAsync(CancellationToken cancellationToken = default)
    {
        StartCalls++;

        return StartException is { } exception
            ? Task.FromException<StartResult>(exception)
            : Task.FromResult(NextStartResult);
    }

    /// <summary>Scripted like <see cref="StartAsync"/>: it returns <see cref="NextStartResult"/> or throws <see cref="StartException"/>.</summary>
    public Task<StartResult> ResumeAsync(WalkSummary walk, CancellationToken cancellationToken = default)
    {
        ResumeCalls++;
        ResumedWalk = walk;
        OnResume?.Invoke(walk);

        return StartException is { } exception
            ? Task.FromException<StartResult>(exception)
            : Task.FromResult(NextStartResult);
    }

    public void Stop() => StopCalls++;

    /// <summary>Changes <see cref="State"/> and raises <see cref="StateChanged"/>.</summary>
    public void RaiseStateChanged(TrackingState state)
    {
        State = state;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void RaiseStartLocationConfirmed(Location location) => StartLocationConfirmed?.Invoke(this, location);

    public void RaisePositionUpdated(Location location) => PositionUpdated?.Invoke(this, location);

    public void RaiseTrackUpdated() => TrackUpdated?.Invoke(this, EventArgs.Empty);

    public void RaiseListeningFailed(GeolocationError error) => ListeningFailed?.Invoke(this, error);

    public void RaiseWalkFinished(WalkSummary walk) => WalkFinished?.Invoke(this, walk);

    public void RaiseAutoStopped(WalkSummary walk) => AutoStopped?.Invoke(this, walk);
}
