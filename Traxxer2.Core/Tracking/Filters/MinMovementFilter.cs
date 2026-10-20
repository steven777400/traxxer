using Microsoft.Maui.Devices.Sensors;

namespace Traxxer2.Core.Tracking.Filters;

/// <summary>
/// Keeps the position marker current but does not extend the track when the fix is closer than
/// <see cref="TrackingOptions.MinMovementMeters"/> to the last accepted point.
/// </summary>
public sealed class MinMovementFilter(TrackingOptions options) : ILocationFilter
{
    public LocationDecision Evaluate(Location candidate, Location? lastAccepted)
    {
        if (lastAccepted is null)
            return LocationDecision.AddToTrack;

        return lastAccepted.DistanceMetersTo(candidate) < options.MinMovementMeters
            ? LocationDecision.UpdatePositionOnly
            : LocationDecision.AddToTrack;
    }
}
