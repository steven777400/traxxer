using Microsoft.Maui.Devices.Sensors;

namespace Traxxer2.Core.Tracking;

public static class LocationExtensions
{
    /// <summary>Great-circle distance between two locations in meters.</summary>
    public static double DistanceMetersTo(this Location from, Location to) =>
        Location.CalculateDistance(from, to, DistanceUnits.Kilometers) * 1000;
}
