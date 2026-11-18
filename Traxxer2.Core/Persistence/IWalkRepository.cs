using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Persistence;

/// <summary>
/// Durable storage for finished walks. Implementations own the storage format and location.
/// </summary>
public interface IWalkRepository
{
    /// <summary>Raised after persisted walks have been deleted.</summary>
    event EventHandler<Guid>? WalkDeleted;

    /// <summary>
    /// Stores <paramref name="walk"/>. Saving a walk whose <see cref="WalkSummary.Id"/> already exists replaces it.
    /// Throws if the walk could not be stored; no partial walk is left behind.
    /// </summary>
    Task SaveAsync(WalkSummary walk, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the saved walks, newest first, without their recorded points. A stored walk that cannot be read is
    /// skipped and counted in <see cref="WalkListResult.UnreadableCount"/> rather than failing the whole listing.
    /// Throws only when the listing as a whole fails (e.g. the storage cannot be enumerated).
    /// </summary>
    Task<WalkListResult> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads one saved walk with its recorded points. Returns null when there is no such walk or it cannot be read
    /// (damaged, or written by a newer version of the app). Throws only for failures that say nothing about the walk
    /// itself, such as cancellation.
    /// </summary>
    Task<WalkSummary?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Deletes the saved walks with the supplied identifiers. Missing walks are ignored.</summary>
    Task DeleteAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default);

    /// <summary>Deletes every saved walk, including files that cannot currently be read by the app.</summary>
    Task DeleteAllAsync(CancellationToken cancellationToken = default);
}
