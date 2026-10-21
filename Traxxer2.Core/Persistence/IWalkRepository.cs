using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Persistence;

/// <summary>
/// Durable storage for finished walks. Implementations own the storage format and location.
/// </summary>
public interface IWalkRepository
{
    /// <summary>
    /// Stores <paramref name="walk"/>. Saving a walk whose <see cref="WalkSummary.Id"/> already exists replaces it.
    /// Throws if the walk could not be stored; no partial walk is left behind.
    /// </summary>
    Task SaveAsync(WalkSummary walk, CancellationToken cancellationToken = default);
}
