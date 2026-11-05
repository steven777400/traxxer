using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Tests.TestData;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Tests.Tracking;

[TestClass]
public class WalkAreaTests
{
    static WalkArea Box(double minLat, double minLon, double maxLat, double maxLon) =>
        new(minLat, minLon, minLat, minLon, maxLat, maxLon);

    [TestMethod]
    public void From_NoPoints_ReturnsNull() => Assert.IsNull(WalkArea.From([]));

    [TestMethod]
    public void From_NonFiniteCoordinate_ReturnsNull() =>
        Assert.IsNull(WalkArea.From([LocationBuilder.At(40, -75), new Location(double.NaN, -75)]));

    [TestMethod]
    public void From_KeepsStartAndBounds()
    {
        var area = WalkArea.From([LocationBuilder.At(40.001, -75.002), LocationBuilder.At(40.003, -75.0), LocationBuilder.At(40.0, -75.001)]);

        Assert.IsNotNull(area);
        Assert.AreEqual(new WalkArea(40.001, -75.002, 40.0, -75.002, 40.003, -75.0), area);
    }

    [TestMethod]
    public void Coordinates_RoundTrip()
    {
        var area = new WalkArea(40.001, -75.002, 40.0, -75.002, 40.003, -75.0);

        Assert.AreEqual(area, WalkArea.FromCoordinates(area.ToCoordinates()));
    }

    [TestMethod]
    public void FromCoordinates_Invalid_ReturnsNull()
    {
        Assert.IsNull(WalkArea.FromCoordinates(null));
        Assert.IsNull(WalkArea.FromCoordinates([1, 2, 3]));
        Assert.IsNull(WalkArea.FromCoordinates([40, -75, 41, -75, 40, -74]));
        Assert.IsNull(WalkArea.FromCoordinates([40, -75, 40, -75, 41, double.NaN]));
        Assert.IsNull(WalkArea.FromCoordinates([95, -75, 40, -75, 41, -74]));
    }

    [TestMethod]
    public void DistanceMetersTo_Inside_IsZero() =>
        Assert.AreEqual(0, Box(40, -75, 40.01, -74.99).DistanceMetersTo(LocationBuilder.At(40.005, -74.995)));

    [TestMethod]
    public void DistanceMetersTo_Outside_MeasuresToNearestEdge()
    {
        var area = Box(40, -75, 40.01, -74.99);
        var north = LocationBuilder.At(40.01, -74.995).MetersNorthOf(1000);

        Assert.AreEqual(1000, area.DistanceMetersTo(north), 5);
    }

    [TestMethod]
    public void Overlaps_SameBox_IsTrue() =>
        Assert.IsTrue(Box(40, -75, 40.01, -74.99).Overlaps(Box(40, -75, 40.01, -74.99)));

    [TestMethod]
    public void Overlaps_DisjointBoxes_IsFalse() =>
        Assert.IsFalse(Box(40, -75, 40.01, -74.99).Overlaps(Box(41, -75, 41.01, -74.99)));

    [TestMethod]
    public void Overlaps_SmallBoxInsideLargeOne_IsTrue() =>
        Assert.IsTrue(Box(40, -75, 40.01, -74.99).Overlaps(Box(40.004, -74.996, 40.005, -74.995)));

    [TestMethod]
    public void Overlaps_BarelyTouching_IsFalse() =>
        Assert.IsFalse(Box(40, -75, 40.01, -74.99).Overlaps(Box(40.009, -74.991, 40.019, -74.981)));

    [TestMethod]
    public void Overlaps_PointsCloseTogether_IsTrueThanksToPadding()
    {
        var a = Box(40, -75, 40, -75);
        var b = Box(40.0001, -75, 40.0001, -75);

        Assert.IsTrue(a.Overlaps(b));
    }
}
