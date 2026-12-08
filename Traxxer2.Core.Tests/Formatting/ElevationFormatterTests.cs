using System.Globalization;
using Traxxer2.Core.Formatting;

namespace Traxxer2.Core.Tests.Formatting;

[TestClass]
public class ElevationFormatterTests
{
    static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    [TestMethod]
    public void MetersToFeet_ConvertsUsingTheInternationalFoot()
    {
        Assert.AreEqual(328.084, ElevationFormatter.MetersToFeet(100), 1e-9);
    }

    [TestMethod]
    public void Format_ShowsWholeFeet()
    {
        // 100 m is 328.084 ft.
        Assert.AreEqual("328 ft", ElevationFormatter.Format(100, Invariant));
    }

    [TestMethod]
    public void Format_Zero_ShowsZeroFeet()
    {
        Assert.AreEqual("0 ft", ElevationFormatter.Format(0, Invariant));
    }

    [TestMethod]
    public void Format_BelowSeaLevel_ShowsANegativeNumber()
    {
        // -10 m is -32.8 ft.
        Assert.AreEqual("-33 ft", ElevationFormatter.Format(-10, Invariant));
    }

    [TestMethod]
    public void Format_JustBelowZero_DoesNotShowNegativeZero()
    {
        Assert.AreEqual("0 ft", ElevationFormatter.Format(-0.05, Invariant));
    }

    [TestMethod]
    public void Format_UsesTheGivenCulture()
    {
        // The minus sign is the only culture-dependent character in a whole number of feet.
        var culture = (CultureInfo)Invariant.Clone();
        culture.NumberFormat.NegativeSign = "~";

        Assert.AreEqual("~33 ft", ElevationFormatter.Format(-10, culture));
    }

    [TestMethod]
    public void FormatSigned_Positive_ShowsAPlusSign()
    {
        Assert.AreEqual("+328 ft", ElevationFormatter.FormatSigned(100, Invariant));
    }

    [TestMethod]
    public void FormatSigned_Negative_ShowsAMinusSign()
    {
        Assert.AreEqual("-33 ft", ElevationFormatter.FormatSigned(-10, Invariant));
    }

    [TestMethod]
    [DataRow(0.0)]
    [DataRow(0.05)]
    [DataRow(-0.05)]
    public void FormatSigned_ZeroOrRoundsToZero_HasNoSign(double meters)
    {
        Assert.AreEqual("0 ft", ElevationFormatter.FormatSigned(meters, Invariant));
    }

    [TestMethod]
    public void FormatSigned_UsesTheGivenCultureSigns()
    {
        var culture = (CultureInfo)Invariant.Clone();
        culture.NumberFormat.PositiveSign = "^";
        culture.NumberFormat.NegativeSign = "~";

        Assert.AreEqual("^33 ft", ElevationFormatter.FormatSigned(10, culture));
        Assert.AreEqual("~33 ft", ElevationFormatter.FormatSigned(-10, culture));
    }

    [TestMethod]
    public void FormatSummary_FormatsRangeGainAndLoss()
    {
        // 32.6136 m = 107 ft, 36.576 m = 120 ft, 51.816 m = 170 ft.
        Assert.AreEqual(
            "↕ 107 ft · ↑ 120 ft · ↓ 170 ft",
            ElevationFormatter.FormatSummary(32.6136, 36.576, 51.816, Invariant));
    }

    [TestMethod]
    public void DescribeSummary_FormatsSpokenSummaryForScreenReaders()
    {
        Assert.AreEqual(
            "Elevation range 107 ft, up 170 ft, down 120 ft.",
            ElevationFormatter.DescribeSummary(32.6136, 51.816, 36.576, Invariant));
    }

    [TestMethod]
    public void FormatOrPlaceholder_WithAnElevation_Formats()
    {
        Assert.AreEqual("328 ft", ElevationFormatter.FormatOrPlaceholder(100, Invariant));
    }

    [TestMethod]
    public void FormatOrPlaceholder_Null_ShowsThePlaceholder()
    {
        Assert.AreEqual(ElevationFormatter.NoElevationText, ElevationFormatter.FormatOrPlaceholder(null, Invariant));
    }

    [TestMethod]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    [DataRow(double.NegativeInfinity)]
    public void FormatOrPlaceholder_NotFinite_ShowsThePlaceholder(double meters)
    {
        Assert.AreEqual(ElevationFormatter.NoElevationText, ElevationFormatter.FormatOrPlaceholder(meters, Invariant));
    }
}
