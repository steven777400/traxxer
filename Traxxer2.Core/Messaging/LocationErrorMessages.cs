using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Devices.Sensors;

namespace Traxxer2.Core.Messaging;

/// <summary>What the user was doing when a location exception occurred. Selects the wording of the message.</summary>
public enum LocationOperation
{
    /// <summary>First lookup when the page appears.</summary>
    Initialize,

    /// <summary>The user pressed the recenter button.</summary>
    Recenter,

    /// <summary>The user started or stopped tracking.</summary>
    Track,
}

/// <summary>Single source of the location-related strings shown to the user.</summary>
public static class LocationErrorMessages
{
    const string NotSupportedBody = "This device does not support location services.";
    const string TurnOnAndRetryBody = "Turn on location services and try again.";

    public static readonly UserMessage PermissionRequired =
        new("Location needed", "Location permission is required to track your walk.");

    public static readonly UserMessage LocationNotDetermined =
        new("Location unavailable", "Your current location could not be determined.");

    public static readonly UserMessage GpsNotConfirmed =
        new("Waiting for GPS", "An accurate location could not be confirmed. Move to an open area and try again.");

    public static readonly UserMessage UpdatesNotStarted =
        new("Tracking failed", "Location updates could not be started.");

    public static UserMessage TrackingStopped(GeolocationError error) =>
        new("Tracking stopped", $"Location updates failed: {error}.");

    /// <summary>True for the platform exceptions that <see cref="ForException"/> knows how to describe.</summary>
    public static bool IsLocationException(Exception exception) =>
        exception is FeatureNotSupportedException or FeatureNotEnabledException or PermissionException;

    public static UserMessage ForException(Exception exception, LocationOperation operation)
    {
        ArgumentNullException.ThrowIfNull(exception);

        return operation switch
        {
            LocationOperation.Initialize => exception switch
            {
                FeatureNotSupportedException => new("Location not supported", NotSupportedBody),
                FeatureNotEnabledException => new("Location is off", "Turn on location services and reopen the app."),
                PermissionException => PermissionRequired,
                _ => throw NotALocationException(exception),
            },
            LocationOperation.Recenter => exception switch
            {
                FeatureNotSupportedException => new("Location unavailable", NotSupportedBody),
                FeatureNotEnabledException => new("Location unavailable", TurnOnAndRetryBody),
                PermissionException => new("Location unavailable", "Location permission is required to find your position."),
                _ => throw NotALocationException(exception),
            },
            LocationOperation.Track => exception switch
            {
                FeatureNotSupportedException => new("Tracking failed", NotSupportedBody),
                FeatureNotEnabledException => new("Tracking failed", TurnOnAndRetryBody),
                PermissionException => new("Tracking failed", "Location permission is required to track your walk."),
                _ => throw NotALocationException(exception),
            },
            _ => throw new ArgumentOutOfRangeException(nameof(operation), operation, null),
        };
    }

    static ArgumentException NotALocationException(Exception exception) =>
        new($"{exception.GetType().Name} is not a location exception.", nameof(exception));
}
