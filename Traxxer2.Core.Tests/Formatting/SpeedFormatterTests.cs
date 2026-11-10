using System.Globalization;
using Traxxer2.Core.Formatting;

namespace Traxxer2.Core.Tests.Formatting;

[TestClass]
public class SpeedFormatterTests
{
    static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    [TestMethod]
    public void AverageMetersPerSecond_DividesDistanceByDuration()
    {
        Assert.AreEqual(2.0, SpeedFormatter.AverageMetersPerSecond(1200, TimeSpan.FromMinutes(10)), 1e-9);
    }

    [TestMethod]
    public void AverageMetersPerSecond_ZeroDuration_IsZero()
    {
        Assert.AreEqual(0, SpeedFormatter.AverageMetersPerSecond(500, TimeSpan.Zero));
    }

    [TestMethod]
    public void AverageMetersPerSecond_NegativeDuration_IsZero()
    {
        Assert.AreEqual(0, SpeedFormatter.AverageMetersPerSecond(500, TimeSpan.FromSeconds(-5)));
    }

    [TestMethod]
    public void Abbreviation_MatchesTheUnit()
    {
        Assert.AreEqual("mph", SpeedFormatter.Abbreviation(DistanceUnit.Miles));
        Assert.AreEqual("km/h", SpeedFormatter.Abbreviation(DistanceUnit.Kilometers));
    }

    [TestMethod]
    public void Abbreviation_UnknownUnit_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => SpeedFormatter.Abbreviation((DistanceUnit)99));
    }

    [TestMethod]
    public void Format_Zero_ShowsZeroMph()
    {
        Assert.AreEqual("0.0 mph", SpeedFormatter.Format(0, provider: Invariant));
    }

    [TestMethod]
    public void Format_DefaultsToMiles()
    {
        // One mile in one hour.
        Assert.AreEqual("1.0 mph", SpeedFormatter.Format(1609.344 / 3600, provider: Invariant));
    }

    [TestMethod]
    public void Format_RoundsToOneDecimal()
    {
        // 1.25 m/s is 2.796 mph.
        Assert.AreEqual("2.8 mph", SpeedFormatter.Format(1.25, DistanceUnit.Miles, Invariant));
    }

    [TestMethod]
    public void Format_Kilometers_UsesKmPerHour()
    {
        // 2.5 m/s is 9 km/h.
        Assert.AreEqual("9.0 km/h", SpeedFormatter.Format(2.5, DistanceUnit.Kilometers, Invariant));
    }

    [TestMethod]
    public void Format_UsesProvidedCulture()
    {
        Assert.AreEqual("9,0 km/h", SpeedFormatter.Format(2.5, DistanceUnit.Kilometers, new CultureInfo("de-DE")));
    }

    [TestMethod]
    public void FormatOrPlaceholder_Null_ShowsThePlaceholder()
    {
        Assert.AreEqual("--", SpeedFormatter.FormatOrPlaceholder(null, provider: Invariant));
        Assert.AreEqual(SpeedFormatter.NoSpeedText, SpeedFormatter.FormatOrPlaceholder(null));
    }

    [TestMethod]
    public void FormatOrPlaceholder_Value_FormatsLikeFormat()
    {
        Assert.AreEqual(
            SpeedFormatter.Format(1.25, DistanceUnit.Miles, Invariant),
            SpeedFormatter.FormatOrPlaceholder(1.25, DistanceUnit.Miles, Invariant));
        Assert.AreEqual("2.8 mph", SpeedFormatter.FormatOrPlaceholder(1.25, provider: Invariant));
    }

    [TestMethod]
    public void FormatOrPlaceholder_Zero_IsASpeedNotThePlaceholder()
    {
        Assert.AreEqual("0.0 mph", SpeedFormatter.FormatOrPlaceholder(0, provider: Invariant));
    }

    [TestMethod]
    public void FormatOrPlaceholder_Kilometers_UsesKmPerHour()
    {
        Assert.AreEqual("9.0 km/h", SpeedFormatter.FormatOrPlaceholder(2.5, DistanceUnit.Kilometers, Invariant));
    }

    [TestMethod]
    public void FormatWholeOrEmpty_Null_IsEmpty()
    {
        Assert.AreEqual(string.Empty, SpeedFormatter.FormatWholeOrEmpty(null, provider: Invariant));
        Assert.AreEqual(string.Empty, SpeedFormatter.FormatWholeOrEmpty(null));
    }

    [TestMethod]
    public void FormatWholeOrEmpty_Zero_IsEmpty()
    {
        Assert.AreEqual(string.Empty, SpeedFormatter.FormatWholeOrEmpty(0, provider: Invariant));
    }

    [TestMethod]
    public void FormatWholeOrEmpty_JustUnderHalfAMile_RoundsToZeroSoIsEmpty()
    {
        // 0.22 m/s is 0.49 mph.
        Assert.AreEqual(string.Empty, SpeedFormatter.FormatWholeOrEmpty(0.22, DistanceUnit.Miles, Invariant));
    }

    [TestMethod]
    public void FormatWholeOrEmpty_JustOverHalfAMile_RoundsUpToOne()
    {
        // 0.23 m/s is 0.51 mph.
        Assert.AreEqual("1", SpeedFormatter.FormatWholeOrEmpty(0.23, DistanceUnit.Miles, Invariant));
    }

    [TestMethod]
    public void FormatWholeOrEmpty_RoundsToTheNearestWholeNumber()
    {
        // 1.25 m/s is 2.796 mph; 1.0 m/s is 2.237 mph.
        Assert.AreEqual("3", SpeedFormatter.FormatWholeOrEmpty(1.25, DistanceUnit.Miles, Invariant));
        Assert.AreEqual("2", SpeedFormatter.FormatWholeOrEmpty(1.0, DistanceUnit.Miles, Invariant));
    }

    [TestMethod]
    public void FormatWholeOrEmpty_DefaultsToMiles()
    {
        // One mile in one hour.
        Assert.AreEqual("1", SpeedFormatter.FormatWholeOrEmpty(1609.344 / 3600, provider: Invariant));
    }

    [TestMethod]
    public void FormatWholeOrEmpty_Kilometers_UsesKmPerHour()
    {
        // 2.5 m/s is 9 km/h.
        Assert.AreEqual("9", SpeedFormatter.FormatWholeOrEmpty(2.5, DistanceUnit.Kilometers, Invariant));
    }

    [TestMethod]
    public void FormatWholeOrEmpty_HasNoUnit()
    {
        var text = SpeedFormatter.FormatWholeOrEmpty(5, DistanceUnit.Miles, Invariant);

        Assert.IsTrue(text.All(char.IsDigit), text);
    }
}
