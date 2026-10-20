using Microsoft.Maui.Devices.Sensors;

namespace Traxxer2.Core.Abstractions;

/// <summary>
/// Source of device location. Implementations own all platform specifics, including raising events
/// on the UI thread so consumers never need to marshal.
/// </summary>
public interface ILocationService
{
    /// <summary>True while foreground location updates are active.</summary>
    bool IsListening { get; }

    /// <summary>Raised (on the UI thread) for every location update while listening.</summary>
    event EventHandler<Location>? LocationChanged;

    /// <summary>Raised (on the UI thread) when location updates fail while listening.</summary>
    event EventHandler<GeolocationError>? ListeningFailed;

    /// <summary>Requests a single fix at the best available accuracy, or null if none arrived within <paramref name="timeout"/>.</summary>
    /// <exception cref="FeatureNotSupportedException"/>
    /// <exception cref="FeatureNotEnabledException"/>
    /// <exception cref="PermissionException"/>
    Task<Location?> GetLocationAsync(TimeSpan timeout, CancellationToken cancellationToken = default);

    /// <summary>Returns the last location known to the device, or null.</summary>
    Task<Location?> GetLastKnownLocationAsync();

    /// <summary>Starts foreground updates at the best available accuracy. Returns false if they could not be started.</summary>
    Task<bool> StartListeningAsync(TimeSpan minimumInterval);

    /// <summary>Stops foreground updates. Safe to call when not listening.</summary>
    void StopListening();
}
