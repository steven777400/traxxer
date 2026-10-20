using Microsoft.Maui.Devices.Sensors;

namespace Traxxer2.Core.Tracking.Filters;

/// <summary>Rejects fixes whose reported accuracy is worse than <see cref="TrackingOptions.MaxAccuracyMeters"/>.</summary>
public sealed class AccuracyFilter(TrackingOptions options) : ILocationFilter
{
    public LocationDecision Evaluate(Location candidate, Location? lastAccepted) =>
        candidate.Accuracy is { } accuracy && accuracy > options.MaxAccuracyMeters
            ? LocationDecision.Reject
            : LocationDecision.AddToTrack;
}
