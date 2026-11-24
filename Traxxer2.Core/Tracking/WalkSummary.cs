using Microsoft.Maui.Devices.Sensors;

namespace Traxxer2.Core.Tracking;

/// <summary>
/// Immutable result of a finished walk. This is the unit future features (history, GPX export) will consume.
/// </summary>
public sealed record WalkSummary(
    Guid Id,
    DateTimeOffset StartedAt,
    TimeSpan Duration,
    double DistanceMeters,
    IReadOnlyList<Location> Points)
{
    /// <summary>The walk's display name, or null for walks saved before naming existed.</summary>
    public string? Name { get; init; }

    /// <summary>True when <see cref="Name"/> was chosen by the app; a name the user chose is never replaced.</summary>
    public bool NameIsAutomatic { get; init; }

    /// <summary>True while <see cref="Name"/> is only a placeholder waiting for a name based on nearby places.</summary>
    public bool NamePending { get; init; }

    /// <summary>The places where the user stood still or loitered; empty for walks saved before stops existed.</summary>
    public IReadOnlyList<WalkStop> Stops { get; init; } = [];

    /// <summary>
    /// Indexes into <see cref="Points"/> of the first point recorded after each time the walk was resumed, oldest first.
    /// The segment from the point before it is a gap the user did not walk: it is no part of the distance or time.
    /// Empty for a walk that was never resumed, including walks saved before resuming existed.
    /// </summary>
    public IReadOnlyList<int> ResumeIndexes { get; init; } = [];
}
