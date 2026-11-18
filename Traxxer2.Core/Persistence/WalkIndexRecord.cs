using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Persistence;

/// <summary>
/// On-disk summary of every saved walk, kept beside the walk files so listing walks never has to parse their tracks.
/// It is only a cache: the walk files are the source of truth and the index is rebuilt from them whenever it is
/// missing, unreadable or of an unknown <see cref="Version"/>. Change it only together with a new
/// <see cref="CurrentVersion"/>.
/// </summary>
public sealed record WalkIndexRecord(int Version, IReadOnlyList<WalkIndexEntryRecord> Walks)
{
    /// <summary>
    /// Version 2 added each walk's <see cref="WalkIndexEntryRecord.Route"/>, version 3 its
    /// <see cref="WalkIndexEntryRecord.Area"/>, and version 4 whether the name was automatic.
    /// </summary>
    public const int CurrentVersion = 4;

    public static WalkIndexRecord From(IEnumerable<WalkListEntry> walks)
    {
        ArgumentNullException.ThrowIfNull(walks);

        return new WalkIndexRecord(CurrentVersion, walks.Select(WalkIndexEntryRecord.From).ToArray());
    }
}

/// <summary>On-disk summary of one saved walk.</summary>
public sealed record WalkIndexEntryRecord(
    Guid Id,
    DateTimeOffset StartedAt,
    TimeSpan Duration,
    double DistanceMeters)
{
    /// <summary>The walk's name; absent in indexes written before walks were named.</summary>
    public string? Name { get; init; }

    /// <summary>True when the name was selected automatically rather than by the user.</summary>
    public bool NameIsAutomatic { get; init; }

    /// <summary>True while the walk waits for a name based on nearby places.</summary>
    public bool NamePending { get; init; }

    /// <summary>
    /// The walk's route preview as a flat list, <c>x0, y0, x1, y1, ...</c> (see <see cref="RoutePreview.ToCoordinates"/>);
    /// absent when the walk has no route worth drawing.
    /// </summary>
    public float[]? Route { get; init; }

    /// <summary>
    /// Where the walk happened as a flat list (see <see cref="WalkArea.ToCoordinates"/>); absent when the walk has no
    /// usable points.
    /// </summary>
    public double[]? Area { get; init; }

    public static WalkIndexEntryRecord From(WalkListEntry walk)
    {
        ArgumentNullException.ThrowIfNull(walk);

        return new WalkIndexEntryRecord(walk.Id, walk.StartedAt, walk.Duration, walk.DistanceMeters)
        {
            Name = walk.Name,
            NameIsAutomatic = walk.NameIsAutomatic,
            NamePending = walk.NamePending,
            Route = walk.Route?.ToCoordinates(),
            Area = walk.Area?.ToCoordinates(),
        };
    }

    public WalkListEntry ToEntry() =>
        new(Id, StartedAt, Duration, DistanceMeters)
        {
            Name = Name,
            NameIsAutomatic = NameIsAutomatic,
            NamePending = NamePending,
            Route = RoutePreview.FromCoordinates(Route),
            Area = WalkArea.FromCoordinates(Area),
        };
}
