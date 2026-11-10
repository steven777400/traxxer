using Traxxer2.Core.Tests.TestData;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Tests.Tracking;

[TestClass]
public class ReturnTimeEstimatorTests
{
    static readonly DateTimeOffset Start = new(2025, 1, 15, 8, 30, 0, TimeSpan.Zero);

    static WalkStop StopOf(TimeSpan duration) =>
        new(LocationBuilder.At(40, -75, accuracy: 5, timestamp: Start), Start, duration);

    static double Seconds(TimeSpan time) => time.TotalSeconds;

    [TestMethod]
    public void NoRoute_TakesNoTime()
    {
        var time = ReturnTimeEstimator.Estimate(0, 1000, TimeSpan.FromMinutes(10), []);

        Assert.AreEqual(TimeSpan.Zero, time);
    }

    [TestMethod]
    public void NegativeRoute_TakesNoTime()
    {
        var time = ReturnTimeEstimator.Estimate(-5, 1000, TimeSpan.FromMinutes(10), []);

        Assert.AreEqual(TimeSpan.Zero, time);
    }

    [TestMethod]
    public void NullStops_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() =>
            ReturnTimeEstimator.Estimate(100, 100, TimeSpan.FromMinutes(5), null!));
    }

    [TestMethod]
    public void BeforeEnoughMovingTime_UsesTheFallbackSpeed()
    {
        // 30 s of walking is too little to trust: 1341 m at 1.341 m/s is 1000 s, whatever the walk's own pace.
        var time = ReturnTimeEstimator.Estimate(1341, 100, TimeSpan.FromSeconds(30), []);

        Assert.AreEqual(1000, Seconds(time), 0.01);
    }

    [TestMethod]
    public void WithEnoughMovingTime_UsesTheAverageSpeedOfTheWalk()
    {
        // 600 m in 300 s is 2 m/s, so 600 m back takes 300 s.
        var time = ReturnTimeEstimator.Estimate(600, 600, TimeSpan.FromSeconds(300), []);

        Assert.AreEqual(300, Seconds(time), 0.01);
    }

    [TestMethod]
    public void TimeSpentStopped_IsLeftOutOfTheAverage()
    {
        // 600 m over 400 s with a 100 s stop: 300 s moving, so 2 m/s, not 1.5 m/s.
        var time = ReturnTimeEstimator.Estimate(600, 600, TimeSpan.FromSeconds(400), [StopOf(TimeSpan.FromSeconds(100))]);

        Assert.AreEqual(300, Seconds(time), 0.01);
    }

    [TestMethod]
    public void SeveralStops_AreAllLeftOut()
    {
        var stops = new[] { StopOf(TimeSpan.FromSeconds(60)), StopOf(TimeSpan.FromSeconds(40)) };

        var time = ReturnTimeEstimator.Estimate(600, 600, TimeSpan.FromSeconds(400), stops);

        Assert.AreEqual(300, Seconds(time), 0.01);
    }

    [TestMethod]
    public void MostlyStopped_FallsBackBecauseTheMovingTimeIsTooShort()
    {
        // 400 s elapsed, but 360 s of it stopped: 40 s moving is below the minimum.
        var time = ReturnTimeEstimator.Estimate(1341, 80, TimeSpan.FromSeconds(400), [StopOf(TimeSpan.FromSeconds(360))]);

        Assert.AreEqual(1000, Seconds(time), 0.01);
    }

    [TestMethod]
    public void StopsLongerThanTheWalk_FallBack()
    {
        // A stop still under way can be longer than the elapsed time suggests; moving time never goes below zero.
        var time = ReturnTimeEstimator.Estimate(1341, 0, TimeSpan.FromSeconds(100), [StopOf(TimeSpan.FromSeconds(500))]);

        Assert.AreEqual(1000, Seconds(time), 0.01);
    }

    [TestMethod]
    public void AverageNoFasterThanStandingStill_FallsBack()
    {
        // 5 m in 200 s of "moving" time is 0.025 m/s, which would give an absurd time back.
        var time = ReturnTimeEstimator.Estimate(1341, 5, TimeSpan.FromSeconds(200), []);

        Assert.AreEqual(1000, Seconds(time), 0.01);
    }

    [TestMethod]
    public void CustomOptions_ChangeTheFallbackAndTheMinimumMovingTime()
    {
        var options = new TrackingOptions
        {
            ReturnFallbackSpeedMetersPerSecond = 2,
            ReturnMinMovingTime = TimeSpan.FromSeconds(10),
        };

        // 20 s of walking is enough under these options: 100 m in 20 s is 5 m/s.
        var average = ReturnTimeEstimator.Estimate(500, 100, TimeSpan.FromSeconds(20), [], options);
        // 5 s is not, so the 2 m/s fallback applies.
        var fallback = ReturnTimeEstimator.Estimate(500, 100, TimeSpan.FromSeconds(5), [], options);

        Assert.AreEqual(100, Seconds(average), 0.01);
        Assert.AreEqual(250, Seconds(fallback), 0.01);
    }
}
