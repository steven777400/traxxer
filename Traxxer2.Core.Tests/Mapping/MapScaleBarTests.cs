using System.Globalization;
using Traxxer2.Core.Formatting;
using Traxxer2.Core.Mapping;

namespace Traxxer2.Core.Tests.Mapping;

[TestClass]
public class MapScaleBarTests
{
    static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    [TestMethod]
    public void GroundMetersPerPixel_AtEquator_EqualsMercatorResolution()
    {
        var scale = MapScaleBar.GroundMetersPerPixel(2.5, latitudeDegrees: 0);

        Assert.AreEqual(2.5, scale, 1e-12);
    }

    [TestMethod]
    public void GroundMetersPerPixel_ScalesByCosineOfLatitude()
    {
        var at60 = MapScaleBar.GroundMetersPerPixel(4.0, latitudeDegrees: 60);
        var atMinus60 = MapScaleBar.GroundMetersPerPixel(4.0, latitudeDegrees: -60);

        Assert.AreEqual(2.0, at60, 1e-12);
        Assert.AreEqual(2.0, atMinus60, 1e-12);
    }

    [TestMethod]
    public void GroundMetersPerPixel_ClampsExtremeLatitudesWithinMercatorRange()
    {
        var atPole = MapScaleBar.GroundMetersPerPixel(10.0, latitudeDegrees: 90);
        var atLimit = MapScaleBar.GroundMetersPerPixel(10.0, latitudeDegrees: MapScaleBar.MaxMercatorLatitude);

        Assert.AreEqual(atLimit, atPole, 1e-12);
        Assert.IsGreaterThan(0, atPole);
    }

    [TestMethod]
    [DataRow(0, 45)]
    [DataRow(-2, 45)]
    [DataRow(double.NaN, 45)]
    [DataRow(double.PositiveInfinity, 45)]
    [DataRow(2, double.NaN)]
    [DataRow(2, double.PositiveInfinity)]
    public void GroundMetersPerPixel_InvalidInput_ReturnsZero(double resolution, double latitude)
    {
        Assert.AreEqual(0, MapScaleBar.GroundMetersPerPixel(resolution, latitude));
    }

    [TestMethod]
    [DataRow(0.05, 120, "10 ft", 3.048)]
    [DataRow(0.5, 120, "100 ft", 30.48)]
    [DataRow(1.0, 120, "200 ft", 60.96)]
    [DataRow(1.4, 120, "0.1 mi", 160.9344)]
    [DataRow(3.0, 120, "0.2 mi", 321.8688)]
    [DataRow(7.0, 120, "0.5 mi", 804.672)]
    [DataRow(15.0, 120, "1 mi", 1609.344)]
    [DataRow(50.0, 120, "2 mi", 3218.688)]
    [DataRow(500.0, 120, "20 mi", 32186.88)]
    public void Calculate_Miles_PicksLargestRoundStepWithinMaxWidth(
        double metersPerPixel,
        double maxWidthPixels,
        string expectedLabel,
        double expectedMeters)
    {
        var bar = MapScaleBar.Calculate(metersPerPixel, maxWidthPixels, DistanceUnit.Miles, Invariant);

        Assert.IsTrue(bar.HasData);
        Assert.AreEqual(expectedLabel, bar.Label);
        Assert.AreEqual(expectedMeters, bar.DistanceMeters, 1e-6);
        Assert.AreEqual(expectedMeters / metersPerPixel, bar.WidthPixels, 1e-6);
        Assert.IsLessThanOrEqualTo(maxWidthPixels, bar.WidthPixels);
    }

    [TestMethod]
    [DataRow(0.05, 120, "5 m", 5)]
    [DataRow(0.5, 120, "50 m", 50)]
    [DataRow(1.0, 120, "100 m", 100)]
    [DataRow(2.0, 120, "200 m", 200)]
    [DataRow(5.0, 120, "500 m", 500)]
    [DataRow(10.0, 120, "1 km", 1000)]
    [DataRow(25.0, 120, "2 km", 2000)]
    [DataRow(100.0, 120, "10 km", 10000)]
    public void Calculate_Kilometers_PicksLargestRoundStepWithinMaxWidth(
        double metersPerPixel,
        double maxWidthPixels,
        string expectedLabel,
        double expectedMeters)
    {
        var bar = MapScaleBar.Calculate(metersPerPixel, maxWidthPixels, DistanceUnit.Kilometers, Invariant);

        Assert.IsTrue(bar.HasData);
        Assert.AreEqual(expectedLabel, bar.Label);
        Assert.AreEqual(expectedMeters, bar.DistanceMeters, 1e-6);
        Assert.AreEqual(expectedMeters / metersPerPixel, bar.WidthPixels, 1e-6);
        Assert.IsLessThanOrEqualTo(maxWidthPixels, bar.WidthPixels);
    }

    [TestMethod]
    public void Calculate_ZoomingInContinuously_GrowsBarPixelLengthNotFixedLength()
    {
        // Both resolutions pick "100 m", so zooming in (smaller meters/pixel) must widen the bar proportionally.
        var zoomedOut = MapScaleBar.Calculate(1.6, 120, DistanceUnit.Kilometers, Invariant);
        var zoomedIn = MapScaleBar.Calculate(1.0, 120, DistanceUnit.Kilometers, Invariant);

        Assert.AreEqual("100 m", zoomedOut.Label);
        Assert.AreEqual("100 m", zoomedIn.Label);
        Assert.AreEqual(62.5, zoomedOut.WidthPixels, 1e-6);
        Assert.AreEqual(100.0, zoomedIn.WidthPixels, 1e-6);
        Assert.IsGreaterThan(zoomedOut.WidthPixels, zoomedIn.WidthPixels);
    }

    [TestMethod]
    public void Calculate_SameMercatorZoomAtHigherLatitude_ProducesWiderBarForSameGroundDistance()
    {
        // At 60 deg N, 1 Mercator meter is 0.5 ground meters, so the same ground distance spans twice as many pixels.
        var equatorScale = MapScaleBar.GroundMetersPerPixel(2.0, latitudeDegrees: 0);
        var northScale = MapScaleBar.GroundMetersPerPixel(2.0, latitudeDegrees: 60);

        var equatorBar = MapScaleBar.Calculate(equatorScale, 120, DistanceUnit.Kilometers, Invariant);
        var northBar = MapScaleBar.Calculate(northScale, 120, DistanceUnit.Kilometers, Invariant);

        Assert.AreEqual("200 m", equatorBar.Label);
        Assert.AreEqual("100 m", northBar.Label);
        Assert.AreEqual(100.0, equatorBar.WidthPixels, 1e-6);
        Assert.AreEqual(100.0, northBar.WidthPixels, 1e-6);
    }

    [TestMethod]
    public void Calculate_UsesProvidedCultureForDecimalLabels()
    {
        var bar = MapScaleBar.Calculate(1.4, 120, DistanceUnit.Miles, CultureInfo.GetCultureInfo("de-DE"));

        Assert.AreEqual("0,1 mi", bar.Label);
    }

    [TestMethod]
    [DataRow(0, 120)]
    [DataRow(-1, 120)]
    [DataRow(double.NaN, 120)]
    [DataRow(double.PositiveInfinity, 120)]
    [DataRow(1, 0)]
    [DataRow(1, -10)]
    [DataRow(1, double.NaN)]
    public void Calculate_InvalidScaleOrWidth_ReturnsEmpty(double metersPerPixel, double maxWidthPixels)
    {
        var bar = MapScaleBar.Calculate(metersPerPixel, maxWidthPixels, DistanceUnit.Miles, Invariant);

        Assert.IsFalse(bar.HasData);
        Assert.AreEqual(MapScaleBar.Empty, bar);
    }

    [TestMethod]
    public void Calculate_InvalidUnit_Throws() =>
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MapScaleBar.Calculate(1.0, 120, (DistanceUnit)99));
}
