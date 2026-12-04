using Traxxer2.Core.Tests.TestData;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Tests.Tracking;

[TestClass]
public class ReturnToStartDetectorTests
{
    readonly TrackingOptions _options = new()
    {
        AutoStopArrivalRadiusMeters = 20,
        AutoStopDepartureMeters = 50,
    };

    readonly ReturnToStartDetector _detector;

    public ReturnToStartDetectorTests() => _detector = new ReturnToStartDetector(_options);

    [TestMethod]
    public void Add_BeforeStart_DoesNothing()
    {
        var origin = LocationBuilder.At();

        Assert.IsFalse(_detector.Add(origin.MetersNorthOf(100)));
        Assert.IsFalse(_detector.Add(origin.MetersNorthOf(100)));
        Assert.IsFalse(_detector.IsArmed);
        Assert.IsFalse(_detector.HasReturned);
    }

    [TestMethod]
    public void Add_HoveringNearStart_NeverArmsOrTriggers()
    {
        var start = LocationBuilder.At();
        _detector.Start(start);

        Assert.IsFalse(_detector.Add(start.MetersNorthOf(10)));
        Assert.IsFalse(_detector.Add(start.MetersNorthOf(45)));
        Assert.IsFalse(_detector.Add(start.MetersNorthOf(5)));
        Assert.IsFalse(_detector.Add(start));

        Assert.IsFalse(_detector.IsArmed);
        Assert.IsFalse(_detector.HasReturned);
    }

    [TestMethod]
    public void Add_SingleFixBeyondDeparture_DoesNotArm()
    {
        var start = LocationBuilder.At();
        _detector.Start(start);

        Assert.IsFalse(_detector.Add(start.MetersNorthOf(80)));
        Assert.IsFalse(_detector.IsArmed);

        Assert.IsFalse(_detector.Add(start.MetersNorthOf(10)));
        Assert.IsFalse(_detector.Add(start));
        Assert.IsFalse(_detector.IsArmed);
        Assert.IsFalse(_detector.HasReturned);
    }

    [TestMethod]
    public void Add_TwoConsecutiveFixesBeyondDeparture_ArmsDetector()
    {
        var start = LocationBuilder.At();
        _detector.Start(start);

        _detector.Add(start.MetersNorthOf(51));
        Assert.IsFalse(_detector.IsArmed);

        _detector.Add(start.MetersNorthOf(55));
        Assert.IsTrue(_detector.IsArmed);
        Assert.IsFalse(_detector.HasReturned);
    }

    [TestMethod]
    public void Add_OnceArmed_SingleFixInsideArrivalRadius_DoesNotTrigger()
    {
        var start = LocationBuilder.At();
        _detector.Start(start);
        _detector.Add(start.MetersNorthOf(60));
        _detector.Add(start.MetersNorthOf(65));

        Assert.IsFalse(_detector.Add(start.MetersNorthOf(5)));
        Assert.IsFalse(_detector.HasReturned);

        // Moving back out resets the confirmation count.
        Assert.IsFalse(_detector.Add(start.MetersNorthOf(30)));
        Assert.IsFalse(_detector.Add(start.MetersNorthOf(5)));
        Assert.IsFalse(_detector.HasReturned);
    }

    [TestMethod]
    public void Add_OnceArmed_TwoConsecutiveFixesInsideArrivalRadius_ReportsReturned()
    {
        var start = LocationBuilder.At();
        _detector.Start(start);
        _detector.Add(start.MetersNorthOf(60));
        _detector.Add(start.MetersNorthOf(65));

        Assert.IsFalse(_detector.Add(start.MetersNorthOf(15)));
        Assert.IsTrue(_detector.Add(start.MetersNorthOf(10)));
        Assert.IsTrue(_detector.HasReturned);
    }

    [TestMethod]
    public void Add_WalkingPastStart_ClearsHasReturnedWhenLeavingAgain()
    {
        var start = LocationBuilder.At();
        _detector.Start(start);
        _detector.Add(start.MetersNorthOf(60));
        _detector.Add(start.MetersNorthOf(65));

        _detector.Add(start.MetersNorthOf(10));
        Assert.IsTrue(_detector.Add(start.MetersNorthOf(5)));
        Assert.IsTrue(_detector.HasReturned);

        // Continuing past the start (e.g. when auto-stop was toggled off) clears HasReturned.
        Assert.IsFalse(_detector.Add(start.MetersNorthOf(30)));
        Assert.IsTrue(_detector.IsArmed);
        Assert.IsFalse(_detector.HasReturned);

        // Returning on the next lap triggers again after two fixes.
        Assert.IsFalse(_detector.Add(start.MetersNorthOf(10)));
        Assert.IsTrue(_detector.Add(start.MetersNorthOf(5)));
        Assert.IsTrue(_detector.HasReturned);
    }

    [TestMethod]
    public void Add_WhenArrivalRadiusIsZero_IsDisabled()
    {
        var detector = new ReturnToStartDetector(new TrackingOptions { AutoStopArrivalRadiusMeters = 0 });
        var start = LocationBuilder.At();
        detector.Start(start);

        detector.Add(start.MetersNorthOf(100));
        detector.Add(start.MetersNorthOf(110));
        Assert.IsFalse(detector.Add(start));
        Assert.IsFalse(detector.Add(start));

        Assert.IsFalse(detector.IsArmed);
        Assert.IsFalse(detector.HasReturned);
    }

    [TestMethod]
    public void Add_WhenDepartureLessThanArrivalRadius_ClampsDepartureToArrivalRadius()
    {
        var detector = new ReturnToStartDetector(new TrackingOptions
        {
            AutoStopArrivalRadiusMeters = 20,
            AutoStopDepartureMeters = 5,
        });
        var start = LocationBuilder.At();
        detector.Start(start);

        // 15 m is above departure (5 m) but still inside the 20 m arrival radius, so it must not arm.
        detector.Add(start.MetersNorthOf(15));
        detector.Add(start.MetersNorthOf(15));
        Assert.IsFalse(detector.IsArmed);

        detector.Add(start.MetersNorthOf(25));
        detector.Add(start.MetersNorthOf(25));
        Assert.IsTrue(detector.IsArmed);
    }

    [TestMethod]
    public void Start_ClearsPriorArmedAndReturnedState()
    {
        var start = LocationBuilder.At();
        _detector.Start(start);
        _detector.Add(start.MetersNorthOf(60));
        _detector.Add(start.MetersNorthOf(65));
        _detector.Add(start.MetersNorthOf(5));
        Assert.IsTrue(_detector.Add(start));

        _detector.Start(start);

        Assert.IsFalse(_detector.IsArmed);
        Assert.IsFalse(_detector.HasReturned);
        Assert.IsFalse(_detector.Add(start));
        Assert.IsFalse(_detector.Add(start));
    }

    [TestMethod]
    public void Reset_ForgetsStartAndState()
    {
        var start = LocationBuilder.At();
        _detector.Start(start);
        _detector.Add(start.MetersNorthOf(60));
        _detector.Add(start.MetersNorthOf(65));

        _detector.Reset();

        Assert.IsFalse(_detector.IsArmed);
        Assert.IsFalse(_detector.HasReturned);
        Assert.IsFalse(_detector.Add(start));
        Assert.IsFalse(_detector.Add(start));
    }

    [TestMethod]
    public void NullArguments_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => new ReturnToStartDetector(null!));
        Assert.Throws<ArgumentNullException>(() => _detector.Start(null!));
        Assert.Throws<ArgumentNullException>(() => _detector.Add(null!));
    }
}
