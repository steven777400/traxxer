using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Persistence;
using Traxxer2.Core.Tests.TestData;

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
}
