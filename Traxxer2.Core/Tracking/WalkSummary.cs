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
    IReadOnlyList<Location> Points);
