using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Tests.TestData;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Tests.Tracking;

[TestClass]
public class ElevationProfileTests
{
    const double StepMeters = 10;

    /// <summary>A track heading north, one point every <see cref="StepMeters"/>, with the given altitudes (null for none).</summary>
    static List<Location> Walk(params double?[] altitudes)
    {
        var origin = LocationBuilder.At(accuracy: 5);

        return [.. altitudes.Select((altitude, i) => origin.MetersNorthOf(i * StepMeters, accuracy: 5, altitude: altitude))];
    }

    static double?[] Altitudes(int count, Func<int, double> altitude) =>
        [.. Enumerable.Range(0, count).Select(i => (double?)altitude(i))];

    [TestMethod]
    public void Empty_HasNoData()
    {
        Assert.IsFalse(ElevationProfile.Empty.HasData);
        Assert.AreEqual(0, ElevationProfile.Empty.Samples.Count);
    }

    [TestMethod]
    public void From_NullPoints_Throws() =>
        Assert.Throws<ArgumentNullException>(() => ElevationProfile.From(null!));

    [TestMethod]
    public void From_NoPoints_IsEmpty()
    {
        var profile = ElevationProfile.From([]);

        Assert.IsFalse(profile.HasData);
        Assert.AreSame(ElevationProfile.Empty, profile);
    }

    [TestMethod]
    public void From_PointsWithoutAltitude_IsEmpty()
    {
        var profile = ElevationProfile.From(Walk(null, null, null));

        Assert.IsFalse(profile.HasData);
    }

    [TestMethod]
    public void From_OnlyOneAltitude_IsEmpty()
    {
        var profile = ElevationProfile.From(Walk(100, null, null));

        Assert.IsFalse(profile.HasData);
    }

    [TestMethod]
    public void From_TwoAltitudes_HasData()
    {
        var profile = ElevationProfile.From(Walk(100, 110));

        Assert.IsTrue(profile.HasData);
        Assert.AreEqual(2, profile.Samples.Count);
    }

    [TestMethod]
    public void From_DistanceAxisStartsAtZeroAndGrowsWithTheDistanceWalked()
    {
        var profile = ElevationProfile.From(Walk(100, 101, 102, 103, 104));

        Assert.AreEqual(5, profile.Samples.Count);
        Assert.AreEqual(0, profile.Samples[0].DistanceMeters, 1e-9);

        for (var i = 1; i < profile.Samples.Count; i++)
            Assert.AreEqual(i * StepMeters, profile.Samples[i].DistanceMeters, 0.5);

        Assert.AreEqual(4 * StepMeters, profile.TotalDistanceMeters, 0.5);
        Assert.AreEqual(profile.Samples[^1].DistanceMeters, profile.TotalDistanceMeters);
    }

    [TestMethod]
    public void From_PointsWithoutAltitudeAreSkippedButTheirDistanceStillCounts()
    {
        var profile = ElevationProfile.From(Walk(100, null, 110));

        Assert.AreEqual(2, profile.Samples.Count);
        Assert.AreEqual(0, profile.Samples[0].DistanceMeters, 1e-9);
        Assert.AreEqual(2 * StepMeters, profile.Samples[1].DistanceMeters, 0.5);
    }

    [TestMethod]
    public void From_FirstPointsWithoutAltitude_StartTheAxisAtTheFirstSample()
    {
        var profile = ElevationProfile.From(Walk(null, 100, 110));

        Assert.AreEqual(2, profile.Samples.Count);
        Assert.AreEqual(0, profile.Samples[0].DistanceMeters, 1e-9);
        Assert.AreEqual(StepMeters, profile.Samples[1].DistanceMeters, 0.5);
        Assert.AreEqual(StepMeters, profile.TotalDistanceMeters, 0.5);
    }

    [TestMethod]
    public void From_NotFiniteAltitudes_AreSkipped()
    {
        var profile = ElevationProfile.From(Walk(100, double.NaN, double.PositiveInfinity, 110));

        Assert.AreEqual(2, profile.Samples.Count);
        Assert.AreEqual(3 * StepMeters, profile.TotalDistanceMeters, 0.5);
    }

    [TestMethod]
    public void From_PointsAtTheSameSpot_SpreadSamplesEvenlyInsteadOfDividingByZero()
    {
        var spot = LocationBuilder.At(accuracy: 5, altitude: 100);
        var profile = ElevationProfile.From([spot, spot, spot]);

        Assert.IsTrue(profile.HasData);
        Assert.AreEqual(0, profile.TotalDistanceMeters);
    }

    [TestMethod]
    public void From_FlatWalk_HasEqualMinAndMax()
    {
        var profile = ElevationProfile.From(Walk(100, 100, 100, 100));

        Assert.AreEqual(100, profile.MinMeters, 1e-9);
        Assert.AreEqual(100, profile.MaxMeters, 1e-9);
    }

    [TestMethod]
    public void From_SmoothsASpikeInTheAltitude()
    {
        // A single 10 m blip among zeros; a 5-point average spreads it out and flattens it.
        var profile = ElevationProfile.From(Walk(0, 0, 10, 0, 0));

        Assert.IsLessThan(10, profile.MaxMeters);
        Assert.AreEqual(10.0 / 3, profile.MaxMeters, 1e-9);
        Assert.AreEqual(2.0, profile.MinMeters, 1e-9);
    }

    [TestMethod]
    public void From_MinAndMaxAreTakenFromTheSmoothedSamples()
    {
        var profile = ElevationProfile.From(Walk(0, 0, 10, 0, 0));

        Assert.AreEqual(profile.Samples.Min(s => s.ElevationMeters), profile.MinMeters);
        Assert.AreEqual(profile.Samples.Max(s => s.ElevationMeters), profile.MaxMeters);
    }

    [TestMethod]
    public void From_SteadyClimb_StaysAscendingFromFirstToLastSample()
    {
        var profile = ElevationProfile.From(Walk(Altitudes(20, i => 100 + 2 * i)));

        for (var i = 1; i < profile.Samples.Count; i++)
            Assert.IsGreaterThan(profile.Samples[i - 1].ElevationMeters, profile.Samples[i].ElevationMeters);

        Assert.AreEqual(profile.Samples[0].ElevationMeters, profile.MinMeters);
        Assert.AreEqual(profile.Samples[^1].ElevationMeters, profile.MaxMeters);
    }

    [TestMethod]
    public void From_ExactlyTheMaximumNumberOfPoints_KeepsAllSamples()
    {
        var profile = ElevationProfile.From(Walk(Altitudes(ElevationProfile.MaxSamples, i => i)));

        Assert.AreEqual(ElevationProfile.MaxSamples, profile.Samples.Count);
    }

    [TestMethod]
    public void From_VeryLongWalk_IsThinnedToTheMaximumNumberOfSamples()
    {
        const int count = 1000;

        var profile = ElevationProfile.From(Walk(Altitudes(count, i => i)));

        Assert.AreEqual(ElevationProfile.MaxSamples, profile.Samples.Count);
    }

    [TestMethod]
    public void From_VeryLongWalk_KeepsTheFirstAndLastSamples()
    {
        const int count = 1000;

        var profile = ElevationProfile.From(Walk(Altitudes(count, i => i)));

        Assert.AreEqual(0, profile.Samples[0].DistanceMeters, 1e-9);
        Assert.AreEqual((count - 1) * StepMeters, profile.Samples[^1].DistanceMeters, 5);
        Assert.AreEqual(profile.Samples[^1].DistanceMeters, profile.TotalDistanceMeters);

        for (var i = 1; i < profile.Samples.Count; i++)
            Assert.IsGreaterThan(profile.Samples[i - 1].DistanceMeters, profile.Samples[i].DistanceMeters);
    }

    // ---------------------------------------------------------------- Resumed walks

    const double GapMeters = 5000;

    /// <summary>
    /// A track walked in stretches, each heading north in <see cref="StepMeters"/> steps with the given altitudes, where
    /// every stretch after the first starts <see cref="GapMeters"/> beyond the end of the one before. The second value
    /// is the index of the first point of each later stretch.
    /// </summary>
    static (List<Location> Points, int[] ResumeIndexes) Resumed(params double?[][] stretches)
    {
        var points = Walk(stretches[0]);
        var resumeIndexes = new List<int>();

        foreach (var altitudes in stretches.Skip(1))
        {
            var origin = points[^1].MetersNorthOf(GapMeters, accuracy: 5);
            resumeIndexes.Add(points.Count);
            points.AddRange(altitudes.Select((altitude, i) => origin.MetersNorthOf(i * StepMeters, accuracy: 5, altitude: altitude)));
        }

        return (points, [.. resumeIndexes]);
    }

    [TestMethod]
    public void From_ResumedWalk_DoesNotCountTheGapInTheDistance()
    {
        var (points, resumeIndexes) = Resumed([100, 101, 102], [103, 104, 105]);

        var profile = ElevationProfile.From(points, resumeIndexes);

        Assert.AreEqual(6, profile.Samples.Count);
        CollectionAssert.AreEqual(
            new[] { 0.0, 10, 20, 20, 30, 40 },
            profile.Samples.Select(sample => Math.Round(sample.DistanceMeters / 10) * 10).ToArray());
        Assert.AreEqual(4 * StepMeters, profile.TotalDistanceMeters, 0.5);
        Assert.AreEqual(profile.Samples[^1].DistanceMeters, profile.TotalDistanceMeters);
    }

    [TestMethod]
    public void From_ResumedWalk_WithoutItsResumeIndexes_CountsTheWholeWayAcrossTheGap()
    {
        var (points, _) = Resumed([100, 101, 102], [103, 104, 105]);

        var profile = ElevationProfile.From(points);

        Assert.IsGreaterThan(GapMeters, profile.TotalDistanceMeters);
    }

    [TestMethod]
    public void From_WalkResumedSeveralTimes_DoesNotCountAnyOfTheGaps()
    {
        var (points, resumeIndexes) = Resumed([100, 101, 102], [103, 104], [105, 106, 107]);

        var profile = ElevationProfile.From(points, resumeIndexes);

        Assert.AreEqual(8, profile.Samples.Count);
        Assert.AreEqual((2 + 1 + 2) * StepMeters, profile.TotalDistanceMeters, 0.5);
    }

    [TestMethod]
    public void From_ResumedWalk_StepsTheElevationAtTheGapInsteadOfBlendingBothSidesTogether()
    {
        var (points, resumeIndexes) = Resumed([0, 0, 0, 0], [100, 100, 100, 100]);

        var profile = ElevationProfile.From(points, resumeIndexes);

        CollectionAssert.AreEqual(
            new[] { 0.0, 0, 0, 0, 100, 100, 100, 100 },
            profile.Samples.Select(sample => sample.ElevationMeters).ToArray());
        Assert.AreEqual(0, profile.MinMeters);
        Assert.AreEqual(100, profile.MaxMeters);
        Assert.AreEqual(profile.Samples[3].DistanceMeters, profile.Samples[4].DistanceMeters);
    }

    [TestMethod]
    public void From_ResumedWalk_WithoutAnAltitudeWhereItWasResumed_StillDoesNotCountTheGap()
    {
        var (points, resumeIndexes) = Resumed([100, 110], [null, 120]);

        var profile = ElevationProfile.From(points, resumeIndexes);

        Assert.AreEqual(3, profile.Samples.Count);
        Assert.AreEqual(2 * StepMeters, profile.TotalDistanceMeters, 0.5);
    }

    [TestMethod]
    public void From_ResumedWalkWithOneAltitudeOnEachSideOfTheGap_StillHasAProfile()
    {
        var (points, resumeIndexes) = Resumed([100, null], [110, null]);

        var profile = ElevationProfile.From(points, resumeIndexes);

        Assert.IsTrue(profile.HasData);
        Assert.AreEqual(2, profile.Samples.Count);
        Assert.AreEqual(StepMeters, profile.TotalDistanceMeters, 0.5);
    }

    [TestMethod]
    public void From_ResumeIndexesOutsideTheTrack_AreIgnored()
    {
        var points = Walk(100, 110, 120);

        var profile = ElevationProfile.From(points, [-1, 0, 3, 9]);

        Assert.AreEqual(3, profile.Samples.Count);
        Assert.AreEqual(2 * StepMeters, profile.TotalDistanceMeters, 0.5);
    }
}
