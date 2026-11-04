using Microsoft.Maui.Devices.Sensors;

namespace Traxxer2.Core.Tests.TestData;

public static class LocationBuilder
{
    // Length of one degree of latitude on a sphere of radius 6371 km.
    const double MetersPerDegreeLatitude = 111_194.93;

    public static Location At(
        double latitude = 40.0,
        double longitude = -75.0,
        double? accuracy = null,
        DateTimeOffset? timestamp = null,
        double? speed = null,
        double? altitude = null) =>
        new(latitude, longitude)
        {
            Accuracy = accuracy,
            Speed = speed,
            Altitude = altitude,
            Timestamp = timestamp ?? DateTimeOffset.UnixEpoch,
        };

    /// <summary>
    /// Returns a location the given number of meters due north of <paramref name="origin"/>, stamped
    /// <paramref name="secondsLater"/> seconds after it (the same instant by default).
    /// </summary>
    public static Location MetersNorthOf(
        this Location origin,
        double meters,
        double? accuracy = null,
        double secondsLater = 0,
        double? speed = null,
        double? altitude = null) =>
        At(
            origin.Latitude + meters / MetersPerDegreeLatitude,
            origin.Longitude,
            accuracy,
            origin.Timestamp.AddSeconds(secondsLater),
            speed,
            altitude);
}
