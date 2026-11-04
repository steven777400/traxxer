using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Naming;

/// <summary>Suggests a display name for a finished walk.</summary>
public interface IWalkNamer
{
    /// <summary>
    /// Returns a name based on the places the walk passed, or null when none could be found (e.g. offline). Must not
    /// throw except for cancellation.
    /// </summary>
    Task<string?> SuggestNameAsync(WalkSummary walk, CancellationToken cancellationToken = default);
}
