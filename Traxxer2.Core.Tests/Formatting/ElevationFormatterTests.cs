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
