using Traxxer2.Core.Abstractions;

namespace Traxxer2.Services;

/// <summary>
/// <see cref="ILocationService"/> backed by MAUI <see cref="IGeolocation"/>. Platform callbacks arrive on arbitrary
/// threads, so they are marshalled to the UI thread before being raised.
/// </summary>
public sealed class MauiLocationService(IGeolocation geolocation) : ILocationService
{
    public bool IsListening => geolocation.IsListeningForeground;

    public event EventHandler<Location>? LocationChanged;

    public event EventHandler<GeolocationError>? ListeningFailed;

    public Task<Location?> GetLocationAsync(TimeSpan timeout, CancellationToken cancellationToken = default) =>
        geolocation.GetLocationAsync(new GeolocationRequest(GeolocationAccuracy.Best, timeout), cancellationToken);

    public Task<Location?> GetLastKnownLocationAsync() => geolocation.GetLastKnownLocationAsync();

    public async Task<bool> StartListeningAsync(TimeSpan minimumInterval)
    {
        geolocation.LocationChanged += OnPlatformLocationChanged;
        geolocation.ListeningFailed += OnPlatformListeningFailed;

        try
        {
            var started = await geolocation.StartListeningForegroundAsync(
                new GeolocationListeningRequest(GeolocationAccuracy.Best, minimumInterval));

            if (!started)
                Unsubscribe();

            return started;
        }
        catch
        {
            Unsubscribe();
            throw;
        }
    }

    public void StopListening()
    {
        Unsubscribe();

        if (geolocation.IsListeningForeground)
            geolocation.StopListeningForeground();
    }

    void Unsubscribe()
    {
        geolocation.LocationChanged -= OnPlatformLocationChanged;
        geolocation.ListeningFailed -= OnPlatformListeningFailed;
    }

    void OnPlatformLocationChanged(object? sender, GeolocationLocationChangedEventArgs e)
    {
        var location = e.Location;
        MainThread.BeginInvokeOnMainThread(() => LocationChanged?.Invoke(this, location));
    }

    void OnPlatformListeningFailed(object? sender, GeolocationListeningFailedEventArgs e)
    {
        var error = e.Error;
        MainThread.BeginInvokeOnMainThread(() => ListeningFailed?.Invoke(this, error));
    }
}
