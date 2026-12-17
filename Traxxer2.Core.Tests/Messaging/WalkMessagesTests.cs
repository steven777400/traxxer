using System.Globalization;
using Traxxer2.Core.Formatting;
using Traxxer2.Core.Messaging;
using Traxxer2.Core.Tests.TestData;

namespace Traxxer2.Core.Tests.Messaging;

[TestClass]
public class WalkMessagesTests
{
    static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    [TestMethod]
    public void AutoStopped_IncludesTotalTimeAndDistanceOnTheFirstLine()
    {
        var walk = WalkBuilder.Create(distanceMeters: DistanceFormatter.MetersPerMile * 1.25) with
        {
            Duration = new TimeSpan(1, 12, 34),
        };

        var message = WalkMessages.AutoStopped(walk, provider: Invariant);

        Assert.AreEqual("Walk stopped", message.Title);
        Assert.AreEqual(
            "Time 01:12:34 · Distance 1.25 mi\nYou returned to the start, so Traxxer stopped tracking your walk. You can resume it if you want to continue.",
            message.Body);
    }

    [TestMethod]
    public void AutoStopped_Kilometers_UsesTheRequestedUnit()
    {
        var walk = WalkBuilder.Create(distanceMeters: 2500) with
        {
            Duration = TimeSpan.FromMinutes(25),
        };

        var message = WalkMessages.AutoStopped(walk, DistanceUnit.Kilometers, Invariant);

        StringAssert.StartsWith(message.Body, "Time 00:25:00 · Distance 2.50 km\n");
    }

    [TestMethod]
    public void AutoStopped_DefaultsToTheSharedDisplayUnit()
    {
        var walk = WalkBuilder.Create(distanceMeters: 1000);

        var withDefault = WalkMessages.AutoStopped(walk, provider: Invariant);
        var explicitUnit = WalkMessages.AutoStopped(walk, TrackingStatusFormatter.DisplayUnit, Invariant);

        Assert.AreEqual(explicitUnit, withDefault);
    }

    [TestMethod]
    public void AutoStopped_NullWalk_Throws() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => WalkMessages.AutoStopped(null!));
}
