using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Abstractions;

namespace Traxxer2.Core.Tests.Fakes;

/// <summary>
/// Scriptable <see cref="ILocationService"/>. Queue results for <see cref="GetLocationAsync"/> and raise
/// events manually. Hand-written (rather than a mock) because event sequences read more clearly this way.
/// </summary>
public sealed class FakeLocationService : ILocationService
{
    readonly Queue<Location?> _queuedLocations = new();

    public bool IsListening { get; private set; }

    public event EventHandler<Location>? LocationChanged;
    public event EventHandler<GeolocationError>? ListeningFailed;

    /// <summary>Returned by <see cref="GetLocationAsync"/> once the queue is empty.</summary>
    public Location? DefaultLocation { get; set; }

    public Location? LastKnownLocation { get; set; }

    public bool StartListeningResult { get; set; } = true;

    public Exception? GetLocationException { get; set; }

    public Exception? StartListeningException { get; set; }

    public List<TimeSpan> RequestedTimeouts { get; } = [];

    public int GetLastKnownLocationCalls { get; private set; }

    public int StartListeningCalls { get; private set; }

    public TimeSpan? RequestedListeningInterval { get; private set; }

    public int StopListeningCalls { get; private set; }

    public int LocationChangedSubscriberCount => LocationChanged?.GetInvocationList().Length ?? 0;

    public int ListeningFailedSubscriberCount => ListeningFailed?.GetInvocationList().Length ?? 0;

    public void EnqueueLocations(params Location?[] locations)
    {
        foreach (var location in locations)
            _queuedLocations.Enqueue(location);
    }

    public void RaiseLocation(Location location) => LocationChanged?.Invoke(this, location);

    public void RaiseListeningFailed(GeolocationError error) => ListeningFailed?.Invoke(this, error);

    public Task<Location?> GetLocationAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        RequestedTimeouts.Add(timeout);

        if (GetLocationException is not null)
            throw GetLocationException;

        return Task.FromResult(_queuedLocations.Count > 0 ? _queuedLocations.Dequeue() : DefaultLocation);
    }

    public Task<Location?> GetLastKnownLocationAsync()
    {
        GetLastKnownLocationCalls++;
        return Task.FromResult(LastKnownLocation);
    }

    public Task<bool> StartListeningAsync(TimeSpan minimumInterval)
    {
        StartListeningCalls++;
        RequestedListeningInterval = minimumInterval;

        if (StartListeningException is not null)
            throw StartListeningException;

        IsListening = StartListeningResult;
        return Task.FromResult(StartListeningResult);
    }

    public void StopListening()
    {
        StopListeningCalls++;
        IsListening = false;
    }
}
