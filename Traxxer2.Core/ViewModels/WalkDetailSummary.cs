using Traxxer2.Core.Formatting;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.ViewModels;

/// <summary>A saved walk as shown in the summary panel on the main page, with its text already formatted for display.</summary>
/// <param name="DateText">When the walk started, e.g. "Wed, Jan 15, 2025 · 8:30 AM".</param>
/// <param name="LengthText">How far the walk went, e.g. "1.25 mi".</param>
/// <param name="TimeText">How long the walk took, e.g. "00:12:34".</param>
/// <param name="SpeedText">The average speed over the whole walk, e.g. "2.8 mph".</param>
/// <param name="Description">The length, time and speed as one sentence, for screen readers. The date is the visible heading.</param>
public sealed record WalkDetailSummary(
    string DateText,
    string LengthText,
    string TimeText,
    string SpeedText,
    string Description)
{
    /// <summary>Formats <paramref name="walk"/> using the current culture unless <paramref name="provider"/> is given.</summary>
    public static WalkDetailSummary From(WalkSummary walk, IFormatProvider? provider = null)
    {
        ArgumentNullException.ThrowIfNull(walk);

        const DistanceUnit unit = TrackingStatusFormatter.DisplayUnit;

        var dateText = WalkHistoryFormatter.FormatDate(walk.StartedAt, provider);
        var lengthText = DistanceFormatter.Format(walk.DistanceMeters, unit, provider);
        var timeText = DurationFormatter.Format(walk.Duration);
        var speedText = SpeedFormatter.Format(
            SpeedFormatter.AverageMetersPerSecond(walk.DistanceMeters, walk.Duration), unit, provider);

        var description = $"Length {lengthText}, time {timeText}, average speed {speedText}.";

        return new WalkDetailSummary(dateText, lengthText, timeText, speedText, description);
    }
}
