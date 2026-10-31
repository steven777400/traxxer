using Microsoft.Extensions.Time.Testing;
using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Tests.TestData;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Tests.Tracking;

[TestClass]
public class SpeedEstimatorTests
{
    const double SpeedTolerance = 0.01;

    readonly FakeTimeProvider _time = new(new DateTimeOffset(2025, 1, 15, 8, 30, 0, TimeSpan.Zero));
    readonly TrackingOptions _options = new();
    readonly SpeedEstimator _estimator;

    readonly Location _start = LocationBuilder.At(40.0, -75.0, accuracy: 5);

    public SpeedEstimatorTests() => _estimator = new SpeedEstimator(_options, _time);

    [TestMethod]
    public void NewEstimator_HasNoSpeed()
    {
        Assert.IsNull(_estimator.MetersPerSecond);
    }

    [TestMethod]
    public void Reset_WithOnlyTheStartFix_HasNoSpeed()
    {
        _estimator.Reset(_start);

        Assert.IsNull(_estimator.MetersPerSecond);
    }

    [TestMethod]
    public void Add_ReportedSpeed_IsUsed()
    {
        _estimator.Reset(_start);

        _estimator.Add(_start.MetersNorthOf(2, secondsLater: 1, speed: 1.5));

        Assert.AreEqual(1.5, _estimator.MetersPerSecond!.Value, SpeedTolerance);
    }

    [TestMethod]
    public void Add_ReportedSpeed_IsPreferredOverTheDistanceCovered()
    {
        _estimator.Reset(_start);

        // 10 m in 1 s would be 10 m/s, but the device says 2.
        _estimator.Add(_start.MetersNorthOf(10, secondsLater: 1, speed: 2));

        Assert.AreEqual(2, _estimator.MetersPerSecond!.Value, SpeedTolerance);
    }

    [TestMethod]
    public void Add_NoReportedSpeed_FallsBackToDistanceOverTime()
    {
        _estimator.Reset(_start);

        _estimator.Add(_start.MetersNorthOf(5, secondsLater: 4));

        Assert.AreEqual(1.25, _estimator.MetersPerSecond!.Value, SpeedTolerance);
    }

    [TestMethod]
    public void Add_NegativeReportedSpeed_FallsBackToDistanceOverTime()
    {
        _estimator.Reset(_start);

        _estimator.Add(_start.MetersNorthOf(4, secondsLater: 2, speed: -1));

        Assert.AreEqual(2, _estimator.MetersPerSecond!.Value, SpeedTolerance);
    }

    [TestMethod]
    public void Add_NaNReportedSpeed_FallsBackToDistanceOverTime()
    {
        _estimator.Reset(_start);

        _estimator.Add(_start.MetersNorthOf(4, secondsLater: 2, speed: double.NaN));

        Assert.AreEqual(2, _estimator.MetersPerSecond!.Value, SpeedTolerance);
    }

    [TestMethod]
    public void Add_FallbackAveragesOverTheWindow()
    {
        // Fixes at 0 s, 1 s, 6 s and 7 s. With a 5 s window only the last two (6 s and 7 s) are still averaged:
        // 3 m in 1 s. Averaging all of them would give about 0.7 m/s.
        var second = _start.MetersNorthOf(1, secondsLater: 1);
        var third = second.MetersNorthOf(1, secondsLater: 5);
        var fourth = third.MetersNorthOf(3, secondsLater: 1);
        _estimator.Reset(_start);
        _estimator.Add(second);
        _estimator.Add(third);
        _estimator.Add(fourth);

        Assert.AreEqual(3, _estimator.MetersPerSecond!.Value, SpeedTolerance);
    }

    [TestMethod]
    public void Add_SparseFixes_KeepAtLeastTwoSoASpeedCanStillBeWorkedOut()
    {
        // The two fixes are further apart than the window but are all there is to go on.
        _estimator.Reset(_start);

        _estimator.Add(_start.MetersNorthOf(60, secondsLater: 30));

        Assert.AreEqual(2, _estimator.MetersPerSecond!.Value, SpeedTolerance);
    }

    [TestMethod]
    public void Add_FixesWithTheSameTimestamp_HaveNoFallbackSpeed()
    {
        _estimator.Reset(_start);

        _estimator.Add(_start.MetersNorthOf(10));

        Assert.IsNull(_estimator.MetersPerSecond);
    }

    [TestMethod]
    public void MetersPerSecond_BelowTheStationaryThreshold_IsNull()
    {
        _estimator.Reset(_start);

        _estimator.Add(_start.MetersNorthOf(0.1, secondsLater: 1, speed: _options.StationarySpeedMetersPerSecond / 2));

        Assert.IsNull(_estimator.MetersPerSecond);
    }

    [TestMethod]
    public void MetersPerSecond_ReportedZero_IsNullRatherThanFallingBack()
    {
        _estimator.Reset(_start);

        // Standing still: the device says 0 even though the fixes wobble a little.
        _estimator.Add(_start.MetersNorthOf(2, secondsLater: 1, speed: 0));

        Assert.IsNull(_estimator.MetersPerSecond);
    }

    [TestMethod]
    public void MetersPerSecond_FallbackBelowTheStationaryThreshold_IsNull()
    {
        _estimator.Reset(_start);

        _estimator.Add(_start.MetersNorthOf(1, secondsLater: 10));

        Assert.IsNull(_estimator.MetersPerSecond);
    }

    [TestMethod]
    public void MetersPerSecond_AtTheStationaryThreshold_IsReported()
    {
        _estimator.Reset(_start);

        _estimator.Add(_start.MetersNorthOf(1, secondsLater: 1, speed: _options.StationarySpeedMetersPerSecond));

        Assert.AreEqual(_options.StationarySpeedMetersPerSecond, _estimator.MetersPerSecond!.Value, SpeedTolerance);
    }

    [TestMethod]
    public void MetersPerSecond_JustInsideTheStaleLimit_IsStillReported()
    {
        _estimator.Reset(_start);
        _estimator.Add(_start.MetersNorthOf(2, secondsLater: 1, speed: 1.5));

        _time.Advance(_options.SpeedStaleAfter);

        Assert.IsNotNull(_estimator.MetersPerSecond);
    }

    [TestMethod]
    public void MetersPerSecond_NoNewFixForTooLong_IsNull()
    {
        _estimator.Reset(_start);
        _estimator.Add(_start.MetersNorthOf(2, secondsLater: 1, speed: 1.5));

        _time.Advance(_options.SpeedStaleAfter + TimeSpan.FromMilliseconds(1));

        Assert.IsNull(_estimator.MetersPerSecond);
    }

    [TestMethod]
    public void Add_AfterGoingStale_ReportsASpeedAgain()
    {
        _estimator.Reset(_start);
        _estimator.Add(_start.MetersNorthOf(2, secondsLater: 1, speed: 1.5));
        _time.Advance(TimeSpan.FromSeconds(30));
        Assert.IsNull(_estimator.MetersPerSecond);

        _estimator.Add(_start.MetersNorthOf(4, secondsLater: 31, speed: 1.8));

        Assert.AreEqual(1.8, _estimator.MetersPerSecond!.Value, SpeedTolerance);
    }

    [TestMethod]
    public void Clear_ForgetsEverything()
    {
        _estimator.Reset(_start);
        _estimator.Add(_start.MetersNorthOf(2, secondsLater: 1, speed: 1.5));

        _estimator.Clear();

        Assert.IsNull(_estimator.MetersPerSecond);
    }

    [TestMethod]
    public void Reset_ForgetsTheFixesOfThePreviousWalk()
    {
        _estimator.Reset(_start);
        _estimator.Add(_start.MetersNorthOf(2, secondsLater: 1, speed: 1.5));

        var newStart = LocationBuilder.At(41.0, -76.0, accuracy: 5, timestamp: _start.Timestamp.AddHours(1));
        _estimator.Reset(newStart);

        Assert.IsNull(_estimator.MetersPerSecond);
    }

    [TestMethod]
    public void Constructor_NullArguments_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => new SpeedEstimator(null!, _time));
        Assert.Throws<ArgumentNullException>(() => new SpeedEstimator(_options, null!));
    }

    [TestMethod]
    public void Add_NullFix_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => _estimator.Add(null!));
    }

    [TestMethod]
    public void Reset_NullStart_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => _estimator.Reset(null!));
    }
}
