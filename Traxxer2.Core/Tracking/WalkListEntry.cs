namespace Traxxer2.Core.Tracking;

/// <summary>
/// The part of a saved walk shown in a list: everything in <see cref="WalkSummary"/> except the recorded points, so
/// listing many walks never has to load their tracks.
/// </summary>
public sealed record WalkListEntry(
    Guid Id,
    DateTimeOffset StartedAt,
    TimeSpan Duration,
    double DistanceMeters)
{
    /// <summary>The walk's display name, or null when it has none.</summary>
    public string? Name { get; init; }

    /// <summary>True while the walk still waits for a name based on nearby places.</summary>
    public bool NamePending { get; init; }

    public static WalkListEntry From(WalkSummary walk)
    {
        ArgumentNullException.ThrowIfNull(walk);

        return new WalkListEntry(walk.Id, walk.StartedAt, walk.Duration, walk.DistanceMeters)
        {
            Name = walk.Name,
            NamePending = walk.NamePending,
        };
    }
}
