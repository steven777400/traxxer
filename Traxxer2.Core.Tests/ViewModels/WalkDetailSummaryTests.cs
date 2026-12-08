using System.Globalization;
using Traxxer2.Core.Formatting;
using Traxxer2.Core.Tests.TestData;
using Traxxer2.Core.Tracking;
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
    public void From_WalkWithAltitudes_FormatsTheLowestAndHighestElevationInFeet()
    {
        var origin = LocationBuilder.At(accuracy: 5, altitude: 100);
        var walk = WalkBuilder.Create(points:
        [
            origin,
            origin.MetersNorthOf(10, accuracy: 5, altitude: 100),
            origin.MetersNorthOf(20, accuracy: 5, altitude: 100),
        ]);

        var summary = WalkDetailSummary.From(walk, Invariant);

        // 100 m is 328.084 ft.
        Assert.IsTrue(summary.HasElevation);
        Assert.IsTrue(summary.Elevation.HasData);
        Assert.AreEqual("328 ft", summary.MinElevationText);
        Assert.AreEqual("328 ft", summary.MaxElevationText);
        Assert.AreEqual("↕ 0 ft · ↑ 0 ft · ↓ 0 ft", summary.ElevationSummaryText);
        Assert.AreEqual("Elevation range 0 ft, up 0 ft, down 0 ft.", summary.ElevationSummaryDescription);
    }

    [TestMethod]
    public void From_WalkWithAltitudes_UsesTheSmoothedProfileForTheRange()
    {
        var origin = LocationBuilder.At(accuracy: 5, altitude: 0);
        var walk = WalkBuilder.Create(points:
        [
            origin,
            origin.MetersNorthOf(10, accuracy: 5, altitude: 0),
            origin.MetersNorthOf(20, accuracy: 5, altitude: 30),
            origin.MetersNorthOf(30, accuracy: 5, altitude: 0),
            origin.MetersNorthOf(40, accuracy: 5, altitude: 0),
        ]);

        var summary = WalkDetailSummary.From(walk, Invariant);

        Assert.AreEqual(ElevationFormatter.Format(summary.Elevation.MinMeters, Invariant), summary.MinElevationText);
        Assert.AreEqual(ElevationFormatter.Format(summary.Elevation.MaxMeters, Invariant), summary.MaxElevationText);
        Assert.IsLessThan(30, summary.Elevation.MaxMeters);
    }

    [TestMethod]
    public void From_WalkWithoutAltitudes_HasNoElevation()
    {
        var walk = WalkBuilder.Create();

        var summary = WalkDetailSummary.From(walk, Invariant);

        Assert.IsFalse(summary.HasElevation);
        Assert.AreSame(ElevationProfile.Empty, summary.Elevation);
        Assert.AreEqual(ElevationFormatter.NoElevationText, summary.MinElevationText);
        Assert.AreEqual(ElevationFormatter.NoElevationText, summary.MaxElevationText);
        Assert.AreEqual(string.Empty, summary.ElevationSummaryText);
        Assert.AreEqual(string.Empty, summary.ElevationSummaryDescription);
    }

    [TestMethod]
    public void From_WalkWithASingleAltitude_HasNoElevation()
    {
        var origin = LocationBuilder.At(accuracy: 5, altitude: 100);
        var walk = WalkBuilder.Create(points: [origin, origin.MetersNorthOf(10, accuracy: 5)]);

        var summary = WalkDetailSummary.From(walk, Invariant);

        Assert.IsFalse(summary.HasElevation);
    }

    [TestMethod]
    public void From_ResumedWalk_PlotsTheElevationWithoutTheGapDistance()
    {
        var origin = LocationBuilder.At(accuracy: 5, altitude: 100);
        var resumedAt = origin.MetersNorthOf(5000, accuracy: 5, altitude: 120);
        var walk = WalkBuilder.Create(
            points:
            [
                origin,
                origin.MetersNorthOf(10, accuracy: 5, altitude: 105),
                resumedAt,
                resumedAt.MetersNorthOf(10, accuracy: 5, altitude: 125),
            ],
            resumeIndexes: [2]);

        var summary = WalkDetailSummary.From(walk, Invariant);

        Assert.IsTrue(summary.HasElevation);
        Assert.HasCount(4, summary.Elevation.Samples);
        Assert.AreEqual(20, summary.Elevation.TotalDistanceMeters, 0.5);
        Assert.AreEqual(
            ElevationFormatter.FormatSummary(
                summary.Elevation.RangeMeters,
                summary.Elevation.GainMeters,
                summary.Elevation.LossMeters,
                Invariant),
            summary.ElevationSummaryText);
    }

    [TestMethod]
    public void From_WalkWithClimbAndDescent_FormatsElevationSummary()
    {
        var origin = LocationBuilder.At(accuracy: 5, altitude: 100);
        double[] altitudes = [100, 105, 110, 115, 120, 125, 130, 125, 120, 115, 110, 105, 100, 95, 90, 85];
        var walk = WalkBuilder.Create(points:
        [
            .. altitudes.Select((altitude, i) => origin.MetersNorthOf(i * 10, accuracy: 5, altitude: altitude)),
        ]);

        var summary = WalkDetailSummary.From(walk, Invariant);

        Assert.AreEqual(
            ElevationFormatter.FormatSummary(
                summary.Elevation.RangeMeters,
                summary.Elevation.GainMeters,
                summary.Elevation.LossMeters,
                Invariant),
            summary.ElevationSummaryText);
        Assert.AreEqual(
            ElevationFormatter.DescribeSummary(
                summary.Elevation.RangeMeters,
                summary.Elevation.GainMeters,
                summary.Elevation.LossMeters,
                Invariant),
            summary.ElevationSummaryDescription);
    }

    [TestMethod]
    public void From_OutAndBackWalk_ShowsNonZeroVerticalDifferenceInSummary()
    {
        var origin = LocationBuilder.At(accuracy: 5, altitude: 100);
        double[] altitudes = [100, 110, 120, 130, 140, 130, 120, 110, 100];
        var walk = WalkBuilder.Create(points:
        [
            .. altitudes.Select((altitude, i) => origin.MetersNorthOf(i * 10, accuracy: 5, altitude: altitude)),
        ]);

        var summary = WalkDetailSummary.From(walk, Invariant);

        Assert.IsGreaterThan(0, summary.Elevation.RangeMeters);
        Assert.StartsWith(
            $"↕ {ElevationFormatter.Format(summary.Elevation.RangeMeters, Invariant)} · ",
            summary.ElevationSummaryText);
    }

    [TestMethod]
    public void From_NullWalk_Throws() =>
        Assert.Throws<ArgumentNullException>(() => WalkDetailSummary.From(null!));
}
