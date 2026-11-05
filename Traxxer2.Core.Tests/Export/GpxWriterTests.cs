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
}
