using Traxxer2.Core.Formatting;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.ViewModels;

/// <summary>One saved walk as shown in the history list, with its text already formatted for display.</summary>
/// <param name="Id">The walk's identifier.</param>
/// <param name="StartedAt">When the walk started; used to keep the list ordered, not shown directly.</param>
/// <param name="DateText">When the walk started, e.g. "Wed, Jan 15, 2025 · 8:30 AM".</param>
/// <param name="DurationText">How long the walk took, e.g. "00:12:34".</param>
/// <param name="DistanceText">How far the walk went, e.g. "1.25 mi".</param>
/// <param name="Description">The whole row as one sentence, for screen readers.</param>
public sealed record WalkHistoryRow(
    Guid Id,
    DateTimeOffset StartedAt,
    string DateText,
    string DurationText,
    string DistanceText,
    string Description)
{
    /// <summary>Formats <paramref name="walk"/> using the current culture unless <paramref name="provider"/> is given.</summary>
    public static WalkHistoryRow From(WalkListEntry walk, IFormatProvider? provider = null)
    {
        ArgumentNullException.ThrowIfNull(walk);

        return new WalkHistoryRow(
            walk.Id,
            walk.StartedAt,
            WalkHistoryFormatter.FormatDate(walk.StartedAt, provider),
            DurationFormatter.Format(walk.Duration),
            DistanceFormatter.Format(walk.DistanceMeters, TrackingStatusFormatter.DisplayUnit, provider),
            WalkHistoryFormatter.Describe(walk, provider));
    }
}
