using Traxxer2.Core.Tests.TestData;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Tests.Tracking;

[TestClass]
public class SpikeDetectorTests
{
    const double MinLeg = 10;

    [TestMethod]
    public void IsSpike_PointStickingOutBetweenCloseNeighbours_IsTrue()
    {
        var a = LocationBuilder.At();
        var b = a.MetersNorthOf(60);
        var c = a.MetersNorthOf(4);

        Assert.IsTrue(SpikeDetector.IsSpike(a, b, c, MinLeg));
    }

    [TestMethod]
    public void IsSpike_StraightLine_IsFalse()
    {
        var a = LocationBuilder.At();
        var b = a.MetersNorthOf(20);
        var c = a.MetersNorthOf(40);

        Assert.IsFalse(SpikeDetector.IsSpike(a, b, c, MinLeg));
    }

    [TestMethod]
    public void IsSpike_RightAngleTurn_IsFalse()
    {
        // A and C are ~28 m apart, further than either leg (20 m).
        var a = LocationBuilder.At();
        var b = a.MetersNorthOf(20);
        var c = LocationBuilder.At(b.Latitude, b.Longitude + 20 / (111_194.93 * Math.Cos(b.Latitude * Math.PI / 180)));

        Assert.IsFalse(SpikeDetector.IsSpike(a, b, c, MinLeg));
    }

    [TestMethod]
    public void IsSpike_LegsShorterThanTheMinimum_IsFalse()
    {
        // A tight turnaround with short legs, such as the apex of an out-and-back walk.
        var a = LocationBuilder.At();
        var b = a.MetersNorthOf(8);
        var c = a.MetersNorthOf(1);

        Assert.IsFalse(SpikeDetector.IsSpike(a, b, c, MinLeg));
    }

    [TestMethod]
    public void IsSpike_OnlyOneLegShorterThanTheMinimum_IsFalse()
    {
        var a = LocationBuilder.At();
        var b = a.MetersNorthOf(30);
        var c = a.MetersNorthOf(25); // B-C is only 5 m

        Assert.IsFalse(SpikeDetector.IsSpike(a, b, c, MinLeg));
    }

    [TestMethod]
    public void IsSpike_LegsJustAboveTheMinimum_IsTrue()
    {
        var a = LocationBuilder.At();
        var b = a.MetersNorthOf(MinLeg + 2);
        var c = a.MetersNorthOf(0.5);

        Assert.IsTrue(SpikeDetector.IsSpike(a, b, c, MinLeg));
    }

    [TestMethod]
    public void IsSpike_NullArguments_Throw()
    {
        var a = LocationBuilder.At();

        Assert.Throws<ArgumentNullException>(() => SpikeDetector.IsSpike(null!, a, a, MinLeg));
        Assert.Throws<ArgumentNullException>(() => SpikeDetector.IsSpike(a, null!, a, MinLeg));
        Assert.Throws<ArgumentNullException>(() => SpikeDetector.IsSpike(a, a, null!, MinLeg));
    }
}
