using Microsoft.Maui.Devices.Sensors;

namespace Traxxer2.Core.Tracking.Filters;

/// <summary>
/// A single rule deciding how an incoming location fix is treated while tracking.
/// Implementations should be stateless; add new rules by implementing this interface and registering it.
/// </summary>
public interface ILocationFilter
{
    /// <param name="candidate">The incoming fix.</param>
    /// <param name="lastAccepted">The last fix added to the track, or null if the track is empty.</param>
    LocationDecision Evaluate(Location candidate, Location? lastAccepted);
}
