using System.Globalization;
using Traxxer2.Core.Tests.TestData;
using Traxxer2.Core.ViewModels;

namespace Traxxer2.Core.Tests.ViewModels;

[TestClass]
public class WalkDetailSummaryTests
{
    static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    [TestMethod]
    public void From_FormatsTheDateLengthTimeAndAverageSpeed()
    {
        // One mile in 12 minutes 34 seconds is 4.77 mph.
        var walk = WalkBuilder.Create(distanceMeters: 1609.344);

        var summary = WalkDetailSummary.From(walk, Invariant);

        Assert.AreEqual("Wed, Jan 15, 2025 · 08:30", summary.DateText);
        Assert.AreEqual("1.00 mi", summary.LengthText);
        Assert.AreEqual("00:12:34", summary.TimeText);
        Assert.AreEqual("4.8 mph", summary.SpeedText);
    }

    [TestMethod]
    public void From_DescribesLengthTimeAndSpeedForScreenReaders()
    {
        var walk = WalkBuilder.Create(distanceMeters: 1609.344);

        var summary = WalkDetailSummary.From(walk, Invariant);

        Assert.AreEqual("Length 1.00 mi, time 00:12:34, average speed 4.8 mph.", summary.Description);
    }

    [TestMethod]
    public void From_ZeroDuration_ShowsZeroSpeedInsteadOfDividingByZero()
    {
        var walk = WalkBuilder.Create(distanceMeters: 1609.344) with { Duration = TimeSpan.Zero };

        var summary = WalkDetailSummary.From(walk, Invariant);

        Assert.AreEqual("00:00:00", summary.TimeText);
        Assert.AreEqual("0.0 mph", summary.SpeedText);
    }

    [TestMethod]
    public void From_NoDistance_ShowsZeroLengthAndSpeed()
    {
        var walk = WalkBuilder.Create(distanceMeters: 0);

        var summary = WalkDetailSummary.From(walk, Invariant);

        Assert.AreEqual("0.00 mi", summary.LengthText);
        Assert.AreEqual("0.0 mph", summary.SpeedText);
    }

    [TestMethod]
    public void From_NullWalk_Throws() =>
        Assert.Throws<ArgumentNullException>(() => WalkDetailSummary.From(null!));
}
