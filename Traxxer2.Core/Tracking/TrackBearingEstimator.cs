using Microsoft.Maui.Devices.Sensors;

namespace Traxxer2.Core.Tracking;

/// <summary>
/// Works out the direction of travel (degrees clockwise from north) from successive GPS fixes. The device compass is
/// not used. When the user is slow or has barely moved, the last bearing is kept so the map does not spin while
/// standing still. New bearings are smoothed so GPS jitter does not shake a track-up map.
/// </summary>
public sealed class TrackBearingEstimator
{
    /// <summary>Below this speed a fix's course is ignored.</summary>
    public const double MinSpeedMetersPerSecond = 0.5;

    /// <summary>Fixes closer than this to the previous anchor do not give a new bearing.</summary>
    public const double MinDistanceMeters = 10;

    /// <summary>Weight of a new bearing against the smoothed one (0..1).</summary>
    public const double SmoothingFactor = 0.5;

    Location? _anchor;

    /// <summary>The smoothed direction of travel, or null until one is known.</summary>
    public double? Bearing { get; private set; }

    /// <summary>Feeds a fix. Returns true when <see cref="Bearing"/> changed.</summary>
    public bool Add(Location location)
    {
        ArgumentNullException.ThrowIfNull(location);

        double? raw = null;

        if (location.Course is { } course && double.IsFinite(course)
            && location.Speed is { } speed && speed >= MinSpeedMetersPerSecond)
        {
            raw = course;
            _anchor = location;
        }
        else if (_anchor is null)
        {
            _anchor = location;
        }
        else
        {
            var meters = Location.CalculateDistance(_anchor, location, DistanceUnits.Kilometers) * 1000;
            var tooSlow = location.Speed is { } s && s < MinSpeedMetersPerSecond;
            if (meters >= MinDistanceMeters && !tooSlow)
            {
                raw = BearingBetween(_anchor, location);
                _anchor = location;
            }
        }

        if (raw is not { } value)
            return false;

        var previous = Bearing;
        Bearing = previous is { } p ? Blend(p, Normalize(value), SmoothingFactor) : Normalize(value);
        return previous != Bearing;
    }

    public void Reset()
    {
        _anchor = null;
        Bearing = null;
    }

    /// <summary>Initial great-circle bearing from <paramref name="from"/> to <paramref name="to"/>.</summary>
    public static double BearingBetween(Location from, Location to)
    {
        var lat1 = DegreesToRadians(from.Latitude);
        var lat2 = DegreesToRadians(to.Latitude);
        var dLon = DegreesToRadians(to.Longitude - from.Longitude);

        var y = Math.Sin(dLon) * Math.Cos(lat2);
        var x = Math.Cos(lat1) * Math.Sin(lat2) - Math.Sin(lat1) * Math.Cos(lat2) * Math.Cos(dLon);
        return Normalize(Math.Atan2(y, x) * 180 / Math.PI);
    }

    /// <summary>Moves <paramref name="from"/> toward <paramref name="to"/> by <paramref name="weight"/> along the shorter arc.</summary>
    public static double Blend(double from, double to, double weight)
    {
        var delta = ((to - from) % 360 + 540) % 360 - 180;
        return Normalize(from + delta * weight);
    }

    public static double Normalize(double degrees) => (degrees % 360 + 360) % 360;

    static double DegreesToRadians(double degrees) => degrees * Math.PI / 180;
}
