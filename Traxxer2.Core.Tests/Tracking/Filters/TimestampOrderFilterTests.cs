using Traxxer2.Core.Tests.TestData;
using Traxxer2.Core.Tracking.Filters;

namespace Traxxer2.Core.Tests.Tracking.Filters;

[TestClass]
public class TimestampOrderFilterTests
{
    static readonly DateTimeOffset Now = new(2025, 1, 15, 8, 30, 0, TimeSpan.Zero);

    readonly TimestampOrderFilter _filter = new();

    [TestMethod]
    public void Evaluate_NoLastAcceptedLocation_AddsToTrack()
    {
        var decision = _filter.Evaluate(LocationBuilder.At(timestamp: Now), lastAccepted: null);

        Assert.AreEqual(LocationDecision.AddToTrack, decision);
    }

    [TestMethod]
    public void Evaluate_NewerThanLastAccepted_AddsToTrack()
    {
        var last = LocationBuilder.At(timestamp: Now);

        var decision = _filter.Evaluate(LocationBuilder.At(timestamp: Now.AddMilliseconds(1)), last);

        Assert.AreEqual(LocationDecision.AddToTrack, decision);
    }

    [TestMethod]
    public void Evaluate_SameTimestampAsLastAccepted_Rejects()
    {
        var last = LocationBuilder.At(timestamp: Now);

        var decision = _filter.Evaluate(LocationBuilder.At(latitude: 41.0, timestamp: Now), last);

        Assert.AreEqual(LocationDecision.Reject, decision);
    }

    [TestMethod]
    public void Evaluate_OlderThanLastAccepted_Rejects()
    {
        var last = LocationBuilder.At(timestamp: Now);

        var decision = _filter.Evaluate(LocationBuilder.At(latitude: 41.0, timestamp: Now.AddSeconds(-5)), last);

        Assert.AreEqual(LocationDecision.Reject, decision);
    }

    [TestMethod]
    public void Evaluate_ComparesInstantsRegardlessOfOffset()
    {
        var last = LocationBuilder.At(timestamp: Now);
        var sameInstantOtherOffset = Now.ToOffset(TimeSpan.FromHours(-8));

        var decision = _filter.Evaluate(LocationBuilder.At(timestamp: sameInstantOtherOffset), last);

        Assert.AreEqual(LocationDecision.Reject, decision);
    }
}
