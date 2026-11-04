using Traxxer2.Core.Abstractions;
using Traxxer2.Core.Messaging;
using Traxxer2.Core.Naming;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Persistence;

/// <summary>
/// Saves every walk that <see cref="ITrackingService"/> reports as finished. A failed save is retried once; if that
/// also fails the user is told through a notification (the UI may be closed while a walk ends in the background),
/// falling back to an alert when no notification can be shown. Must be created at startup so no walk is missed.
/// Each walk that is stored is announced through <see cref="WalkSaved"/>.
/// </summary>
public sealed class WalkPersistenceService : IWalkSavedSource, IDisposable
{
    const int MaxSaveAttempts = 2;

    readonly ITrackingService _tracking;
    readonly IWalkRepository _repository;
    readonly IUserNotificationService _notifications;
    readonly IDialogService _dialogs;
    readonly WalkPersistenceOptions _options;
    readonly TimeProvider _timeProvider;

    bool _disposed;

    public WalkPersistenceService(
        ITrackingService tracking,
        IWalkRepository repository,
        IUserNotificationService notifications,
        IDialogService dialogs,
        WalkPersistenceOptions options,
        TimeProvider timeProvider)
    {
        _tracking = tracking;
        _repository = repository;
        _notifications = notifications;
        _dialogs = dialogs;
        _options = options;
        _timeProvider = timeProvider;

        _tracking.WalkFinished += OnWalkFinished;
    }

    /// <summary>
    /// Raised after a walk has been stored, on the thread that finished the walk (the UI thread). Persisting
    /// continues on that thread, so do not add <c>ConfigureAwait(false)</c> to the awaits that lead here.
    /// </summary>
    public event EventHandler<WalkSummary>? WalkSaved;

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _tracking.WalkFinished -= OnWalkFinished;
    }

    /// <summary>
    /// Saves <paramref name="walk"/> unless it is too short, retrying once and reporting a failure to the user.
    /// Only cancellation is allowed to escape; every other failure is handled here.
    /// </summary>
    public async Task PersistAsync(WalkSummary walk, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(walk);

        if (walk.DistanceMeters < _options.MinDistanceMeters)
            return;

        // A walk is stored with a name it can show right away; WalkNamingService replaces it with one based on nearby
        // places once that can be looked up.
        if (walk.Name is null)
        {
            walk = walk with
            {
                Name = FallbackWalkNamer.Name(walk.StartedAt),
                NameIsAutomatic = true,
                NamePending = true,
            };
        }

        if (await TrySaveWithRetryAsync(walk, cancellationToken))
        {
            RaiseWalkSaved(walk);
            return;
        }

        await ReportFailureAsync(walk);
    }

    // Fire and forget: PersistAsync handles its own failures, so the discarded task never faults.
    void OnWalkFinished(object? sender, WalkSummary walk) => _ = PersistAsync(walk);

    // The walk is already stored, so a misbehaving subscriber must neither fault the fire-and-forget task nor
    // stop the remaining subscribers from hearing about it.
    void RaiseWalkSaved(WalkSummary walk)
    {
        if (WalkSaved is not { } handlers)
            return;

        foreach (var handler in handlers.GetInvocationList().Cast<EventHandler<WalkSummary>>())
        {
            try
            {
                handler(this, walk);
            }
            catch (Exception)
            {
                // Nothing useful can be done with a subscriber's failure here.
            }
        }
    }

    async Task<bool> TrySaveWithRetryAsync(WalkSummary walk, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await _repository.SaveAsync(walk, cancellationToken);
                return true;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                if (attempt >= MaxSaveAttempts)
                    return false;
            }

            await Task.Delay(_options.RetryDelay, _timeProvider, cancellationToken);
        }
    }

    async Task ReportFailureAsync(WalkSummary walk)
    {
        var message = WalkMessages.SaveFailed;

        if (TryNotify(message, walk.Id.GetHashCode()))
            return;

        try
        {
            await _dialogs.ShowAlertAsync(message.Title, message.Body);
        }
        catch (Exception)
        {
            // There is no other way left to reach the user, and this runs fire and forget: never let it fault.
        }
    }

    bool TryNotify(UserMessage message, int notificationId)
    {
        try
        {
            return _notifications.TryNotify(message, notificationId);
        }
        catch (Exception)
        {
            // Adapters must not throw, but a misbehaving one should fall back to the alert rather than lose the report.
            return false;
        }
    }
}
