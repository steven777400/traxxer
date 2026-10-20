using Traxxer2.Core.Tests.TestData;
using Traxxer2.Core.Tracking;
using Traxxer2.Core.Tracking.Filters;

namespace Traxxer2.Core.Tests.Tracking.Filters;

[TestClass]
public class AccuracyFilterTests
{
    static AccuracyFilter CreateFilter(double maxAccuracyMeters = 25) =>
        new(new TrackingOptions { MaxAccuracyMeters = maxAccuracyMeters });

    [TestMethod]
    [DataRow(1.0)]
    [DataRow(10.0)]
    [DataRow(25.0)]
    public void Evaluate_AccuracyWithinLimit_AddsToTrack(double accuracy)
    {
        var decision = CreateFilter().Evaluate(LocationBuilder.At(accuracy: accuracy), lastAccepted: null);

        Assert.AreEqual(LocationDecision.AddToTrack, decision);
    }

    [TestMethod]
    [DataRow(25.1)]
    [DataRow(100.0)]
    public void Evaluate_AccuracyAboveLimit_Rejects(double accuracy)
    {
        var decision = CreateFilter().Evaluate(LocationBuilder.At(accuracy: accuracy), lastAccepted: null);

        Assert.AreEqual(LocationDecision.Reject, decision);
    }

    [TestMethod]
    public void Evaluate_NoAccuracyReported_AddsToTrack()
    {
        var decision = CreateFilter().Evaluate(LocationBuilder.At(accuracy: null), lastAccepted: null);

        Assert.AreEqual(LocationDecision.AddToTrack, decision);
    }

    [TestMethod]
    public void Evaluate_UsesConfiguredLimit()
    {
        var filter = CreateFilter(maxAccuracyMeters: 5);

        Assert.AreEqual(LocationDecision.Reject, filter.Evaluate(LocationBuilder.At(accuracy: 6), null));
        Assert.AreEqual(LocationDecision.AddToTrack, filter.Evaluate(LocationBuilder.At(accuracy: 5), null));
    }
}
