using Traxxer2.Core.Tests.TestData;
using Traxxer2.Core.Tracking;
using Traxxer2.Core.Tracking.Filters;

namespace Traxxer2.Core.Tests.Tracking.Filters;

[TestClass]
public class MinMovementFilterTests
{
    static MinMovementFilter CreateFilter(double minMovementMeters = 3) =>
        new(new TrackingOptions { MinMovementMeters = minMovementMeters });

    [TestMethod]
    public void Evaluate_NoLastAcceptedLocation_AddsToTrack()
    {
        var decision = CreateFilter().Evaluate(LocationBuilder.At(), lastAccepted: null);

        Assert.AreEqual(LocationDecision.AddToTrack, decision);
    }

    [TestMethod]
    public void Evaluate_SameLocation_UpdatesPositionOnly()
    {
        var last = LocationBuilder.At();

        var decision = CreateFilter().Evaluate(LocationBuilder.At(), last);

        Assert.AreEqual(LocationDecision.UpdatePositionOnly, decision);
    }

    [TestMethod]
    [DataRow(0.5)]
    [DataRow(2.5)]
    public void Evaluate_MovedLessThanThreshold_UpdatesPositionOnly(double meters)
    {
        var last = LocationBuilder.At();

        var decision = CreateFilter().Evaluate(last.MetersNorthOf(meters), last);

        Assert.AreEqual(LocationDecision.UpdatePositionOnly, decision);
    }

    [TestMethod]
    [DataRow(3.5)]
    [DataRow(50.0)]
    public void Evaluate_MovedMoreThanThreshold_AddsToTrack(double meters)
    {
        var last = LocationBuilder.At();

        var decision = CreateFilter().Evaluate(last.MetersNorthOf(meters), last);

        Assert.AreEqual(LocationDecision.AddToTrack, decision);
    }

    [TestMethod]
    public void Evaluate_UsesConfiguredThreshold()
    {
        var last = LocationBuilder.At();
        var filter = CreateFilter(minMovementMeters: 10);

        Assert.AreEqual(LocationDecision.UpdatePositionOnly, filter.Evaluate(last.MetersNorthOf(8), last));
        Assert.AreEqual(LocationDecision.AddToTrack, filter.Evaluate(last.MetersNorthOf(12), last));
    }
}
