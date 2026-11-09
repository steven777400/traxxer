using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Tests.TestData;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Tests.Tracking;

[TestClass]
public class StopDetectorTests
{
    // Length of one degree of latitude on a sphere of radius 6371 km, as in LocationBuilder.
    const double MetersPerDegree = 111_194.93;
    const double BaseLatitude = 40.0;
    const double BaseLongitude = -75.0;

    static readonly DateTimeOffset Start = new(2025, 1, 15, 8, 30, 0, TimeSpan.Zero);

    readonly TrackingOptions _options = new();
    readonly StopDetector _detector;

    public StopDetectorTests() => _detector = new StopDetector(_options);

    /// <summary>A fix the given meters east and north of the test origin, <paramref name="seconds"/> after the start.</summary>
    static Location Fix(double eastMeters, double northMeters, double seconds) =>
        LocationBuilder.At(
            BaseLatitude + northMeters / MetersPerDegree,
            BaseLongitude + eastMeters / (MetersPerDegree * Math.Cos(BaseLatitude * Math.PI / 180)),
            accuracy: 5,
            timestamp: Start.AddSeconds(seconds));

    /// <summary>Standing still with GPS jitter of a few meters, one fix a second.</summary>
    static Location Jittery(double seconds) =>
        Fix(seconds % 2 == 0 ? 3 : -3, seconds % 3 == 0 ? 2 : -2, seconds);

    void FeedJitterUntil(double lastSecond, double firstSecond = 0)
    {
        for (var second = firstSecond; second <= lastSecond; second++)
            _detector.Add(Jittery(second));
    }

    [TestMethod]
    public void NewDetector_IsNotStopped()
    {
        Assert.IsFalse(_detector.IsStopped);
        Assert.IsNull(_detector.Current);
    }

    [TestMethod]
    public void StandingStill_StopsOnceMinDurationHasPassed()
    {
        FeedJitterUntil(59);
        Assert.IsFalse(_detector.IsStopped);

        _detector.Add(Jittery(60));

        Assert.IsTrue(_detector.IsStopped);
        var stop = _detector.Current!;
        Assert.AreEqual(Start, stop.StartedAt);
        Assert.AreEqual(TimeSpan.FromSeconds(60), stop.Duration);
        Assert.IsLessThan(1.5, stop.Location.DistanceMetersTo(Fix(0, 0, 0)));
    }

    [TestMethod]
    public void StandingStill_ForLessThanMinDuration_IsNotAStop()
    {
        FeedJitterUntil(45);

        Assert.IsFalse(_detector.IsStopped);
    }

    [TestMethod]
    public void MovingInTightCircles_IsAStop()
    {
        // 8 m radius around the origin: nothing is further than 10 m from the center of the loop.
        for (var second = 0; second <= 70; second++)
        {
            var angle = second * 0.3;
            _detector.Add(Fix(8 * Math.Cos(angle), 8 * Math.Sin(angle), second));
        }

        Assert.IsTrue(_detector.IsStopped);
    }

    [TestMethod]
    public void MovingInWideCircles_IsNotAStop()
    {
        for (var second = 0; second <= 120; second++)
        {
            var angle = second * 0.1;
            _detector.Add(Fix(25 * Math.Cos(angle), 25 * Math.Sin(angle), second));
        }

        Assert.IsFalse(_detector.IsStopped);
    }

    [TestMethod]
    public void Walking_IsNeverAStop()
    {
        for (var second = 0; second <= 300; second++)
        {
            _detector.Add(Fix(0, second * 1.4, second));

            Assert.IsFalse(_detector.IsStopped);
        }
    }

    [TestMethod]
    public void WhileStopped_DurationKeepsGrowing()
    {
        FeedJitterUntil(120);

        Assert.IsTrue(_detector.IsStopped);
        Assert.AreEqual(TimeSpan.FromSeconds(120), _detector.Current!.Duration);
    }

    [TestMethod]
    public void WhileStopped_OneFixBeyondTheRadius_DoesNotEndTheStop()
    {
        FeedJitterUntil(65);

        _detector.Add(Fix(0, 40, 66));
        Assert.IsTrue(_detector.IsStopped);

        _detector.Add(Jittery(67));
        Assert.IsTrue(_detector.IsStopped);
        Assert.AreEqual(TimeSpan.FromSeconds(67), _detector.Current!.Duration);
    }

    [TestMethod]
    public void WhileStopped_TwoFixesInARowBeyondTheRadius_EndTheStop()
    {
        FeedJitterUntil(65);

        _detector.Add(Fix(0, 40, 66));
        _detector.Add(Fix(0, 41, 67));

        Assert.IsFalse(_detector.IsStopped);
        Assert.IsNull(_detector.Current);
    }

    [TestMethod]
    public void AfterLeaving_AnotherStopElsewhereIsDetected()
    {
        FeedJitterUntil(65);
        var firstStop = _detector.Current!;

        // Walk away north, then stand still 200 m further on.
        for (var second = 66; second <= 90; second++)
            _detector.Add(Fix(0, (second - 65) * 8, second));
        Assert.IsFalse(_detector.IsStopped);

        for (var second = 91; second <= 160; second++)
            _detector.Add(Fix(3 * (second % 2 == 0 ? 1 : -1), 200 + 2 * (second % 3 == 0 ? 1 : -1), second));

        Assert.IsTrue(_detector.IsStopped);
        Assert.IsGreaterThan(150, _detector.Current!.Location.DistanceMetersTo(firstStop.Location));
        Assert.IsGreaterThan(firstStop.StartedAt, _detector.Current.StartedAt);
    }

    [TestMethod]
    public void GapInFixes_ForgetsWhatCameBefore()
    {
        FeedJitterUntil(10);

        // A silence longer than half the minimum duration: the user could have gone anywhere meanwhile.
        FeedJitterUntil(70, firstSecond: 65);

        Assert.IsFalse(_detector.IsStopped);
    }

    [TestMethod]
    public void TwoFixesFarApartInTime_AreNotAStop()
    {
        _detector.Add(Jittery(0));
        _detector.Add(Jittery(61));

        Assert.IsFalse(_detector.IsStopped);
    }

    [TestMethod]
    public void Stop_CenterAltitudeIsTheAverageOfFixesThatHaveOne()
    {
        for (var second = 0; second <= 60; second++)
        {
            var fix = Jittery(second);
            _detector.Add(second % 2 == 0 ? LocationBuilder.At(fix.Latitude, fix.Longitude, 5, fix.Timestamp, altitude: 100) : fix);
        }

        Assert.IsTrue(_detector.IsStopped);
        Assert.AreEqual(100, _detector.Current!.Location.Altitude!.Value, 0.001);
    }

    [TestMethod]
    public void Reset_ForgetsTheStop()
    {
        FeedJitterUntil(65);
        Assert.IsTrue(_detector.IsStopped);

        _detector.Reset();

        Assert.IsFalse(_detector.IsStopped);
        Assert.IsNull(_detector.Current);
    }
}
