using Microsoft.Maui.Devices.Sensors;
using NSubstitute;
using Traxxer2.Core.Tests.TestData;
using Traxxer2.Core.Tracking;
using Traxxer2.Core.Tracking.Filters;

namespace Traxxer2.Core.Tests.Tracking.Filters;

[TestClass]
public class LocationFilterPipelineTests
{
    static ILocationFilter FilterReturning(LocationDecision decision)
    {
        var filter = Substitute.For<ILocationFilter>();
        filter.Evaluate(Arg.Any<Location>(), Arg.Any<Location?>()).Returns(decision);
        return filter;
    }

    [TestMethod]
    public void Constructor_NullFilters_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new LocationFilterPipeline(null!));
    }

    [TestMethod]
    public void Evaluate_NoFilters_AddsToTrack()
    {
        var pipeline = new LocationFilterPipeline([]);

        Assert.AreEqual(LocationDecision.AddToTrack, pipeline.Evaluate(LocationBuilder.At(), null));
    }

    [TestMethod]
    public void Evaluate_ReturnsMostRestrictiveDecision()
    {
        var pipeline = new LocationFilterPipeline(
        [
            FilterReturning(LocationDecision.AddToTrack),
            FilterReturning(LocationDecision.UpdatePositionOnly),
            FilterReturning(LocationDecision.AddToTrack),
        ]);

        Assert.AreEqual(LocationDecision.UpdatePositionOnly, pipeline.Evaluate(LocationBuilder.At(), null));
    }

    [TestMethod]
    public void Evaluate_StopsAfterReject()
    {
        var rejecting = FilterReturning(LocationDecision.Reject);
        var next = FilterReturning(LocationDecision.AddToTrack);
        var pipeline = new LocationFilterPipeline([rejecting, next]);

        var decision = pipeline.Evaluate(LocationBuilder.At(), null);

        Assert.AreEqual(LocationDecision.Reject, decision);
        next.DidNotReceiveWithAnyArgs().Evaluate(default!, default);
    }

    [TestMethod]
    public void Evaluate_PassesCandidateAndLastAcceptedToEveryFilter()
    {
        var first = FilterReturning(LocationDecision.AddToTrack);
        var second = FilterReturning(LocationDecision.AddToTrack);
        var pipeline = new LocationFilterPipeline([first, second]);
        var candidate = LocationBuilder.At(40.1);
        var lastAccepted = LocationBuilder.At(40.0);

        pipeline.Evaluate(candidate, lastAccepted);

        first.Received(1).Evaluate(candidate, lastAccepted);
        second.Received(1).Evaluate(candidate, lastAccepted);
    }

    [TestMethod]
    public void Evaluate_RealFilters_PoorAccuracyAndSmallMovement_Rejects()
    {
        var options = new TrackingOptions();
        var pipeline = new LocationFilterPipeline([new AccuracyFilter(options), new MinMovementFilter(options)]);
        var last = LocationBuilder.At();

        var decision = pipeline.Evaluate(last.MetersNorthOf(1, accuracy: 80), last);

        Assert.AreEqual(LocationDecision.Reject, decision);
    }

    [TestMethod]
    public void Evaluate_RealFilters_GoodAccuracyAndSmallMovement_UpdatesPositionOnly()
    {
        var options = new TrackingOptions();
        var pipeline = new LocationFilterPipeline([new AccuracyFilter(options), new MinMovementFilter(options)]);
        var last = LocationBuilder.At();

        var decision = pipeline.Evaluate(last.MetersNorthOf(1, accuracy: 5), last);

        Assert.AreEqual(LocationDecision.UpdatePositionOnly, decision);
    }

    [TestMethod]
    public void Evaluate_RealFilters_GoodAccuracyAndLargeMovement_AddsToTrack()
    {
        var options = new TrackingOptions();
        var pipeline = new LocationFilterPipeline([new AccuracyFilter(options), new MinMovementFilter(options)]);
        var last = LocationBuilder.At();

        var decision = pipeline.Evaluate(last.MetersNorthOf(10, accuracy: 5), last);

        Assert.AreEqual(LocationDecision.AddToTrack, decision);
    }
}
