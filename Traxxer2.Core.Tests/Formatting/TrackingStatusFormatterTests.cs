using System.Globalization;
using Traxxer2.Core.Formatting;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Tests.Formatting;

[TestClass]
public class TrackingStatusFormatterTests
{
    static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    static readonly CultureInfo UsCulture = CultureInfo.GetCultureInfo("en-US");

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

    [TestMethod]
    public void Format_WithNullReturnEstimate_MatchesStandardFormat()
    {
        var text = TrackingStatusFormatter.Format(
            new TimeSpan(0, 12, 34), 1609.344 * 1.25, returnEstimate: null, provider: Invariant);

        Assert.AreEqual("Time 00:12:34 · Distance 1.25 mi", text);
    }

    [TestMethod]
    public void Format_WithReturnEstimate_AddsSecondLineWithDurationAndArrivalTime()
    {
        var arrival = new DateTimeOffset(2025, 1, 15, 9, 42, 0, TimeSpan.Zero);
        var estimate = new ReturnEstimate(1200, TimeSpan.FromMinutes(17), arrival);

        var usText = TrackingStatusFormatter.Format(
            new TimeSpan(0, 12, 34), 1609.344 * 1.25, estimate, provider: UsCulture);
        var invariantText = TrackingStatusFormatter.Format(
            new TimeSpan(0, 12, 34), 1609.344 * 1.25, estimate, provider: Invariant);

        Assert.AreEqual("Time 00:12:34 · Distance 1.25 mi\nReturn 17 min (9:42 AM)", usText);
        Assert.AreEqual("Time 00:12:34 · Distance 1.25 mi\nReturn 17 min (09:42)", invariantText);
    }

    [TestMethod]
    public void FormatCompact_WithNullReturnEstimate_MatchesStandardFormat()
    {
        var text = TrackingStatusFormatter.FormatCompact(
            new TimeSpan(0, 12, 34), 1609.344 * 1.25, returnEstimate: null, provider: Invariant);

        Assert.AreEqual("Time 00:12:34 · Distance 1.25 mi", text);
    }

    [TestMethod]
    public void FormatCompact_WithReturnEstimate_ProducesSingleCompactLine()
    {
        var arrival = new DateTimeOffset(2025, 1, 15, 9, 42, 0, TimeSpan.Zero);
        var estimate = new ReturnEstimate(1200, TimeSpan.FromMinutes(17), arrival);

        var usText = TrackingStatusFormatter.FormatCompact(
            new TimeSpan(0, 12, 34), 1609.344 * 1.25, estimate, provider: UsCulture);
        var kmText = TrackingStatusFormatter.FormatCompact(
            new TimeSpan(1, 5, 0), 2500, new ReturnEstimate(2500, TimeSpan.FromMinutes(65), arrival), DistanceUnit.Kilometers, Invariant);

        Assert.AreEqual("00:12:34 · 1.25 mi · Return 17 min (9:42 AM)", usText);
        Assert.AreEqual("01:05:00 · 2.50 km · Return 1 h 05 min (09:42)", kmText);
    }

    [TestMethod]
    public void FormatReturn_UnderAMinute_ShowsLessThanOneMinute()
    {
        var arrival = new DateTimeOffset(2025, 1, 15, 9, 42, 20, TimeSpan.Zero);
        var estimate = new ReturnEstimate(20, TimeSpan.FromSeconds(15), arrival);

        Assert.AreEqual("Return < 1 min (9:42 AM)", TrackingStatusFormatter.FormatReturn(estimate, UsCulture));
    }

    [TestMethod]
    public void FormatReturn_NullEstimate_Throws() =>
        Assert.Throws<ArgumentNullException>(() => TrackingStatusFormatter.FormatReturn(null!));
}
