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
        Assert.AreEqual(0, ElevationProfile.Empty.RangeMeters);
        Assert.AreEqual(0, ElevationProfile.Empty.GainMeters);
        Assert.AreEqual(0, ElevationProfile.Empty.LossMeters);
        Assert.AreEqual(0, ElevationProfile.Empty.NetChangeMeters);
        Assert.AreEqual(ElevationTrend.None, ElevationProfile.Empty.RecentTrend);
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

    // ---------------------------------------------------------------- Gain, loss and net change

    [TestMethod]
    public void From_FlatWalk_HasZeroGainLossAndNetChange()
    {
        var profile = ElevationProfile.From(Walk(100, 100, 100, 100));

        Assert.AreEqual(0, profile.RangeMeters, 1e-9);
        Assert.AreEqual(0, profile.GainMeters, 1e-9);
        Assert.AreEqual(0, profile.LossMeters, 1e-9);
        Assert.AreEqual(0, profile.NetChangeMeters, 1e-9);
    }

    [TestMethod]
    public void From_OutAndBackWalk_HasPositiveRangeEvenWhenNetChangeIsZero()
    {
        var profile = ElevationProfile.From(Walk(100, 105, 110, 115, 120, 125, 130, 125, 120, 115, 110, 105, 100));

        // 5-point smoothing gives min 105 m at the endpoints and max 124 m at the peak (range 19 m).
        Assert.AreEqual(profile.MaxMeters - profile.MinMeters, profile.RangeMeters, 1e-9);
        Assert.AreEqual(19, profile.RangeMeters, 1e-9);
        Assert.AreEqual(0, profile.NetChangeMeters, 0.5);
    }

    [TestMethod]
    public void From_SteadyClimb_CountsAllChangeAsGain()
    {
        // Linear climb from 100 m to 138 m (38 m total); local linear smoothing preserves the full climb without endpoint flattening.
        var profile = ElevationProfile.From(Walk(Altitudes(20, i => 100 + 2 * i)));

        Assert.AreEqual(38, profile.GainMeters, 1e-6);
        Assert.AreEqual(0, profile.LossMeters, 1e-9);
        Assert.AreEqual(38, profile.NetChangeMeters, 1e-6);
    }

    [TestMethod]
    public void From_SteadyDescent_CountsAllChangeAsLoss()
    {
        var profile = ElevationProfile.From(Walk(Altitudes(20, i => 200 - 2 * i)));

        Assert.AreEqual(0, profile.GainMeters, 1e-9);
        Assert.AreEqual(38, profile.LossMeters, 1e-6);
        Assert.AreEqual(-38, profile.NetChangeMeters, 1e-6);
    }

    [TestMethod]
    public void From_ClimbAndDescent_TracksGainAndLossSeparatelyWithMatchingNetChange()
    {
        // Up 30 m to a ridge at 130 m, then down 45 m to 85 m (net -15 m).
        var altitudes = Walk(100, 105, 110, 115, 120, 125, 130, 125, 120, 115, 110, 105, 100, 95, 90, 85);

        var profile = ElevationProfile.From(altitudes);

        Assert.IsGreaterThan(18, profile.GainMeters);
        Assert.IsLessThanOrEqualTo(30, profile.GainMeters);
        Assert.IsGreaterThan(33, profile.LossMeters);
        Assert.IsLessThanOrEqualTo(45, profile.LossMeters);
        Assert.AreEqual(-15, profile.NetChangeMeters, 0.5);
        Assert.AreEqual(profile.GainMeters - profile.LossMeters, profile.NetChangeMeters, 1e-9);
    }

    [TestMethod]
    public void From_SmallRipplesBelowDeadband_ProduceZeroGainAndLoss()
    {
        // Gentle ±2.5 m oscillation stays well below GainLossThresholdMeters.
        var altitudes = Altitudes(60, i => 100 + 2.5 * Math.Sin(i * 0.4));

        var profile = ElevationProfile.From(Walk(altitudes));

        Assert.AreEqual(0, profile.GainMeters, 1e-9);
        Assert.AreEqual(0, profile.LossMeters, 1e-9);
    }

    [TestMethod]
    public void From_FlatWalkWithGpsAltitudeJitter_EliminatesInflation()
    {
        // 4 km flat walk at 4 m spacing (1000 fixes) with realistic quantized ±2 m high-frequency GPS jitter.
        // Raw point-to-point differences would accumulate hundreds of meters of fake climb.
        var origin = LocationBuilder.At(accuracy: 5);
        var rng = new Random(12345);
        var points = new List<Location>(1000);
        var drift = 0.0;

        for (var i = 0; i < 1000; i++)
        {
            drift = 0.75 * drift + (rng.NextDouble() * 2 - 1) * 1.8;
            points.Add(origin.MetersNorthOf(i * 4.0, accuracy: 5, secondsLater: i * 2, altitude: 100 + Math.Round(drift)));
        }

        var profile = ElevationProfile.From(points);

        Assert.IsLessThan(10, profile.GainMeters);
        Assert.IsLessThan(10, profile.LossMeters);
    }

    [TestMethod]
    public void From_SmoothOutAndBackRailTrailWithGpsJitter_PreservesTrueClimbWithoutMultiplyingIt()
    {
        // 14 km steady climb of 250 m (~1.8% rail-trail grade) followed by 14 km descent back to start,
        // sampled every 4 m with correlated quantized GPS noise.
        var origin = LocationBuilder.At(accuracy: 5);
        var rng = new Random(42);
        const int halfCount = 3500;
        const int totalCount = halfCount * 2;
        var points = new List<Location>(totalCount);
        var drift = 0.0;

        for (var i = 0; i < totalCount; i++)
        {
            var trueElevation = i <= halfCount
                ? 400.0 + 250.0 * i / halfCount
                : 650.0 - 250.0 * (i - halfCount) / halfCount;

            drift = 0.8 * drift + (rng.NextDouble() * 2 - 1) * 1.5;
            points.Add(origin.MetersNorthOf(i * 4.0, accuracy: 5, secondsLater: i * 2, altitude: trueElevation + Math.Round(drift)));
        }

        var profile = ElevationProfile.From(points);

        Assert.IsGreaterThan(235, profile.GainMeters);
        Assert.IsLessThan(285, profile.GainMeters);
        Assert.IsGreaterThan(235, profile.LossMeters);
        Assert.IsLessThan(285, profile.LossMeters);
    }

    [TestMethod]
    public void From_RollingHills_PreservesEachTrueClimbAndDescent()
    {
        // Three 16 m hills (200 m wavelength each) -> true 48 m gain and 48 m loss.
        var origin = LocationBuilder.At(accuracy: 5);
        var points = new List<Location>(200);

        for (var i = 0; i < 200; i++)
        {
            var d = i * 4.0;
            var elevation = d <= 600
                ? 100.0 + 8.0 * (1 - Math.Cos(2 * Math.PI * d / 200.0))
                : 100.0;
            points.Add(origin.MetersNorthOf(d, accuracy: 5, secondsLater: i * 2, altitude: elevation));
        }

        var profile = ElevationProfile.From(points);

        Assert.IsGreaterThan(36, profile.GainMeters);
        Assert.IsLessThanOrEqualTo(48.5, profile.GainMeters);
        Assert.IsGreaterThan(36, profile.LossMeters);
        Assert.IsLessThanOrEqualTo(48.5, profile.LossMeters);
    }

    [TestMethod]
    public void From_OutlierSpikesOnFlatWalk_AreDiscardedFromGainAndLoss()
    {
        var origin = LocationBuilder.At(accuracy: 5);
        var points = new List<Location>(60);

        for (var i = 0; i < 60; i++)
        {
            // One isolated +60 m spike and one 2-point -50 m drop.
            var altitude = i switch
            {
                20 => 160.0,
                40 or 41 => 50.0,
                _ => 100.0,
            };
            points.Add(origin.MetersNorthOf(i * 4.0, accuracy: 5, secondsLater: i * 2, altitude: altitude));
        }

        var profile = ElevationProfile.From(points);

        Assert.AreEqual(0, profile.GainMeters, 1e-9);
        Assert.AreEqual(0, profile.LossMeters, 1e-9);
    }

    [TestMethod]
    public void From_PoorVerticalAccuracyReadings_AreExcludedFromGainAndLoss()
    {
        var origin = LocationBuilder.At(accuracy: 5);
        var points = new List<Location>(20);

        for (var i = 0; i < 20; i++)
        {
            var isBadFix = i is >= 8 and <= 11;
            var location = origin.MetersNorthOf(i * 10.0, accuracy: 5, secondsLater: i * 5, altitude: isBadFix ? 180.0 : 100.0);
            location.VerticalAccuracy = isBadFix ? ElevationProfile.MaxVerticalAccuracyMeters + 30 : 8;
            points.Add(location);
        }

        var profile = ElevationProfile.From(points);

        Assert.AreEqual(0, profile.GainMeters, 1e-9);
        Assert.AreEqual(0, profile.LossMeters, 1e-9);
    }

    [TestMethod]
    public void From_SameClimbAtDifferentSamplingDensities_ProducesConsistentGain()
    {
        var origin = LocationBuilder.At(accuracy: 5);

        List<Location> SampledEvery(double stepMeters)
        {
            var count = (int)(1000 / stepMeters) + 1;
            return
            [
                .. Enumerable.Range(0, count).Select(i =>
                {
                    var d = i * stepMeters;
                    var elevation = 100.0 + 40.0 * Math.Sin(Math.PI * d / 1000.0);
                    return origin.MetersNorthOf(d, accuracy: 5, secondsLater: i * 2, altitude: elevation);
                }),
            ];
        }

        var dense = ElevationProfile.From(SampledEvery(4));
        var sparse = ElevationProfile.From(SampledEvery(20));

        Assert.AreEqual(dense.GainMeters, sparse.GainMeters, 2.0);
        Assert.AreEqual(dense.LossMeters, sparse.LossMeters, 2.0);
        Assert.IsGreaterThan(36, dense.GainMeters);
        Assert.IsGreaterThan(36, dense.LossMeters);
    }

    [TestMethod]
    public void From_StationaryPauseWithAltitudeDrift_DoesNotAccumulateGainOrLoss()
    {
        var origin = LocationBuilder.At(accuracy: 5);
        var points = new List<Location>();
        var seconds = 0.0;

        // Walk 120 m flat, stand still for 60 fixes while GPS altitude drifts ±12 m and position jitters ±1 m, then walk 120 m flat.
        for (var i = 0; i < 30; i++)
        {
            points.Add(origin.MetersNorthOf(i * 4.0, accuracy: 5, secondsLater: seconds, altitude: 100));
            seconds += 2;
        }

        const double pauseSpotMeters = 116.0;
        for (var i = 0; i < 60; i++)
        {
            var jitterMeters = (i % 2 == 0 ? 0.8 : -0.8);
            var driftingAltitude = 100.0 + 12.0 * Math.Sin(i * 0.35);
            points.Add(origin.MetersNorthOf(pauseSpotMeters + jitterMeters, accuracy: 5, secondsLater: seconds, altitude: driftingAltitude));
            seconds += 2;
        }

        for (var i = 1; i <= 30; i++)
        {
            points.Add(origin.MetersNorthOf(pauseSpotMeters + i * 4.0, accuracy: 5, secondsLater: seconds, altitude: 100));
            seconds += 2;
        }

        var profile = ElevationProfile.From(points);

        Assert.AreEqual(0, profile.GainMeters, 1e-9);
        Assert.AreEqual(0, profile.LossMeters, 1e-9);
    }

    [TestMethod]
    public void From_PrunedInWalkPauseWithTransientAltitudeDip_DoesNotCreateFakeGainOrLoss()
    {
        // Mirrors a StopDetector-pruned 5-minute pause: a single 300 s / 20 m step where GPS altitude drops 22 m
        // upon resuming and settles back to trail elevation over the next ~30 m.
        var origin = LocationBuilder.At(accuracy: 5);
        var points = new List<Location>();
        var distance = 0.0;
        var seconds = 0.0;

        for (var i = 0; i < 25; i++)
        {
            points.Add(origin.MetersNorthOf(distance, accuracy: 5, secondsLater: seconds, altitude: 550));
            distance += 4;
            seconds += 2;
        }

        // Pause gap followed by transient dip settling back to 550 m.
        distance += 20;
        seconds += 300;
        double[] transientRecovery = [528, 528, 530, 534, 538, 544, 548, 550];
        foreach (var altitude in transientRecovery)
        {
            points.Add(origin.MetersNorthOf(distance, accuracy: 5, secondsLater: seconds, altitude: altitude));
            distance += 4;
            seconds += 3;
        }

        for (var i = 0; i < 25; i++)
        {
            points.Add(origin.MetersNorthOf(distance, accuracy: 5, secondsLater: seconds, altitude: 550));
            distance += 4;
            seconds += 2;
        }

        var profile = ElevationProfile.From(points);

        Assert.AreEqual(0, profile.GainMeters, 1e-9);
        Assert.AreEqual(0, profile.LossMeters, 1e-9);
    }

    [TestMethod]
    public void From_InWalkPauseBeforeRealClimb_PreservesTheClimb()
    {
        // Pause for 5 minutes at the base of a true climb that keeps ascending (does not settle back).
        var origin = LocationBuilder.At(accuracy: 5);
        var points = new List<Location>();
        var distance = 0.0;
        var seconds = 0.0;

        for (var i = 0; i < 20; i++)
        {
            points.Add(origin.MetersNorthOf(distance, accuracy: 5, secondsLater: seconds, altitude: 100));
            distance += 4;
            seconds += 2;
        }

        // 5-minute pause, then a real 50 m climb.
        distance += 10;
        seconds += 300;
        for (var i = 1; i <= 25; i++)
        {
            points.Add(origin.MetersNorthOf(distance, accuracy: 5, secondsLater: seconds, altitude: 100 + 2 * i));
            distance += 4;
            seconds += 3;
        }

        var profile = ElevationProfile.From(points);

        Assert.AreEqual(50, profile.GainMeters, 1.0);
        Assert.AreEqual(0, profile.LossMeters, 1e-9);
    }

    [TestMethod]
    public void From_ResumedWalk_DoesNotCountTheElevationJumpAcrossTheGap()
    {
        var (points, resumeIndexes) = Resumed([0, 0, 0, 0], [100, 100, 100, 100]);

        var profile = ElevationProfile.From(points, resumeIndexes);

        Assert.AreEqual(0, profile.GainMeters, 1e-9);
        Assert.AreEqual(0, profile.LossMeters, 1e-9);
        Assert.AreEqual(0, profile.NetChangeMeters, 1e-9);
    }

    [TestMethod]
    public void From_ResumedWalk_SumsGainAndLossFromEachWalkedStretch()
    {
        var stretch1 = Altitudes(10, i => 100 + 2 * i);
        var stretch2 = Altitudes(10, i => 500 - 3 * i);
        var (points, resumeIndexes) = Resumed(stretch1, stretch2);

        var first = ElevationProfile.From(Walk(stretch1));
        var second = ElevationProfile.From(Walk(stretch2));
        var combined = ElevationProfile.From(points, resumeIndexes);

        Assert.AreEqual(first.GainMeters + second.GainMeters, combined.GainMeters, 1e-9);
        Assert.AreEqual(first.LossMeters + second.LossMeters, combined.LossMeters, 1e-9);
        Assert.AreEqual(combined.GainMeters - combined.LossMeters, combined.NetChangeMeters, 1e-9);
    }

    // ---------------------------------------------------------------- Recent trend

    [TestMethod]
    public void From_FlatWalk_HasSteadyRecentTrend()
    {
        var profile = ElevationProfile.From(Walk(100, 100, 100, 100, 100, 100, 100));

        Assert.AreEqual(ElevationTrend.Steady, profile.RecentTrend);
    }

    [TestMethod]
    public void From_ChangeSmallerThanThresholdOverRecentWindow_HasSteadyRecentTrend()
    {
        // 0.25 m per 10 m step = 1.25 m over the 50 m window, well below the 2 m threshold.
        var profile = ElevationProfile.From(Walk(Altitudes(10, i => 100 + 0.25 * i)));

        Assert.AreEqual(ElevationTrend.Steady, profile.RecentTrend);
    }

    [TestMethod]
    public void From_RecentClimbAboveThreshold_HasUpRecentTrend()
    {
        var profile = ElevationProfile.From(Walk(Altitudes(8, i => 100 + i)));

        Assert.AreEqual(ElevationTrend.Up, profile.RecentTrend);
    }

    [TestMethod]
    public void From_RecentDescentAboveThreshold_HasDownRecentTrend()
    {
        var profile = ElevationProfile.From(Walk(Altitudes(8, i => 100 - i)));

        Assert.AreEqual(ElevationTrend.Down, profile.RecentTrend);
    }

    [TestMethod]
    public void From_ClimbFollowedByFlatLast50Meters_HasSteadyRecentTrend()
    {
        // Climbs 30 m in the first 60 m, then walks flat for 80 m so the recent 50 m window is level.
        var profile = ElevationProfile.From(Walk(100, 105, 110, 115, 120, 125, 130, 130, 130, 130, 130, 130, 130, 130, 130));

        Assert.AreEqual(ElevationTrend.Steady, profile.RecentTrend);
    }

    [TestMethod]
    public void From_ClimbFollowedByRecentDescent_HasDownRecentTrend()
    {
        // Net elevation change is still strongly positive, but the last 50 m are descending.
        var profile = ElevationProfile.From(Walk(100, 110, 120, 130, 140, 150, 148, 146, 144, 142, 140, 138));

        Assert.IsGreaterThan(0, profile.NetChangeMeters);
        Assert.AreEqual(ElevationTrend.Down, profile.RecentTrend);
    }

    [TestMethod]
    public void From_ShortWalkUnderWindow_ComparesAgainstStartOfWalk()
    {
        var profile = ElevationProfile.From(Walk(100, 102, 104, 106));

        Assert.AreEqual(ElevationTrend.Up, profile.RecentTrend);
    }

    [TestMethod]
    public void From_SparsePoints_InterpolatesReferenceElevationAtWindowDistance()
    {
        var origin = LocationBuilder.At(accuracy: 5);
        double[] raw = [100, 100, 100, 100, 109, 113];
        var points = raw.Select((alt, i) => origin.MetersNorthOf(i * 40, accuracy: 5, altitude: alt)).ToArray();

        // Smoothed tail: 120 m -> 104.4, 160 m -> 105.5, 200 m -> 107.333.
        // Snapping forward to 160 m gives +1.833 m (Steady), while interpolating at 150 m gives 105.225 -> +2.108 m (Up).
        var profile = ElevationProfile.From(points);

        Assert.AreEqual(ElevationTrend.Up, profile.RecentTrend);
    }

    [TestMethod]
    public void From_VeryLongThinnedWalk_ComputesRecentTrendFromUnthinnedTail()
    {
        const int count = 1000;
        var altitudes = Altitudes(count, i => i < count - 6 ? 100.0 : 100.0 + (i - (count - 6)));

        var profile = ElevationProfile.From(Walk(altitudes));

        Assert.AreEqual(ElevationProfile.MaxSamples, profile.Samples.Count);
        Assert.AreEqual(ElevationTrend.Up, profile.RecentTrend);
    }

    [TestMethod]
    public void From_ResumedWalk_DoesNotTreatElevationJumpAcrossGapAsTrend()
    {
        var (points, resumeIndexes) = Resumed([0, 0, 0, 0], [100, 100, 100, 100]);

        var profile = ElevationProfile.From(points, resumeIndexes);

        Assert.AreEqual(ElevationTrend.Steady, profile.RecentTrend);
    }

    [TestMethod]
    public void From_ResumedWalkWithSinglePointInNewStretch_IsSteady()
    {
        var (points, resumeIndexes) = Resumed([0, 5, 10, 15, 20, 25], [100]);

        var profile = ElevationProfile.From(points, resumeIndexes);

        Assert.AreEqual(ElevationTrend.Steady, profile.RecentTrend);
    }
}
