using Traxxer2.Core.Formatting;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.ViewModels;

/// <summary>One saved walk as shown in the history list, with its text already formatted for display.</summary>
/// <param name="Id">The walk's identifier.</param>
/// <param name="StartedAt">When the walk started; used to keep the list ordered, not shown directly.</param>
/// <param name="DateText">When the walk started, e.g. "Wed, Jan 15, 2025 · 8:30 AM".</param>
/// <param name="DurationText">How long the walk took, e.g. "00:12:34"; shown with the distance, below the heading.</param>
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
    /// <summary>The walk's name, or null when it has none.</summary>
    public string? Name { get; init; }

    /// <summary>True when the walk has a name to show.</summary>
    public bool HasName => !string.IsNullOrWhiteSpace(Name);

    /// <summary>The row's heading: the walk's name, or when it started for walks without one.</summary>
    public string TitleText => HasName ? Name! : DateText;

    /// <summary>The line under the heading: when the walk started, for walks whose heading is their name; empty when the heading already is the date.</summary>
    public string SubtitleText => HasName ? DateText : string.Empty;

    /// <summary>True when there is a <see cref="SubtitleText"/> to show.</summary>
    public bool HasSubtitle => HasName;

    /// <summary>A small picture of the walk's route, or null when the walk has no route worth drawing.</summary>
    public RoutePreview? Route { get; init; }

    /// <summary>True when there is a <see cref="Route"/> to draw.</summary>
    public bool HasRoute => Route is not null;

    /// <summary>True when <see cref="Name"/> was selected automatically rather than by the user.</summary>
    public bool NameIsAutomatic { get; init; }

    /// <summary>True while <see cref="Name"/> is only a placeholder waiting for a name based on nearby places.</summary>
    public bool NamePending { get; init; }

    /// <summary>Where the walk happened, or null when unknown; used to group and sort walks by location.</summary>
    public WalkArea? Area { get; init; }

    /// <summary>How far the walk went, in meters; used to total sections.</summary>
    public double DistanceMeters { get; init; }

    /// <summary>Formats <paramref name="walk"/> using the current culture unless <paramref name="provider"/> is given.</summary>
    public static WalkHistoryRow From(WalkListEntry walk, IFormatProvider? provider = null)
    {
        ArgumentNullException.ThrowIfNull(walk);

        var description = WalkHistoryFormatter.Describe(walk, provider);

        return new WalkHistoryRow(
            walk.Id,
            walk.StartedAt,
            WalkHistoryFormatter.FormatDate(walk.StartedAt, provider),
            DurationFormatter.Format(walk.Duration),
            DistanceFormatter.Format(walk.DistanceMeters, TrackingStatusFormatter.DisplayUnit, provider),
            string.IsNullOrWhiteSpace(walk.Name) ? description : $"{walk.Name}. {description}")
        {
            Name = walk.Name,
            Route = walk.Route,
            NameIsAutomatic = walk.NameIsAutomatic,
            NamePending = walk.NamePending,
            Area = walk.Area,
            DistanceMeters = walk.DistanceMeters,
        };
    }
}
