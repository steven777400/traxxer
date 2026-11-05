using Microsoft.Maui.Devices.Sensors;

namespace Traxxer2.Core.Naming;

/// <summary>The useful parts of an address for naming a walk.</summary>
/// <param name="Street">The street or road, e.g. "Elm Street"; null when unknown.</param>
/// <param name="Area">The neighborhood or town, e.g. "Riverside"; null when unknown.</param>
public sealed record PlaceName(string? Street, string? Area);

/// <summary>Looks up street and area names through the platform's reverse geocoder.</summary>
public sealed class GeocodingWalkNamer
{
    readonly IGeocoding _geocoding;

    public GeocodingWalkNamer(IGeocoding geocoding)
    {
        ArgumentNullException.ThrowIfNull(geocoding);

        _geocoding = geocoding;
    }

    /// <summary>Returns the place at <paramref name="location"/>, or null when it cannot be looked up (e.g. offline).</summary>
    public async Task<PlaceName?> DescribeAsync(Location location, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(location);
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            var placemarks = await _geocoding.GetPlacemarksAsync(location.Latitude, location.Longitude)
                .WaitAsync(cancellationToken);

            
            // Prefer a placemark with a feature name over one without.
            var placemark =
                placemarks?.FirstOrDefault(p => !String.IsNullOrEmpty(p.FeatureName) && 
                    !p.FeatureName.Any(c => char.IsDigit(c))) ?? // some feature names are literally just numbers, like house numbers
                placemarks?.FirstOrDefault();

            if (placemark is null)
                return null;

            var feature = Clean(placemark.FeatureName);
            var street = Clean(placemark.Thoroughfare);
            var area = Clean(placemark.SubLocality) ?? Clean(placemark.Locality);

            if (feature is not null)
                return new PlaceName(feature, area);

            return street is null && area is null ? null : new PlaceName(street, area);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }

    static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
