namespace Traxxer2.Core.Tracking;

/// <summary>
/// The part of a saved walk shown in a list: everything in <see cref="WalkSummary"/> except the recorded points, so
/// listing many walks never has to load their tracks. The route is only kept as a tiny <see cref="RoutePreview"/>.
/// </summary>
public sealed record WalkListEntry(
    Guid Id,
    DateTimeOffset StartedAt,
    TimeSpan Duration,
    double DistanceMeters)
{
    /// <summary>The walk's display name, or null when it has none.</summary>
    public string? Name { get; init; }

    /// <summary>True when the name was selected automatically rather than by the user.</summary>
    public bool NameIsAutomatic { get; init; }

    /// <summary>True while the walk still waits for a name based on nearby places.</summary>
    public bool NamePending { get; init; }

    /// <summary>A small picture of the route, or null when the walk has no route worth drawing.</summary>
    public RoutePreview? Route { get; init; }

    /// <summary>Where the walk happened, or null when it has no usable points.</summary>
    public WalkArea? Area { get; init; }

    public static WalkListEntry From(WalkSummary walk)
    {
        ArgumentNullException.ThrowIfNull(walk);

        return new WalkListEntry(walk.Id, walk.StartedAt, walk.Duration, walk.DistanceMeters)
        {
            Name = walk.Name,
            NameIsAutomatic = walk.NameIsAutomatic,
            NamePending = walk.NamePending,
            Route = RoutePreview.From(walk.Points),
            Area = WalkArea.From(walk.Points),
        };
    }
}
