using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Tests.Tracking;

[TestClass]
public class TrackBearingEstimatorTests
{
    // About 111 m per 0.001 degree of latitude.
    static Location At(double lat, double lon, double? speed = null, double? course = null) =>
        new(lat, lon) { Speed = speed, Course = course };

    [TestMethod]
    public void FirstFix_HasNoBearing()
    {
        var estimator = new TrackBearingEstimator();

        Assert.IsFalse(estimator.Add(At(40, -75)));
        Assert.IsNull(estimator.Bearing);
    }

    [TestMethod]
    public void MovingNorth_GivesBearingNearZero()
    {
        var estimator = new TrackBearingEstimator();
        estimator.Add(At(40, -75));

        Assert.IsTrue(estimator.Add(At(40.001, -75)));
        var bearing = estimator.Bearing!.Value;
        Assert.IsTrue(bearing < 1 || bearing > 359, $"Bearing was {bearing}");
    }

    [TestMethod]
    public void MovingEast_GivesBearingNear90()
    {
        var estimator = new TrackBearingEstimator();
        estimator.Add(At(40, -75));
        estimator.Add(At(40, -74.999));

        Assert.AreEqual(90, estimator.Bearing!.Value, 1);
    }

    [TestMethod]
    public void SmallMovement_KeepsLastBearing()
    {
        var estimator = new TrackBearingEstimator();
        estimator.Add(At(40, -75));
        estimator.Add(At(40, -74.999));
        var before = estimator.Bearing;

        Assert.IsFalse(estimator.Add(At(40.00002, -74.999)));
        Assert.AreEqual(before, estimator.Bearing);
    }

    [TestMethod]
    public void SlowSpeed_KeepsLastBearing()
    {
        var estimator = new TrackBearingEstimator();
        estimator.Add(At(40, -75));
        estimator.Add(At(40, -74.999));
        var before = estimator.Bearing;

        Assert.IsFalse(estimator.Add(At(40.001, -74.999, speed: 0.1, course: 0)));
        Assert.AreEqual(before, estimator.Bearing);
    }

    [TestMethod]
    public void ValidCourse_IsUsedWhenMoving()
    {
        var estimator = new TrackBearingEstimator();

        Assert.IsTrue(estimator.Add(At(40, -75, speed: 1.5, course: 180)));
        Assert.AreEqual(180, estimator.Bearing!.Value, 0.001);
    }

    [TestMethod]
    public void Smoothing_TakesShorterArcAcrossNorth()
    {
        var estimator = new TrackBearingEstimator();
        estimator.Add(At(40, -75, speed: 1.5, course: 350));
        estimator.Add(At(40, -75, speed: 1.5, course: 10));

        Assert.AreEqual(0, TrackBearingEstimator.Blend(350, 10, 0.5), 0.001);
        var bearing = estimator.Bearing!.Value;
        Assert.IsTrue(bearing < 1 || bearing > 359, $"Bearing was {bearing}");
    }

    [TestMethod]
    public void Reset_ClearsBearing()
    {
        var estimator = new TrackBearingEstimator();
        estimator.Add(At(40, -75, speed: 1.5, course: 90));

        estimator.Reset();

        Assert.IsNull(estimator.Bearing);
    }
}
