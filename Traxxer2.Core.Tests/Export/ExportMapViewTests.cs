using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Export;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Tests.Export;

[TestClass]
public class ExportMapViewTests
{
    const int ExportSize = 1080;
    const double WorldMeters = 40_075_016.68557849;

    // Two points on the equator separated by the requested Mercator width in meters (before the 15% fit margin).
    static Location[] HorizontalWalk(double walkMeters)
    {
        var deltaLon = walkMeters / WorldMeters * 360.0;
        return
        [
            new Location(0, -deltaLon / 2),
            new Location(0, deltaLon / 2),
        ];
    }

    // Mirrors BruTile.Utilities.GetNearestLevel on GlobalSphericalMercator for a viewport of logicalWidth DIPs.
    static int ScreenTileZoom(double fittedExtentMeters, double logicalWidthDips, int maxZoom = ExportMapView.DefaultMaxZoom)
    {
        var screenResolution = fittedExtentMeters / logicalWidthDips;
        var baseResolution = WorldMeters / ExportMapView.DefaultTileSize;

        var bestZoom = 0;
        var bestDistance = double.PositiveInfinity;
        for (var z = 0; z <= maxZoom; z++)
        {
            var levelResolution = baseResolution / Math.Pow(2, z);
            var distance = Math.Abs(levelResolution - screenResolution);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestZoom = z;
            }
        }

        return bestZoom;
    }

    [TestMethod]
    [DataRow(400)]
    [DataRow(800)]
    [DataRow(1000)]
    [DataRow(1500)]
    [DataRow(2000)]
    [DataRow(4000)]
    [DataRow(8000)]
    public void Fit_ChoosesSameTileZoomAsEquivalentPhoneScreen(double walkMeters)
    {
        var points = HorizontalWalk(walkMeters);
        var fittedExtentMeters = walkMeters * (1 + 2 * ExportMapView.DefaultFitMarginFraction);
        var expectedZoom = ScreenTileZoom(fittedExtentMeters, logicalWidthDips: ExportSize / ExportMapView.DefaultTileScale);

        var view = ExportMapView.Fit(points, ExportSize, ExportSize);

        Assert.AreEqual(expectedZoom, view.TileZoom);
    }

    [TestMethod]
    public void Fit_DefaultScaleUsesMuchLargerReadableTilesThanUnscaledPixels()
    {
        var points = HorizontalWalk(1000);

        var scaled = ExportMapView.Fit(points, ExportSize, ExportSize);
        var unscaled = ExportMapView.Fit(points, ExportSize, ExportSize, tileScale: 1.0);

        Assert.IsLessThan(unscaled.TileZoom, scaled.TileZoom, "Scaled export should select a lower tile zoom so raster map fonts are larger.");

        var firstTile = scaled.VisibleTiles().First();
        var (left, _, right, _) = scaled.TileBounds(firstTile.X, firstTile.Y);
        var tilePixelWidth = right - left;

        // At 2.7x scale, 256 px tiles should render between ~460 px and ~925 px wide on a 1080 px map.
        Assert.IsGreaterThanOrEqualTo(450f, tilePixelWidth);
        Assert.IsLessThanOrEqualTo(930f, tilePixelWidth);
    }

    [TestMethod]
    public void Fit_PreservesRouteExtentRegardlessOfTileScale()
    {
        var points = HorizontalWalk(1200);

        var scaled = ExportMapView.Fit(points, ExportSize, ExportSize);
        var unscaled = ExportMapView.Fit(points, ExportSize, ExportSize, tileScale: 1.0);

        Assert.AreEqual(unscaled.WorldPixels, scaled.WorldPixels, 1e-6);

        var (startX, startY) = scaled.ToPixel(points[0]);
        var (endX, endY) = scaled.ToPixel(points[1]);
        var expectedSpan = ExportSize / (1 + 2 * ExportMapView.DefaultFitMarginFraction);
        var expectedMargin = (ExportSize - expectedSpan) / 2;

        Assert.AreEqual(expectedMargin, startX, 0.5);
        Assert.AreEqual(ExportSize - expectedMargin, endX, 0.5);
        Assert.AreEqual(ExportSize / 2.0, startY, 0.5);
        Assert.AreEqual(ExportSize / 2.0, endY, 0.5);
    }

    [TestMethod]
    public void TileBounds_AdjacentTilesMeetOnExactIntegerPixels()
    {
        var points = new[]
        {
            new Location(47.6205, -122.3493),
            new Location(47.6320, -122.3320),
        };
        var view = ExportMapView.Fit(points, ExportSize, ExportSize);
        var tiles = view.VisibleTiles().ToList();

        Assert.IsGreaterThan(0, tiles.Count);

        foreach (var (x, y) in tiles)
        {
            var (left, top, right, bottom) = view.TileBounds(x, y);
            Assert.AreEqual(MathF.Round(left), left);
            Assert.AreEqual(MathF.Round(top), top);
            Assert.AreEqual(MathF.Round(right), right);
            Assert.AreEqual(MathF.Round(bottom), bottom);

            var (nextLeft, _, _, _) = view.TileBounds(x + 1, y);
            var (_, nextTop, _, _) = view.TileBounds(x, y + 1);
            Assert.AreEqual(right, nextLeft);
            Assert.AreEqual(bottom, nextTop);
        }
    }

    [TestMethod]
    public void VisibleTiles_CoverEntireExportArea()
    {
        var points = new[]
        {
            new Location(47.610, -122.340),
            new Location(47.625, -122.320),
        };
        var view = ExportMapView.Fit(points, ExportSize, ExportSize);
        var bounds = view.VisibleTiles().Select(t => view.TileBounds(t.X, t.Y)).ToList();

        Assert.IsLessThanOrEqualTo(0f, bounds.Min(b => b.Left));
        Assert.IsLessThanOrEqualTo(0f, bounds.Min(b => b.Top));
        Assert.IsGreaterThanOrEqualTo((float)ExportSize, bounds.Max(b => b.Right));
        Assert.IsGreaterThanOrEqualTo((float)ExportSize, bounds.Max(b => b.Bottom));
    }

    [TestMethod]
    public void Fit_EmptyOrSinglePoint_CentersAndClampsToMaxZoom()
    {
        var empty = ExportMapView.Fit([], ExportSize, ExportSize);
        Assert.AreEqual(ExportMapView.DefaultMaxZoom, empty.TileZoom);

        var location = new Location(47.6205, -122.3493);
        var single = ExportMapView.Fit([location], ExportSize, ExportSize);
        Assert.AreEqual(ExportMapView.DefaultMaxZoom, single.TileZoom);

        var (x, y) = single.ToPixel(location);
        Assert.AreEqual(ExportSize / 2f, x, 0.5f);
        Assert.AreEqual(ExportSize / 2f, y, 0.5f);
    }

    [TestMethod]
    public void Fit_WorldSpanningRoute_ClampsZoomToNonNegative()
    {
        var points = new[]
        {
            new Location(-60, -170),
            new Location(60, 170),
        };

        var view = ExportMapView.Fit(points, ExportSize, ExportSize);

        Assert.IsGreaterThanOrEqualTo(0, view.TileZoom);
        Assert.IsLessThanOrEqualTo(ExportMapView.DefaultMaxZoom, view.TileZoom);
    }

    [TestMethod]
    public void MetersPerPixel_AtEquator_MatchesWorldCircumferenceDividedByWorldPixels()
    {
        var points = HorizontalWalk(1000);
        var view = ExportMapView.Fit(points, ExportSize, ExportSize);

        Assert.AreEqual(WorldMeters / view.WorldPixels, view.MetersPerPixel, 1e-6);
    }

    [TestMethod]
    public void MetersPerPixel_AtMidLatitude_AccountsForMercatorLatitudeDistortion()
    {
        const double lat = 47.6205;
        var a = new Location(lat, -122.3550);
        var b = new Location(lat, -122.3400);
        var view = ExportMapView.Fit([a, b], ExportSize, ExportSize);

        var (ax, _) = view.ToPixel(a);
        var (bx, _) = view.ToPixel(b);
        var pixelSpan = Math.Abs(bx - ax);
        var groundMeters = a.DistanceMetersTo(b);

        // Spherical Mercator vs WGS84 ellipsoid differs by < 0.5% at mid-latitudes.
        Assert.AreEqual(groundMeters / pixelSpan, view.MetersPerPixel, groundMeters / pixelSpan * 0.005);

        var equatorialEquivalent = WorldMeters / view.WorldPixels;
        Assert.AreEqual(equatorialEquivalent * Math.Cos(lat * Math.PI / 180.0), view.MetersPerPixel, 1e-4);
    }

    [TestMethod]
    public void Fit_InvalidArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ExportMapView.Fit(null!, ExportSize, ExportSize));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ExportMapView.Fit([], 0, ExportSize));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ExportMapView.Fit([], ExportSize, -1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ExportMapView.Fit([], ExportSize, ExportSize, tileScale: 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ExportMapView.Fit([], ExportSize, ExportSize, fitMarginFraction: -0.1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ExportMapView.Fit([], ExportSize, ExportSize, tileSize: 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ExportMapView.Fit([], ExportSize, ExportSize, maxZoom: -1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ExportMapView.Fit([], ExportSize, ExportSize, maxZoom: 31));
    }
}
