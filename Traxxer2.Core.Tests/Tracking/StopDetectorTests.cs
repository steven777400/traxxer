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

    readonly TrackingOptions _options = new() { StopMinDuration = TimeSpan.FromSeconds(60) };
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
    public void DefaultOptions_RequireTwoMinutesBeforeStopping()
    {
        var detector = new StopDetector(new TrackingOptions());
        for (var second = 0; second < 120; second++)
            detector.Add(Jittery(second));

        Assert.IsFalse(detector.IsStopped);

        detector.Add(Jittery(120));

        Assert.IsTrue(detector.IsStopped);
        Assert.AreEqual(TimeSpan.FromSeconds(120), detector.Current!.Duration);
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

    /// <summary>Standing still <paramref name="eastMeters"/> east of the origin, with the same jitter as <see cref="Jittery"/>.</summary>
    static Location JitteryAt(double eastMeters, double seconds) =>
        Fix(eastMeters + (seconds % 2 == 0 ? 3 : -3), seconds % 3 == 0 ? 2 : -2, seconds);

    void FeedJitterAt(double eastMeters, double firstSecond, double lastSecond)
    {
        for (var second = firstSecond; second <= lastSecond; second++)
            _detector.Add(JitteryAt(eastMeters, second));
    }

    [TestMethod]
    public void ShufflingOutOfTheRadius_ContinuesTheStopInsteadOfStartingAnother()
    {
        FeedJitterAt(0, 0, 65);
        var firstStop = _detector.Current!;

        // 15 m along: the first stop ends, but the user stays put again at once.
        FeedJitterAt(15, 66, 130);

        Assert.IsTrue(_detector.IsStopped);
        Assert.IsTrue(_detector.ContinuesPreviousStop);
        var stop = _detector.Current!;
        Assert.AreEqual(firstStop.StartedAt, stop.StartedAt);
        Assert.AreEqual(TimeSpan.FromSeconds(130), stop.Duration);

        // Between the two places, nearer the first where the user stayed longer.
        var distanceToFirst = stop.Location.DistanceMetersTo(Fix(0, 0, 0));
        Assert.IsGreaterThan(5, distanceToFirst);
        Assert.IsLessThan(8.5, distanceToFirst);
    }

    [TestMethod]
    public void ContinuedStop_KeepsGrowingAndEndsWhenTheUserLeaves()
    {
        FeedJitterAt(0, 0, 65);
        FeedJitterAt(15, 66, 130);

        FeedJitterAt(15, 131, 200);
        Assert.AreEqual(TimeSpan.FromSeconds(200), _detector.Current!.Duration);

        _detector.Add(Fix(100, 0, 201));
        _detector.Add(Fix(101, 0, 202));

        Assert.IsFalse(_detector.IsStopped);
        Assert.IsFalse(_detector.ContinuesPreviousStop);
    }

    [TestMethod]
    public void SeveralNeighbouringStops_BecomeOne()
    {
        FeedJitterAt(0, 0, 65);
        FeedJitterAt(14, 66, 130);
        FeedJitterAt(28, 131, 195);

        Assert.IsTrue(_detector.IsStopped);
        Assert.AreEqual(Start, _detector.Current!.StartedAt);
        Assert.AreEqual(TimeSpan.FromSeconds(195), _detector.Current.Duration);
    }

    [TestMethod]
    public void NextStopFarAway_IsANewStop()
    {
        FeedJitterAt(0, 0, 65);
        var firstStop = _detector.Current!;

        FeedJitterAt(50, 66, 130);

        Assert.IsTrue(_detector.IsStopped);
        Assert.IsFalse(_detector.ContinuesPreviousStop);
        Assert.IsGreaterThan(firstStop.StartedAt, _detector.Current!.StartedAt);
        Assert.IsLessThan(70, _detector.Current.Duration.TotalSeconds);
    }

    [TestMethod]
    public void NextStopNearbyButMuchLater_IsANewStop()
    {
        FeedJitterAt(0, 0, 65);
        var firstStop = _detector.Current!;

        // Two fixes beyond the radius end the stop, then nothing for 33 s before the user stays put again nearby.
        _detector.Add(JitteryAt(15, 66));
        _detector.Add(JitteryAt(15, 67));
        FeedJitterAt(15, 100, 160);

        Assert.IsTrue(_detector.IsStopped);
        Assert.IsFalse(_detector.ContinuesPreviousStop);
        Assert.IsGreaterThan(firstStop.StartedAt, _detector.Current!.StartedAt);
    }

    [TestMethod]
    public void Reset_ForgetsTheStopThatEndedSoItIsNotContinued()
    {
        FeedJitterAt(0, 0, 65);
        _detector.Add(JitteryAt(15, 66));
        _detector.Add(JitteryAt(15, 67));
        Assert.IsFalse(_detector.IsStopped);

        _detector.Reset();
        FeedJitterAt(15, 68, 130);

        Assert.IsTrue(_detector.IsStopped);
        Assert.IsFalse(_detector.ContinuesPreviousStop);
        Assert.AreEqual(Start.AddSeconds(68), _detector.Current!.StartedAt);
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
