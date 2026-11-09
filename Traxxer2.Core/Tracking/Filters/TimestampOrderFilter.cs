using Microsoft.Maui.Devices.Sensors;

namespace Traxxer2.Core.Tracking.Filters;

/// <summary>
/// Rejects fixes whose timestamp is not strictly newer than the last accepted point's. Platforms can replay
/// cached or out-of-order batches of fixes; those must not extend the track, move the marker or feed the speed estimate.
/// </summary>
public sealed class TimestampOrderFilter : ILocationFilter
{
    public LocationDecision Evaluate(Location candidate, Location? lastAccepted) =>
        lastAccepted is not null && candidate.Timestamp <= lastAccepted.Timestamp
            ? LocationDecision.Reject
            : LocationDecision.AddToTrack;
}
