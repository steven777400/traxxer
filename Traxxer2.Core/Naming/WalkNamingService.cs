using Microsoft.Maui.Networking;
using Traxxer2.Core.Persistence;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Naming;

/// <summary>Announces walks whose automatic name has been replaced by one based on nearby places.</summary>
public interface IWalkNamedSource
{
    /// <summary>Raised with the stored walk after it has been renamed, on the thread that created the service.</summary>
    event EventHandler<WalkSummary>? WalkNamed;
}

/// <summary>
/// Gives saved walks a name based on nearby places. A walk is saved with a placeholder name marked
/// <see cref="WalkSummary.NamePending"/>; this service replaces it once the places can be looked up: right after the
/// walk is saved, and otherwise when the device gets back online or the app next starts. A name the user has chosen
/// (<see cref="WalkSummary.NameIsAutomatic"/> false) is never replaced. Must be created at startup so no walk is missed.
/// </summary>
public sealed class WalkNamingService : IWalkNamedSource, IDisposable
{
    readonly IWalkRepository _repository;
    readonly IWalkSavedSource _walkSaved;
    readonly IWalkNamer _namer;
    readonly IConnectivity _connectivity;
    readonly SynchronizationContext? _context;

    // One walk at a time, which also keeps the free map services' rate limits.
    readonly SemaphoreSlim _gate = new(1, 1);

    bool _disposed;

    public WalkNamingService(
        IWalkRepository repository,
        IWalkSavedSource walkSaved,
        IWalkNamer namer,
        IConnectivity connectivity)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(walkSaved);
        ArgumentNullException.ThrowIfNull(namer);
        ArgumentNullException.ThrowIfNull(connectivity);

        _repository = repository;
        _walkSaved = walkSaved;
        _namer = namer;
        _connectivity = connectivity;
        _context = SynchronizationContext.Current;

        _walkSaved.WalkSaved += OnWalkSaved;
        _connectivity.ConnectivityChanged += OnConnectivityChanged;
    }

    public event EventHandler<WalkSummary>? WalkNamed;

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _walkSaved.WalkSaved -= OnWalkSaved;
        _connectivity.ConnectivityChanged -= OnConnectivityChanged;
    }

    /// <summary>Names every saved walk still waiting for a name. Never throws except for cancellation.</summary>
    public async Task RetryPendingAsync(CancellationToken cancellationToken = default)
    {
        if (!IsOnline)
            return;

        IReadOnlyList<WalkListEntry> walks;
        try
        {
            walks = (await _repository.ListAsync(cancellationToken)).Walks;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return;
        }

        foreach (var entry in walks.Where(walk => walk.NamePending))
        {
            if (!IsOnline)
                return;

            await NameAsync(entry.Id, cancellationToken);
        }
    }

    /// <summary>
    /// Names the stored walk <paramref name="id"/> if it is still waiting for a name. Returns true when it was renamed.
    /// Never throws except for cancellation.
    /// </summary>
    public async Task<bool> NameAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var walk = await TryGetAsync(id, cancellationToken);
            if (walk is not { NamePending: true, NameIsAutomatic: true })
                return false;

            string? name;
            try
            {
                name = await _namer.SuggestNameAsync(walk, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(name))
                return false;

            // Read again: the user may have renamed the walk while its places were being looked up.
            var current = await TryGetAsync(id, cancellationToken);
            if (current is not { NameIsAutomatic: true })
                return false;

            var renamed = current with { Name = name.Trim(), NamePending = false };
            try
            {
                await _repository.SaveAsync(renamed, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return false;
            }

            RaiseWalkNamed(renamed);
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    bool IsOnline => _connectivity.NetworkAccess == NetworkAccess.Internet;

    async Task<WalkSummary?> TryGetAsync(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            return await _repository.GetAsync(id, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }

    // Fire and forget: NameAsync and RetryPendingAsync handle their own failures and are never cancelled here.
    void OnWalkSaved(object? sender, WalkSummary walk)
    {
        if (walk.NamePending && IsOnline)
            _ = NameAsync(walk.Id);
    }

    void OnConnectivityChanged(object? sender, ConnectivityChangedEventArgs e)
    {
        if (e.NetworkAccess == NetworkAccess.Internet)
            _ = RetryPendingAsync();
    }

    void RaiseWalkNamed(WalkSummary walk)
    {
        if (_context is null)
            Raise(walk);
        else
            _context.Post(state => Raise((WalkSummary)state!), walk);
    }

    void Raise(WalkSummary walk)
    {
        if (WalkNamed is not { } handlers)
            return;

        foreach (var handler in handlers.GetInvocationList().Cast<EventHandler<WalkSummary>>())
        {
            try
            {
                handler(this, walk);
            }
            catch (Exception)
            {
                // The walk is already stored; a misbehaving subscriber must not stop the others.
            }
        }
    }
}
