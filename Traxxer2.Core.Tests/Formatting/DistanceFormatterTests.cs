using System.Globalization;
using Traxxer2.Core.Formatting;

namespace Traxxer2.Core.Tests.Formatting;

[TestClass]
public class DistanceFormatterTests
{
    static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    [TestMethod]
    public void Convert_Miles_DividesByMetersPerMile()
    {
        Assert.AreEqual(1.0, DistanceFormatter.Convert(1609.344, DistanceUnit.Miles), 1e-9);
        Assert.AreEqual(0.5, DistanceFormatter.Convert(804.672, DistanceUnit.Miles), 1e-9);
    }

    [TestMethod]
    public void Convert_Kilometers_DividesByThousand()
    {
        Assert.AreEqual(2.5, DistanceFormatter.Convert(2500, DistanceUnit.Kilometers), 1e-9);
    }

    [TestMethod]
    public void Convert_UnknownUnit_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DistanceFormatter.Convert(1, (DistanceUnit)99));
    }

    [TestMethod]
    public void Format_Zero_MatchesOriginalInitialLabel()
    {
        Assert.AreEqual("0.00 mi", DistanceFormatter.Format(0, provider: Invariant));
    }

    [TestMethod]
    public void Format_DefaultsToMiles()
    {
        Assert.AreEqual("1.00 mi", DistanceFormatter.Format(1609.344, provider: Invariant));
    }

    [TestMethod]
    public void Format_RoundsToTwoDecimals()
    {
        Assert.AreEqual("1.23 mi", DistanceFormatter.Format(1609.344 * 1.234, DistanceUnit.Miles, Invariant));
        Assert.AreEqual("0.01 mi", DistanceFormatter.Format(16.09344 * 0.9, DistanceUnit.Miles, Invariant));
    }

    [TestMethod]
    public void Format_Kilometers_UsesKmSuffix()
    {
        Assert.AreEqual("1.50 km", DistanceFormatter.Format(1500, DistanceUnit.Kilometers, Invariant));
    }

    [TestMethod]
    public void Format_UsesProvidedCulture()
    {
        Assert.AreEqual("1,50 km", DistanceFormatter.Format(1500, DistanceUnit.Kilometers, new CultureInfo("de-DE")));
    }
}
