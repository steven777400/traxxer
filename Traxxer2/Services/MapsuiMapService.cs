using Mapsui;
using Mapsui.Layers;
using Mapsui.Nts;
using Mapsui.Projections;
using Mapsui.Tiling;
using Traxxer2.Core.Abstractions;
using Coordinate = NetTopologySuite.Geometries.Coordinate;
using LineString = NetTopologySuite.Geometries.LineString;
using MapColor = Mapsui.Styles.Color;
using MapsuiMap = Mapsui.Map;
using Pen = Mapsui.Styles.Pen;
using VectorStyle = Mapsui.Styles.VectorStyle;

namespace Traxxer2.Services;

/// <summary>
/// <see cref="IMapService"/> implemented with Mapsui. Every call is a no-op until <see cref="Attach"/> has been
/// given the page's map. Must be used from the UI thread.
/// </summary>
public sealed class MapsuiMapService : IMapService
{
    const double InitialMapResolution = 2;
    const double TrackLineWidth = 6;

    readonly MemoryLayer _trackLayer = new("Track")
    {
        Style = new VectorStyle { Line = new Pen(MapColor.FromArgb(255, 33, 150, 243), TrackLineWidth) },
    };

    MapsuiMap? _map;
    MyLocationLayer? _myLocationLayer;

    /// <summary>Adds the base tiles and track layer to <paramref name="map"/> and starts driving it.</summary>
    public void Attach(MapsuiMap map)
    {
        ArgumentNullException.ThrowIfNull(map);

        if (ReferenceEquals(_map, map))
            return;

        _map = map;
        _myLocationLayer = null;

        map.Layers.Add(OpenStreetMap.CreateTileLayer("Traxxer2"));
        map.Layers.Add(_trackLayer);
    }

    public void ShowMyLocation(Location location)
    {
        if (_map is null)
            return;

        var point = ToMapPoint(location);

        if (_myLocationLayer is null)
        {
            _myLocationLayer = new MyLocationLayer(_map) { IsCentered = false };
            _map.Layers.Add(_myLocationLayer);
        }

        _myLocationLayer.UpdateMyLocation(point, false);
    }

    public void CenterOn(Location location) => _map?.Navigator.CenterOn(ToMapPoint(location));

    public void CenterAndZoomTo(Location location) =>
        _map?.Navigator.CenterOnAndZoomTo(ToMapPoint(location), InitialMapResolution);

    public void SetTrack(IReadOnlyList<Location> points)
    {
        ArgumentNullException.ThrowIfNull(points);

        if (points.Count < 2)
        {
            ClearTrack();
            return;
        }

        var coordinates = new Coordinate[points.Count];
        for (var i = 0; i < coordinates.Length; i++)
        {
            var point = ToMapPoint(points[i]);
            coordinates[i] = new Coordinate(point.X, point.Y);
        }

        _trackLayer.Features = [new GeometryFeature(new LineString(coordinates))];
        _trackLayer.DataHasChanged();
    }

    public void ClearTrack()
    {
        _trackLayer.Features = [];
        _trackLayer.DataHasChanged();
    }

    static MPoint ToMapPoint(Location location)
    {
        var (x, y) = SphericalMercator.FromLonLat(location.Longitude, location.Latitude);
        return new MPoint(x, y);
    }
}
