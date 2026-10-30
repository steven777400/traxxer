using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Persistence;

/// <summary>Announces walks as they are successfully stored, so views of the saved walks can stay current.</summary>
public interface IWalkSavedSource
{
    /// <summary>
    /// Raised after a walk has been stored. Not raised for walks that were discarded (too short) or that failed to
    /// save. Raised on the UI thread, because <see cref="ITrackingService.WalkFinished"/> is.
    /// </summary>
    event EventHandler<WalkSummary>? WalkSaved;
}
