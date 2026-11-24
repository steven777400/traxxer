using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Persistence;
using Traxxer2.Core.Tests.TestData;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Tests.Persistence;

[TestClass]
public class WalkRecordTests
{
    [TestMethod]
    public void From_CopiesTheWalkDetails()
    {
        var walk = WalkBuilder.Create(distanceMeters: 321.5);

        var record = WalkRecord.From(walk);

        Assert.AreEqual(WalkRecord.CurrentVersion, record.Version);
        Assert.AreEqual(walk.Id, record.Id);
        Assert.AreEqual(walk.StartedAt, record.StartedAt);
        Assert.AreEqual(walk.Duration, record.Duration);
        Assert.AreEqual(321.5, record.DistanceMeters);
    }

    [TestMethod]
    public void From_CopiesEveryPointInOrderWithItsSensorValues()
    {
        var timestamp = new DateTimeOffset(2025, 1, 15, 8, 31, 0, TimeSpan.Zero);
        var full = new Location(40.5, -75.25)
        {
            Altitude = 120.5,
            Accuracy = 4.5,
            VerticalAccuracy = 8,
            Speed = 1.4,
            Course = 90,
            Timestamp = timestamp,
        };
        var bare = LocationBuilder.At(41.0, -76.0);
        var walk = WalkBuilder.Create(points: [full, bare]);

        var record = WalkRecord.From(walk);

        Assert.HasCount(2, record.Points);
        Assert.AreEqual(new TrackPointRecord(40.5, -75.25, 120.5, 4.5, 8, 1.4, 90, timestamp), record.Points[0]);
        Assert.AreEqual(41.0, record.Points[1].Latitude);
        Assert.AreEqual(-76.0, record.Points[1].Longitude);
        Assert.IsNull(record.Points[1].Altitude);
        Assert.IsNull(record.Points[1].Speed);
        Assert.IsNull(record.Points[1].Course);
    }

    [TestMethod]
    public void From_WalkWithoutPoints_HasNoPoints()
    {
        var record = WalkRecord.From(WalkBuilder.Create(points: []));

        Assert.IsEmpty(record.Points);
    }

    [TestMethod]
    public void From_NullWalk_Throws() =>
        Assert.Throws<ArgumentNullException>(() => WalkRecord.From(null!));

    [TestMethod]
    public void ToSummary_RebuildsTheWalkItWasMadeFrom()
    {
        var timestamp = new DateTimeOffset(2025, 1, 15, 8, 31, 0, TimeSpan.Zero);
        var full = new Location(40.5, -75.25)
        {
            Altitude = 120.5,
            Accuracy = 4.5,
            VerticalAccuracy = 8,
            Speed = 1.4,
            Course = 90,
            Timestamp = timestamp,
        };
        var bare = LocationBuilder.At(41.0, -76.0);
        var walk = WalkBuilder.Create(distanceMeters: 321.5, points: [full, bare]);

        var summary = WalkRecord.From(walk).ToSummary();

        Assert.AreEqual(walk.Id, summary.Id);
        Assert.AreEqual(walk.StartedAt, summary.StartedAt);
        Assert.AreEqual(walk.Duration, summary.Duration);
        Assert.AreEqual(321.5, summary.DistanceMeters);
        Assert.HasCount(2, summary.Points);

        var rebuilt = summary.Points[0];
        Assert.AreEqual(40.5, rebuilt.Latitude);
        Assert.AreEqual(-75.25, rebuilt.Longitude);
        Assert.AreEqual(120.5, rebuilt.Altitude);
        Assert.AreEqual(4.5, rebuilt.Accuracy);
        Assert.AreEqual(8, rebuilt.VerticalAccuracy);
        Assert.AreEqual(1.4, rebuilt.Speed);
        Assert.AreEqual(90, rebuilt.Course);
        Assert.AreEqual(timestamp, rebuilt.Timestamp);

        Assert.AreEqual(41.0, summary.Points[1].Latitude);
        Assert.AreEqual(-76.0, summary.Points[1].Longitude);
        Assert.IsNull(summary.Points[1].Altitude);
        Assert.IsNull(summary.Points[1].Speed);
        Assert.IsNull(summary.Points[1].Course);
    }

    [TestMethod]
    public void ToSummary_WalkWithoutPoints_HasNoPoints()
    {
        var summary = WalkRecord.From(WalkBuilder.Create(points: [])).ToSummary();

        Assert.IsEmpty(summary.Points);
    }

    static WalkStop StopAt(double latitude, double longitude, double? altitude, int minutesIn, int seconds)
    {
        var startedAt = new DateTimeOffset(2025, 1, 15, 8, 30, 0, TimeSpan.FromHours(-5)).AddMinutes(minutesIn);
        return new WalkStop(
            LocationBuilder.At(latitude, longitude, timestamp: startedAt, altitude: altitude),
            startedAt,
            TimeSpan.FromSeconds(seconds));
    }

    [TestMethod]
    public void From_WalkWithoutStops_HasNoStopsToWrite()
    {
        var record = WalkRecord.From(WalkBuilder.Create());

        Assert.IsNull(record.Stops);
    }

    [TestMethod]
    public void From_CopiesEveryStopInOrder()
    {
        var first = StopAt(40.25, -75.5, 98.5, minutesIn: 3, seconds: 90);
        var second = StopAt(40.5, -75.75, null, minutesIn: 9, seconds: 400);

        var record = WalkRecord.From(WalkBuilder.Create(stops: [first, second]));

        Assert.IsNotNull(record.Stops);
        Assert.HasCount(2, record.Stops);
        Assert.AreEqual(new StopRecord(40.25, -75.5, 98.5, first.StartedAt, TimeSpan.FromSeconds(90)), record.Stops[0]);
        Assert.AreEqual(new StopRecord(40.5, -75.75, null, second.StartedAt, TimeSpan.FromSeconds(400)), record.Stops[1]);
    }

    [TestMethod]
    public void ToSummary_RebuildsTheStops()
    {
        var first = StopAt(40.25, -75.5, 98.5, minutesIn: 3, seconds: 90);
        var second = StopAt(40.5, -75.75, null, minutesIn: 9, seconds: 400);

        var summary = WalkRecord.From(WalkBuilder.Create(stops: [first, second])).ToSummary();

        Assert.HasCount(2, summary.Stops);
        Assert.AreEqual(40.25, summary.Stops[0].Location.Latitude);
        Assert.AreEqual(-75.5, summary.Stops[0].Location.Longitude);
        Assert.AreEqual(98.5, summary.Stops[0].Location.Altitude);
        Assert.AreEqual(first.StartedAt, summary.Stops[0].StartedAt);
        Assert.AreEqual(first.StartedAt.Offset, summary.Stops[0].StartedAt.Offset);
        Assert.AreEqual(TimeSpan.FromSeconds(90), summary.Stops[0].Duration);

        Assert.AreEqual(40.5, summary.Stops[1].Location.Latitude);
        Assert.IsNull(summary.Stops[1].Location.Altitude);
        Assert.AreEqual(TimeSpan.FromSeconds(400), summary.Stops[1].Duration);
    }

    [TestMethod]
    public void ToSummary_RecordWithoutStops_HasNone()
    {
        var record = WalkRecord.From(WalkBuilder.Create()) with { Stops = null };

        Assert.IsEmpty(record.ToSummary().Stops);
    }

    static Location[] ThreePoints() =>
    [
        LocationBuilder.At(40.0, -75.0),
        LocationBuilder.At(40.001, -75.0),
        LocationBuilder.At(40.1, -75.0),
    ];

    [TestMethod]
    public void From_WalkThatWasNeverResumed_HasNoResumeIndexesToWrite()
    {
        var record = WalkRecord.From(WalkBuilder.Create());

        Assert.IsNull(record.ResumeIndexes);
    }

    [TestMethod]
    public void From_CopiesTheResumeIndexes()
    {
        var points = ThreePoints();
        var walk = WalkBuilder.Create(points: [.. points, LocationBuilder.At(40.2, -75.0)], resumeIndexes: [2, 3]);

        var record = WalkRecord.From(walk);

        Assert.IsNotNull(record.ResumeIndexes);
        CollectionAssert.AreEqual(new[] { 2, 3 }, record.ResumeIndexes.ToArray());
    }

    [TestMethod]
    public void From_LeavesOutResumeIndexesThatJoinNoTwoPoints()
    {
        var walk = WalkBuilder.Create(points: ThreePoints(), resumeIndexes: [0, 2, 2, 3, -1]);

        var record = WalkRecord.From(walk);

        Assert.IsNotNull(record.ResumeIndexes);
        CollectionAssert.AreEqual(new[] { 2 }, record.ResumeIndexes.ToArray());
    }

    [TestMethod]
    public void From_OnlyInvalidResumeIndexes_WritesNone()
    {
        var record = WalkRecord.From(WalkBuilder.Create(points: ThreePoints(), resumeIndexes: [0, 3]));

        Assert.IsNull(record.ResumeIndexes);
    }

    [TestMethod]
    public void ToSummary_RebuildsTheResumeIndexes()
    {
        var walk = WalkBuilder.Create(points: ThreePoints(), resumeIndexes: [1, 2]);

        var summary = WalkRecord.From(walk).ToSummary();

        CollectionAssert.AreEqual(new[] { 1, 2 }, summary.ResumeIndexes.ToArray());
    }

    [TestMethod]
    public void ToSummary_RecordWithoutResumeIndexes_HasNone()
    {
        var record = WalkRecord.From(WalkBuilder.Create()) with { ResumeIndexes = null };

        Assert.IsEmpty(record.ToSummary().ResumeIndexes);
    }

    [TestMethod]
    public void ToSummary_IgnoresResumeIndexesOutsideTheTrack()
    {
        var record = WalkRecord.From(WalkBuilder.Create(points: ThreePoints())) with { ResumeIndexes = [0, 2, 9] };

        CollectionAssert.AreEqual(new[] { 2 }, record.ToSummary().ResumeIndexes.ToArray());
    }
}
