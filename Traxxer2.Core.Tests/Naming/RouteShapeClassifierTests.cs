using Traxxer2.Core.Naming;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Tests.Naming;

[TestClass]
public class RouteShapeClassifierTests
{
    [TestMethod]
    public void Classify_StraightLine_IsPointToPoint() =>
        Assert.AreEqual(RouteShape.PointToPoint, RouteShapeClassifier.Classify(RouteBuilder.Straight(1000)));

    [TestMethod]
    public void Classify_ThereAndBackTheSameWay_IsOutAndBack() =>
        Assert.AreEqual(RouteShape.OutAndBack, RouteShapeClassifier.Classify(RouteBuilder.OutAndBack(500)));

    [TestMethod]
    public void Classify_SquareBackToTheStart_IsLoop() =>
        Assert.AreEqual(RouteShape.Loop, RouteShapeClassifier.Classify(RouteBuilder.Square(300)));

    [TestMethod]
    public void Classify_SinglePoint_IsPointToPoint() =>
        Assert.AreEqual(RouteShape.PointToPoint, RouteShapeClassifier.Classify([RouteBuilder.Start]));

    [TestMethod]
    public void Resample_KeepsBothEndsAndRespectsTheCap()
    {
        var route = RouteBuilder.Straight(2000);

        var samples = RouteSampler.Resample(route, 150, maxPoints: 5);

        Assert.HasCount(5, samples);
        Assert.AreSame(route[0], samples[0]);
        Assert.AreSame(route[^1], samples[^1]);
    }

    [TestMethod]
    public void EvenlySpaced_TakesTheMiddleOfEachSliceOfTheRoute()
    {
        var route = RouteBuilder.Straight(1000);

        var samples = RouteSampler.EvenlySpaced(route, 4);

        Assert.HasCount(4, samples);
        var expectedMeters = new[] { 125.0, 375.0, 625.0, 875.0 };
        for (var i = 0; i < samples.Count; i++)
            Assert.AreEqual(expectedMeters[i], route[0].DistanceMetersTo(samples[i]), 10);
    }

    [TestMethod]
    public void EvenlySpaced_RouteWithoutMovement_ReturnsTheFirstPoint()
    {
        var route = new[] { RouteBuilder.Start, RouteBuilder.Start };

        var samples = RouteSampler.EvenlySpaced(route, 5);

        Assert.HasCount(1, samples);
        Assert.AreSame(route[0], samples[0]);
    }

    [TestMethod]
    public void Resample_SpacesSamplesByDistance()
    {
        var route = RouteBuilder.Straight(1000);

        var samples = RouteSampler.Resample(route, 100);

        // A sample is taken at the first recorded point at least the interval past the previous one.
        for (var i = 1; i < samples.Count - 1; i++)
            Assert.AreEqual(105, samples[i - 1].DistanceMetersTo(samples[i]), 5.5);
    }
}
