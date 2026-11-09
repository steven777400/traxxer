using Microsoft.Maui.Devices.Sensors;

namespace Traxxer2.Core.Tracking;

/// <summary>
/// A place where the user stood still, or loitered within a limited area, long enough to count as a stop. Motion
/// during a stop does not add to the walk's distance.
/// </summary>
/// <param name="Location">The center of the area the user stayed in.</param>
/// <param name="StartedAt">When the user arrived in the area.</param>
/// <param name="Duration">How long the user stayed.</param>
public sealed record WalkStop(Location Location, DateTimeOffset StartedAt, TimeSpan Duration);
