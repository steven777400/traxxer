using System.Globalization;
using System.Text.Json;
using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Naming;

namespace Traxxer2.Core.Tests.Naming;

[TestClass]
public class PoiWalkNamerTests
{
    /// <summary>Overpass bounds covering the first <paramref name="meters"/> of <see cref="RouteBuilder.Straight"/>.</summary>
    internal static string BoundsAlongRoute(double meters)
    {
        var start = RouteBuilder.Start;
        var end = RouteBuilder.Straight(meters)[^1];
        return string.Create(CultureInfo.InvariantCulture,
            $"{{\"minlat\":{start.Latitude - 0.0001},\"minlon\":{start.Longitude - 0.0001},\"maxlat\":{end.Latitude},\"maxlon\":{start.Longitude + 0.0001}}}");
    }

    internal static string Element(string tags, string bounds) =>
        $"{{\"type\":\"way\",\"id\":1,\"bounds\":{bounds},\"tags\":{tags}}}";

    internal static string Reply(params string[] elements) => $"{{\"elements\":[{string.Join(",", elements)}]}}";

    static IReadOnlyList<NearbyFeature> Score(string json, IReadOnlyList<Location> route)
    {
        using var document = JsonDocument.Parse(json);
        return PoiWalkNamer.Score(document.RootElement, RouteSampler.Resample(route, PoiWalkNamer.SampleIntervalMeters));
    }

    [TestMethod]
    public void BuildQuery_UsesInvariantCoordinatesAndTheSearchRadius()
    {
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        try
        {
            var query = PoiWalkNamer.BuildQuery([LocationBuilderAt(47.5, -122.25)]);

            StringAssert.Contains(query, "around:60,47.500000,-122.250000");
            StringAssert.StartsWith(query, "[out:json]");
            StringAssert.Contains(query, "out tags bb;");
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    static Location LocationBuilderAt(double lat, double lon) => new(lat, lon);

    [TestMethod]
    public void Score_ParkAlongTheWholeRoute_BeatsAPathAlongPartOfIt()
    {
        var route = RouteBuilder.Straight(1000);
        var json = Reply(
            Element("{\"name\":\"Short Path\",\"highway\":\"footway\"}", BoundsAlongRoute(200)),
            Element("{\"name\":\"Lakeside Park\",\"leisure\":\"park\"}", BoundsAlongRoute(1000)));

        var features = Score(json, route);

        Assert.HasCount(2, features);
        Assert.AreEqual("Lakeside Park", features[0].Name);
        Assert.AreEqual("Short Path", features[1].Name);
    }

    [TestMethod]
    public void Score_SameNameOnSeveralWays_IsMergedIntoOneFeature()
    {
        var route = RouteBuilder.Straight(1000);
        var json = Reply(
            Element("{\"name\":\"Mill Creek Trail\",\"highway\":\"path\"}", BoundsAlongRoute(300)),
            Element("{\"name\":\"Mill Creek Trail\",\"highway\":\"path\"}", BoundsAlongRoute(1000)));

        var features = Score(json, route);

        Assert.HasCount(1, features);
        Assert.AreEqual("Mill Creek Trail", features[0].Name);
    }

    [TestMethod]
    public void Score_UnnamedOrUnknownFeatures_AreIgnored()
    {
        var route = RouteBuilder.Straight(500);
        var json = Reply(
            Element("{\"leisure\":\"park\"}", BoundsAlongRoute(500)),
            Element("{\"name\":\"Main Street\",\"highway\":\"residential\"}", BoundsAlongRoute(500)));

        Assert.IsEmpty(Score(json, route));
    }

    [TestMethod]
    public void Score_UnexpectedReply_ReturnsNothing() =>
        Assert.IsEmpty(Score("{\"remark\":\"runtime error\"}", RouteBuilder.Straight(500)));

    [TestMethod]
    public async Task FindFeaturesAsync_Offline_ReturnsNothing()
    {
        var namer = new PoiWalkNamer(new HttpClient(FakeHttpHandler.Failing()));

        var features = await namer.FindFeaturesAsync(RouteBuilder.Straight(500));

        Assert.IsEmpty(features);
    }

    [TestMethod]
    public async Task FindFeaturesAsync_PostsTheQueryAndParsesTheReply()
    {
        var handler = FakeHttpHandler.Json(Reply(
            Element("{\"name\":\"Lakeside Park\",\"leisure\":\"park\"}", BoundsAlongRoute(500))));
        var namer = new PoiWalkNamer(new HttpClient(handler));

        var features = await namer.FindFeaturesAsync(RouteBuilder.Straight(500));

        Assert.HasCount(1, handler.RequestBodies);
        StringAssert.StartsWith(handler.RequestBodies[0], "data=");
        Assert.AreEqual("Lakeside Park", features.Single().Name);
    }
}
