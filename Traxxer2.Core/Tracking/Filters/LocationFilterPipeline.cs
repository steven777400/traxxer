using Microsoft.Maui.Devices.Sensors;

namespace Traxxer2.Core.Tracking.Filters;

/// <summary>
/// Runs filters in order and returns the most restrictive decision. Stops early once a fix is rejected.
/// </summary>
public sealed class LocationFilterPipeline
{
    readonly ILocationFilter[] _filters;

    public LocationFilterPipeline(IEnumerable<ILocationFilter> filters)
    {
        ArgumentNullException.ThrowIfNull(filters);
        _filters = filters.ToArray();
    }

    public LocationDecision Evaluate(Location candidate, Location? lastAccepted)
    {
        var result = LocationDecision.AddToTrack;

        foreach (var filter in _filters)
        {
            var decision = filter.Evaluate(candidate, lastAccepted);
            if (decision < result)
                result = decision;

            if (result == LocationDecision.Reject)
                break;
        }

        return result;
    }
}
