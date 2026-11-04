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
    public const int CurrentVersion = 1;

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

    /// <summary>True while the walk waits for a name based on nearby places.</summary>
    public bool NamePending { get; init; }

    public static WalkIndexEntryRecord From(WalkListEntry walk)
    {
        ArgumentNullException.ThrowIfNull(walk);

        return new WalkIndexEntryRecord(walk.Id, walk.StartedAt, walk.Duration, walk.DistanceMeters)
        {
            Name = walk.Name,
            NamePending = walk.NamePending,
        };
    }

    public WalkListEntry ToEntry() =>
        new(Id, StartedAt, Duration, DistanceMeters) { Name = Name, NamePending = NamePending };
}
