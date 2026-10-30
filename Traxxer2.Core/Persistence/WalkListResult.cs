using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Persistence;

/// <summary>The outcome of listing saved walks.</summary>
/// <param name="Walks">The readable walks, newest first.</param>
/// <param name="UnreadableCount">How many stored walks were skipped because they could not be read.</param>
public sealed record WalkListResult(IReadOnlyList<WalkListEntry> Walks, int UnreadableCount);
