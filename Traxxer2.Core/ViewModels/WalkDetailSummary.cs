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
    /// <summary>The id of the walk shown.</summary>
    public Guid WalkId { get; init; }

    /// <summary>The walk's name, or null when it has none.</summary>
    public string? Name { get; init; }

    /// <summary>True when the walk has a name; the date is then shown under it.</summary>
    public bool HasName => !string.IsNullOrWhiteSpace(Name);

    /// <summary>The heading: the walk's name, or when it started for walks without one.</summary>
    public string TitleText => HasName ? Name! : DateText;
    /// <summary>The walk's elevation against distance walked; <see cref="ElevationProfile.Empty"/> when the walk has no altitude data.</summary>
    public ElevationProfile Elevation { get; init; } = ElevationProfile.Empty;

    /// <summary>The lowest elevation of the walk, e.g. "305 ft".</summary>
    public string MinElevationText { get; init; } = ElevationFormatter.NoElevationText;

    /// <summary>The highest elevation of the walk, e.g. "412 ft".</summary>
    public string MaxElevationText { get; init; } = ElevationFormatter.NoElevationText;

    /// <summary>The vertical elevation range (max minus min), total climb and total descent, e.g. "↕ 107 ft · ↑ 120 ft · ↓ 170 ft", or empty when the walk has no elevation data.</summary>
    public string ElevationSummaryText { get; init; } = string.Empty;

    /// <summary>A spoken-style summary of <see cref="ElevationSummaryText"/> for screen readers, or empty when the walk has no elevation data.</summary>
    public string ElevationSummaryDescription { get; init; } = string.Empty;

    /// <summary>True when the walk has enough altitude data to draw its elevation graph.</summary>
    public bool HasElevation => Elevation.HasData;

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

        var elevation = ElevationProfile.From(walk.Points, walk.ResumeIndexes);
        var minElevationText = elevation.HasData
            ? ElevationFormatter.Format(elevation.MinMeters, provider)
            : ElevationFormatter.NoElevationText;
        var maxElevationText = elevation.HasData
            ? ElevationFormatter.Format(elevation.MaxMeters, provider)
            : ElevationFormatter.NoElevationText;
        var elevationSummaryText = elevation.HasData
            ? ElevationFormatter.FormatSummary(elevation.RangeMeters, elevation.GainMeters, elevation.LossMeters, provider)
            : string.Empty;
        var elevationSummaryDescription = elevation.HasData
            ? ElevationFormatter.DescribeSummary(elevation.RangeMeters, elevation.GainMeters, elevation.LossMeters, provider)
            : string.Empty;

        var description = $"Length {lengthText}, time {timeText}, average speed {speedText}.";

        return new WalkDetailSummary(dateText, lengthText, timeText, speedText, description)
        {
            WalkId = walk.Id,
            Name = walk.Name,
            Elevation = elevation,
            MinElevationText = minElevationText,
            MaxElevationText = maxElevationText,
            ElevationSummaryText = elevationSummaryText,
            ElevationSummaryDescription = elevationSummaryDescription,
        };
    }
}
