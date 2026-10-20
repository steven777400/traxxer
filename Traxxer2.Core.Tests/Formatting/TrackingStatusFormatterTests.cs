using System.Globalization;
using Traxxer2.Core.Formatting;

namespace Traxxer2.Core.Tests.Formatting;

[TestClass]
public class TrackingStatusFormatterTests
{
    static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    [TestMethod]
    public void Format_ZeroElapsedAndDistance_ShowsInitialStatus()
    {
        var text = TrackingStatusFormatter.Format(TimeSpan.Zero, 0, provider: Invariant);

        Assert.AreEqual("Time 00:00:00 · Distance 0.00 mi", text);
    }

    [TestMethod]
    public void Format_ElapsedAndDistance_UsesTheSharedFormatters()
    {
        var elapsed = new TimeSpan(1, 12, 34);

        var text = TrackingStatusFormatter.Format(elapsed, 1609.344 * 1.25, provider: Invariant);

        Assert.AreEqual("Time 01:12:34 · Distance 1.25 mi", text);
    }

    [TestMethod]
    public void Format_Kilometers_UsesTheRequestedUnit()
    {
        var text = TrackingStatusFormatter.Format(TimeSpan.FromMinutes(5), 2500, DistanceUnit.Kilometers, Invariant);

        Assert.AreEqual("Time 00:05:00 · Distance 2.50 km", text);
    }

    [TestMethod]
    public void Format_DefaultsToTheSharedDisplayUnit()
    {
        var withDefault = TrackingStatusFormatter.Format(TimeSpan.FromSeconds(1), 1000, provider: Invariant);
        var explicitUnit = TrackingStatusFormatter.Format(
            TimeSpan.FromSeconds(1), 1000, TrackingStatusFormatter.DisplayUnit, Invariant);

        Assert.AreEqual(explicitUnit, withDefault);
    }
}
