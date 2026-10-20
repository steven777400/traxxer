using Microsoft.Maui.Devices.Sensors;

namespace Traxxer2.Core.Abstractions;

/// <summary>
/// Everything the view model needs from the map, without exposing the map library.
/// Implementations must be no-ops until a map is available.
/// </summary>
public interface IMapService
{
    /// <summary>
    /// Raised when the user pans the map by hand. Never raised for moves made through this service, and not raised
    /// for zooming or rotating.
    /// </summary>
    event EventHandler? UserMovedMap;

    /// <summary>Moves the "my location" marker.</summary>
    void ShowMyLocation(Location location);

    /// <summary>Pans the map to the location, keeping the current zoom.</summary>
    void CenterOn(Location location);

    /// <summary>Pans the map to the location at the default street-level zoom.</summary>
    void CenterAndZoomTo(Location location);

    /// <summary>Draws the walked route.</summary>
    void SetTrack(IReadOnlyList<Location> points);

    void ClearTrack();
}
