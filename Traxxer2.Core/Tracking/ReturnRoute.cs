using Microsoft.Maui.Devices.Sensors;

namespace Traxxer2.Core.Tracking;

/// <summary>The way back to the start of a walk along the path already walked.</summary>
/// <param name="Points">
/// The places to follow, from where the walk is now to its start. Empty when there is no route (the walk has fewer than
/// two points).
/// </param>
/// <param name="Meters">The length of the route; 0 when there is none.</param>
public sealed record ReturnRoute(IReadOnlyList<Location> Points, double Meters)
{
    /// <summary>No route: nothing to follow and no distance.</summary>
    public static ReturnRoute Empty { get; } = new([], 0);
}
