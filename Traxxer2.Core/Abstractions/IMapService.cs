using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Mapping;
using Traxxer2.Core.Tracking;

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

    /// <summary>Raised when the user taps a stop or U-turn marker.</summary>
    event EventHandler<MapMarker>? MarkerTapped;

    /// <summary>Raised when the user taps the map away from any stop or U-turn marker.</summary>
    event EventHandler? MapTapped;

    /// <summary>
    /// Raised when the map's ground scale changes (e.g. zoom, resize, or panning to a different latitude), carrying
    /// the new true ground meters per logical pixel (DIP), or null when the map has no valid viewport yet.
    /// </summary>
    event EventHandler<double?>? ScaleChanged;

    /// <summary>
    /// The center of the visible map, which need not be the user's location; null when no map is attached or it has
    /// not been laid out yet.
    /// </summary>
    Location? Center { get; }

    /// <summary>
    /// True ground meters per logical pixel (DIP) at the center of the visible map, accounting for the Web Mercator
    /// projection at the current latitude; null when no map is attached or it has not been laid out yet.
    /// </summary>
    double? MetersPerPixel { get; }

    /// <summary>Moves the "my location" marker.</summary>
    void ShowMyLocation(Location location);

    /// <summary>
    /// Shows the "my location" marker as an arrow pointing <paramref name="degrees"/> clockwise from north, instead of
    /// a dot.
    /// </summary>
    void ShowHeading(double degrees);

    /// <summary>Shows the "my location" marker as a dot again.</summary>
    void ClearHeading();

    /// <summary>Pans the map to the location, keeping the current zoom.</summary>
    void CenterOn(Location location);

    /// <summary>Pans the map to the location at the default street-level zoom.</summary>
    void CenterAndZoomTo(Location location);

    /// <summary>
    /// Pans and zooms the map so all of <paramref name="points"/> are in view with some margin around them. A single
    /// point is shown at the default street-level zoom; no points leaves the map where it is.
    /// </summary>
    void ZoomToFit(IReadOnlyList<Location> points);

    /// <summary>
    /// Pans and zooms so all of <paramref name="points"/> are visible with a margin while keeping
    /// <paramref name="center"/> at the center of the map. No points leaves the map where it is.
    /// </summary>
    void ZoomToFitCenteredOn(IReadOnlyList<Location> points, Location center);

    /// <summary>
    /// Draws the walked route with a start flag at its first point and, when <paramref name="showFinish"/>, a finish
    /// flag at its last point (moved beside the start flag when the two would overlap on screen). The route is not
    /// drawn as one solid line across the gaps where the walk was resumed (see <see cref="WalkSummary.ResumeIndexes"/>,
    /// which <paramref name="resumeIndexes"/> holds): each gap is drawn dashed and gray, to tell it from the walked route.
    /// </summary>
    void SetTrack(IReadOnlyList<Location> points, IReadOnlyList<int> resumeIndexes, bool showFinish);

    /// <summary>
    /// Marks each place where the user stood still with a stop icon at its location, replacing any stops shown before.
    /// </summary>
    void SetStops(IReadOnlyList<WalkStop> stops);

    /// <summary>
    /// Marks each place where the track turned back on itself (the far end of an out-and-back) with a U-turn icon at
    /// its location, replacing any U-turns shown before.
    /// </summary>
    void SetUTurns(IReadOnlyList<Location> uTurns);

    /// <summary>
    /// Highlights the way back to the start of the walk, drawn over the walked route, replacing any route shown
    /// before. Fewer than two points clears it.
    /// </summary>
    void SetReturnRoute(IReadOnlyList<Location> route);

    /// <summary>Removes the highlighted way back to the start.</summary>
    void ClearReturnRoute();

    /// <summary>Removes the route, its flags and the stop and U-turn markers.</summary>
    void ClearTrack();

    /// <summary>
    /// Rotates the map so <paramref name="bearingDegrees"/> (clockwise from north) points up the screen, for track-up
    /// display. The "my location" arrow keeps pointing at its own heading.
    /// </summary>
    void SetRotation(double bearingDegrees);

    /// <summary>Returns the map to north-up.</summary>
    void ResetRotation();
}
