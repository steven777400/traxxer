using Microsoft.Maui.Devices.Sensors;
using NSubstitute;
using Traxxer2.Core.Naming;
using Traxxer2.Core.Tests.TestData;

namespace Traxxer2.Core.Tests.Naming;

[TestClass]
public class CompositeWalkNamerTests
{
    readonly IGeocoding _geocoding = Substitute.For<IGeocoding>();

    void ArrangePlace(string? street, string? area) =>
        _geocoding.GetPlacemarksAsync(Arg.Any<double>(), Arg.Any<double>())
            .Returns(Task.FromResult<IEnumerable<Placemark>>([new Placemark { Thoroughfare = street, Locality = area }]));

    CompositeWalkNamer Create(FakeHttpHandler handler) =>
        new(new PoiWalkNamer(new HttpClient(handler)), new GeocodingWalkNamer(_geocoding));

    static string ParkReply(double meters) => PoiWalkNamerTests.Reply(
        PoiWalkNamerTests.Element("{\"name\":\"Lakeside Park\",\"leisure\":\"park\"}", PoiWalkNamerTests.BoundsAlongRoute(meters)));

    [TestMethod]
    public async Task SuggestNameAsync_OutAndBackThroughAPark_NamesThePark()
    {
        var namer = Create(FakeHttpHandler.Json(ParkReply(500)));

        var name = await namer.SuggestNameAsync(WalkBuilder.Create(points: RouteBuilder.OutAndBack(500)));

        Assert.AreEqual("Lakeside Park Out & Back", name);
    }

    [TestMethod]
    public async Task SuggestNameAsync_LoopWithoutFeatures_UsesStreetAndArea()
    {
        ArrangePlace("Elm Street", "Riverside");
        var namer = Create(FakeHttpHandler.Json(PoiWalkNamerTests.Reply()));

        var name = await namer.SuggestNameAsync(WalkBuilder.Create(points: RouteBuilder.Square(300)));

        Assert.AreEqual("Elm Street Loop, Riverside", name);
    }

    [TestMethod]
    public async Task SuggestNameAsync_PointToPoint_NamesStartAndEnd()
    {
        _geocoding.GetPlacemarksAsync(Arg.Any<double>(), Arg.Any<double>()).Returns(
            Task.FromResult<IEnumerable<Placemark>>([new Placemark { Thoroughfare = "Elm Street" }]),
            Task.FromResult<IEnumerable<Placemark>>([new Placemark { Thoroughfare = "Main Street" }]));
        var namer = Create(FakeHttpHandler.Failing());

        var name = await namer.SuggestNameAsync(WalkBuilder.Create(points: RouteBuilder.Straight(1000)));

        Assert.AreEqual("Elm Street → Main Street", name);
    }

    [TestMethod]
    public async Task SuggestNameAsync_PointToPointAlongATrail_PrefersTheTrailOverStreets()
    {
        _geocoding.GetPlacemarksAsync(Arg.Any<double>(), Arg.Any<double>()).Returns(
            Task.FromResult<IEnumerable<Placemark>>([new Placemark { Thoroughfare = "Highway 101" }]),
            Task.FromResult<IEnumerable<Placemark>>([new Placemark { Thoroughfare = "Main Street" }]));
        var namer = Create(FakeHttpHandler.Json(PoiWalkNamerTests.Reply(
            PoiWalkNamerTests.Element("{\"name\":\"Mill Creek Trail\",\"highway\":\"path\"}", PoiWalkNamerTests.BoundsAlongRoute(1000)))));

        var name = await namer.SuggestNameAsync(WalkBuilder.Create(points: RouteBuilder.Straight(1000)));

        Assert.AreEqual("Mill Creek Trail walk", name);
    }

    [TestMethod]
    public async Task SuggestNameAsync_LoopFollowingATrailPastAPark_PrefersTheTrail()
    {
        var namer = Create(FakeHttpHandler.Json(PoiWalkNamerTests.Reply(
            PoiWalkNamerTests.Element("{\"name\":\"Lakeside Park\",\"leisure\":\"park\"}", PoiWalkNamerTests.BoundsAlongRoute(500)),
            PoiWalkNamerTests.Element("{\"name\":\"Mill Creek Trail\",\"highway\":\"path\"}", PoiWalkNamerTests.BoundsAlongRoute(500)))));

        var name = await namer.SuggestNameAsync(WalkBuilder.Create(points: RouteBuilder.OutAndBack(500)));

        Assert.AreEqual("Mill Creek Trail Out & Back", name);
    }

    [TestMethod]
    public async Task SuggestNameAsync_TrailOnlyTouchedBriefly_DoesNotReplaceTheStreets()
    {
        _geocoding.GetPlacemarksAsync(Arg.Any<double>(), Arg.Any<double>()).Returns(
            Task.FromResult<IEnumerable<Placemark>>([new Placemark { Thoroughfare = "Elm Street" }]),
            Task.FromResult<IEnumerable<Placemark>>([new Placemark { Thoroughfare = "Main Street" }]));
        var namer = Create(FakeHttpHandler.Json(PoiWalkNamerTests.Reply(
            PoiWalkNamerTests.Element("{\"name\":\"Short Path\",\"highway\":\"footway\"}", PoiWalkNamerTests.BoundsAlongRoute(100)))));

        var name = await namer.SuggestNameAsync(WalkBuilder.Create(points: RouteBuilder.Straight(1000)));

        Assert.AreEqual("Elm Street → Main Street", name);
    }

    [TestMethod]
    public async Task SuggestNameAsync_EverythingOffline_ReturnsNull()
    {
        _geocoding.GetPlacemarksAsync(Arg.Any<double>(), Arg.Any<double>())
            .Returns(Task.FromException<IEnumerable<Placemark>>(new InvalidOperationException("offline")));
        var namer = Create(FakeHttpHandler.Failing());

        Assert.IsNull(await namer.SuggestNameAsync(WalkBuilder.Create(points: RouteBuilder.Square(300))));
    }

    [TestMethod]
    public void FallbackName_UsesThePartOfTheDayAndDate() =>
        Assert.AreEqual(
            "Morning walk, Wed 15 Jan",
            FallbackWalkNamer.Name(WalkBuilder.StartedAt, System.Globalization.CultureInfo.InvariantCulture));
}
