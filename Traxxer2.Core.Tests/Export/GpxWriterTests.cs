using System.Xml.Linq;
using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Export;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Tests.Export;

[TestClass]
public class GpxWriterTests
{
    static readonly XNamespace Gpx = "http://www.topografix.com/GPX/1/1";
    static readonly DateTimeOffset Start = new(2025, 1, 15, 8, 30, 0, TimeSpan.FromHours(-5));

    static WalkSummary Walk(string? name, params Location[] points) =>
        new(Guid.NewGuid(), Start, TimeSpan.FromMinutes(10), 100, points) { Name = name };

    static Location Point(double lat, double lon, double? altitude, DateTimeOffset time) =>
        new(lat, lon, time) { Altitude = altitude };

    [TestMethod]
    public void Write_ProducesWellFormedGpx11WithOnePointPerLocation()
    {
        var walk = Walk("Park Loop",
            Point(45.1, -93.2, 250, Start),
            Point(45.2, -93.3, 251.5, Start.AddSeconds(5)),
            Point(45.3, -93.4, 252, Start.AddSeconds(10)));

        var doc = XDocument.Parse(GpxWriter.Write(walk));

        Assert.AreEqual(Gpx + "gpx", doc.Root!.Name);
        Assert.AreEqual("1.1", doc.Root.Attribute("version")!.Value);
        Assert.AreEqual(3, doc.Descendants(Gpx + "trkpt").Count());
        Assert.AreEqual("Park Loop", doc.Root.Element(Gpx + "metadata")!.Element(Gpx + "name")!.Value);
        Assert.AreEqual("2025-01-15T13:30:00Z", doc.Root.Element(Gpx + "metadata")!.Element(Gpx + "time")!.Value);
    }

    [TestMethod]
    public void Write_FormatsCoordinatesElevationAndUtcTimeInvariantly()
    {
        var walk = Walk(null, Point(45.123456789, -93.5, 251.5, Start.AddSeconds(5)));

        var point = XDocument.Parse(GpxWriter.Write(walk)).Descendants(Gpx + "trkpt").Single();

        Assert.AreEqual("45.12345679", point.Attribute("lat")!.Value);
        Assert.AreEqual("-93.5", point.Attribute("lon")!.Value);
        Assert.AreEqual("251.5", point.Element(Gpx + "ele")!.Value);
        Assert.AreEqual("2025-01-15T13:30:05Z", point.Element(Gpx + "time")!.Value);
    }

    [TestMethod]
    public void Write_OmitsElevationWhenUnknown()
    {
        var walk = Walk(null, Point(45, -93, null, Start));

        var point = XDocument.Parse(GpxWriter.Write(walk)).Descendants(Gpx + "trkpt").Single();

        Assert.IsNull(point.Element(Gpx + "ele"));
    }

    [TestMethod]
    public void Write_WalkThatWasNeverResumed_WritesOneTrackSegment()
    {
        var walk = Walk(null,
            Point(45.1, -93.2, null, Start),
            Point(45.2, -93.3, null, Start.AddSeconds(5)));

        var doc = XDocument.Parse(GpxWriter.Write(walk));

        Assert.AreEqual(1, doc.Descendants(Gpx + "trkseg").Count());
        Assert.AreEqual(2, doc.Descendants(Gpx + "trkseg").Single().Elements(Gpx + "trkpt").Count());
    }

    [TestMethod]
    public void Write_ResumedWalk_StartsANewTrackSegmentAfterEachGap()
    {
        var walk = Walk(null,
            Point(45.1, -93.2, null, Start),
            Point(45.2, -93.2, null, Start.AddSeconds(5)),
            Point(45.5, -93.2, null, Start.AddSeconds(10)),
            Point(45.6, -93.2, null, Start.AddSeconds(15)),
            Point(45.9, -93.2, null, Start.AddSeconds(20)))
            with { ResumeIndexes = [2, 4] };

        var segments = XDocument.Parse(GpxWriter.Write(walk)).Descendants(Gpx + "trkseg").ToArray();

        Assert.HasCount(3, segments);
        CollectionAssert.AreEqual(new[] { 2, 2, 1 }, segments.Select(s => s.Elements(Gpx + "trkpt").Count()).ToArray());
        Assert.AreEqual("45.5", segments[1].Elements(Gpx + "trkpt").First().Attribute("lat")!.Value);
    }

    [TestMethod]
    public void Write_ResumeIndexesOutsideTheTrack_AreIgnored()
    {
        var walk = Walk(null,
            Point(45.1, -93.2, null, Start),
            Point(45.2, -93.3, null, Start.AddSeconds(5)))
            with { ResumeIndexes = [0, 7] };

        var doc = XDocument.Parse(GpxWriter.Write(walk));

        Assert.AreEqual(1, doc.Descendants(Gpx + "trkseg").Count());
        Assert.AreEqual(2, doc.Descendants(Gpx + "trkpt").Count());
    }

    [TestMethod]
    public void Write_EscapesName()
    {
        var walk = Walk("Tom & Jerry's <Loop>", Point(45, -93, null, Start));

        var doc = XDocument.Parse(GpxWriter.Write(walk));

        Assert.AreEqual("Tom & Jerry's <Loop>", doc.Descendants(Gpx + "trk").Single().Element(Gpx + "name")!.Value);
    }

    [TestMethod]
    public void Write_WithoutName_OmitsNameElements()
    {
        var doc = XDocument.Parse(GpxWriter.Write(Walk(null, Point(45, -93, null, Start))));

        Assert.IsFalse(doc.Descendants(Gpx + "name").Any());
    }

    static WalkStop StopAt(double lat, double lon, double? altitude, DateTimeOffset time, TimeSpan duration) =>
        new(Point(lat, lon, altitude, time), time, duration);

    [TestMethod]
    public void Write_WithoutStops_WritesNoWaypoints()
    {
        var doc = XDocument.Parse(GpxWriter.Write(Walk(null, Point(45, -93, null, Start))));

        Assert.IsFalse(doc.Descendants(Gpx + "wpt").Any());
    }

    [TestMethod]
    public void Write_WritesEachStopAsAWaypointWithItsTimeAndDuration()
    {
        var stopTime = Start.AddMinutes(3);
        var walk = Walk(null, Point(45, -93, null, Start), Point(45.1, -93.1, null, Start.AddMinutes(9))) with
        {
            Stops =
            [
                StopAt(45.123456789, -93.5, 251.5, stopTime, TimeSpan.FromSeconds(95.4)),
                StopAt(45.2, -93.6, null, Start.AddMinutes(6), TimeSpan.FromMinutes(2)),
            ],
        };

        var waypoints = XDocument.Parse(GpxWriter.Write(walk)).Root!.Elements(Gpx + "wpt").ToList();

        Assert.HasCount(2, waypoints);
        Assert.AreEqual("45.12345679", waypoints[0].Attribute("lat")!.Value);
        Assert.AreEqual("-93.5", waypoints[0].Attribute("lon")!.Value);
        Assert.AreEqual("251.5", waypoints[0].Element(Gpx + "ele")!.Value);
        Assert.AreEqual("2025-01-15T13:33:00Z", waypoints[0].Element(Gpx + "time")!.Value);
        Assert.AreEqual("Stop", waypoints[0].Element(Gpx + "name")!.Value);
        Assert.AreEqual("Stopped for 95 s", waypoints[0].Element(Gpx + "desc")!.Value);
        Assert.IsNull(waypoints[1].Element(Gpx + "ele"));
        Assert.AreEqual("Stopped for 120 s", waypoints[1].Element(Gpx + "desc")!.Value);
    }

    [TestMethod]
    public void Write_PutsWaypointsBetweenMetadataAndTrackAsGpxRequires()
    {
        var walk = Walk("Loop", Point(45, -93, null, Start)) with
        {
            Stops = [StopAt(45, -93, null, Start.AddMinutes(1), TimeSpan.FromMinutes(1))],
        };

        var names = XDocument.Parse(GpxWriter.Write(walk)).Root!.Elements().Select(e => e.Name.LocalName).ToArray();

        CollectionAssert.AreEqual(new[] { "metadata", "wpt", "trk" }, names);
    }

    // 300 m straight north then straight back, a point every 5 m and every 4 s; the far end is point 60, at 230 m
    // altitude when it is known, while every other point is at 200 m.
    static Location[] OutAndBack(double? farEndAltitude = 230)
    {
        const double MetersPerDegree = 111_194.93;
        var points = new Location[121];
        for (var i = 0; i < points.Length; i++)
        {
            var north = (i <= 60 ? i : 120 - i) * 5;
            var altitude = i == 60 ? farEndAltitude : 200;
            points[i] = Point(45 + north / MetersPerDegree, -93, altitude, Start.AddSeconds(i * 4));
        }

        return points;
    }

    [TestMethod]
    public void Write_WritesEachUTurnAsAWaypointWithItsPlaceAndTime()
    {
        var points = OutAndBack();

        var waypoints = XDocument.Parse(GpxWriter.Write(Walk(null, points))).Root!.Elements(Gpx + "wpt").ToList();

        Assert.HasCount(1, waypoints);
        var uTurn = waypoints[0];
        Assert.AreEqual(points[60].Latitude.ToString("0.0#######", System.Globalization.CultureInfo.InvariantCulture), uTurn.Attribute("lat")!.Value);
        Assert.AreEqual("-93.0", uTurn.Attribute("lon")!.Value);
        Assert.AreEqual("230.0", uTurn.Element(Gpx + "ele")!.Value);
        Assert.AreEqual("2025-01-15T13:34:00Z", uTurn.Element(Gpx + "time")!.Value);
        Assert.AreEqual("U-turn", uTurn.Element(Gpx + "name")!.Value);
        Assert.IsFalse(string.IsNullOrWhiteSpace(uTurn.Element(Gpx + "desc")!.Value));
    }

    [TestMethod]
    public void Write_OmitsTheUTurnElevationWhenUnknown()
    {
        var walk = Walk(null, OutAndBack(farEndAltitude: null));

        var uTurn = XDocument.Parse(GpxWriter.Write(walk)).Root!.Elements(Gpx + "wpt").Single();

        Assert.IsNull(uTurn.Element(Gpx + "ele"));
    }

    [TestMethod]
    public void Write_WithoutUTurns_WritesNoUTurnWaypoints()
    {
        var straight = Enumerable.Range(0, 121)
            .Select(i => Point(45 + i * 5 / 111_194.93, -93, 200, Start.AddSeconds(i * 4)))
            .ToArray();

        var doc = XDocument.Parse(GpxWriter.Write(Walk(null, straight)));

        Assert.IsFalse(doc.Descendants(Gpx + "wpt").Any());
    }

    [TestMethod]
    public void Write_PutsUTurnWaypointsAfterTheStopsAndBeforeTheTrack()
    {
        var walk = Walk("Out and back", OutAndBack()) with
        {
            Stops = [StopAt(45, -93, null, Start.AddMinutes(1), TimeSpan.FromMinutes(1))],
        };

        var root = XDocument.Parse(GpxWriter.Write(walk)).Root!;

        CollectionAssert.AreEqual(new[] { "metadata", "wpt", "wpt", "trk" }, root.Elements().Select(e => e.Name.LocalName).ToArray());
        CollectionAssert.AreEqual(new[] { "Stop", "U-turn" }, root.Elements(Gpx + "wpt").Select(w => w.Element(Gpx + "name")!.Value).ToArray());
    }

    [TestMethod]
    public void Write_UTurnAtAStop_IsWrittenOnlyAsTheStop()
    {
        var points = OutAndBack();
        var walk = Walk(null, points) with
        {
            Stops = [StopAt(points[60].Latitude, -93, 230, Start.AddMinutes(4), TimeSpan.FromSeconds(90))],
        };

        var names = XDocument.Parse(GpxWriter.Write(walk)).Root!.Elements(Gpx + "wpt").Select(w => w.Element(Gpx + "name")!.Value).ToArray();

        CollectionAssert.AreEqual(new[] { "Stop" }, names);
    }
}
