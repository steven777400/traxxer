using Microsoft.Maui.Devices.Sensors;
using NSubstitute;
using Traxxer2.Core.Naming;
using Traxxer2.Core.Tests.TestData;

namespace Traxxer2.Core.Tests.Naming;

[TestClass]
public class CompositeWalkNamerTests
{
    const double MetersPerDegreeLatitude = 111_194.93;

    readonly IGeocoding _geocoding = Substitute.For<IGeocoding>();

    void ArrangePlace(string? street, string? area) =>
        _geocoding.GetPlacemarksAsync(Arg.Any<double>(), Arg.Any<double>())
            .Returns(Task.FromResult<IEnumerable<Placemark>>([new Placemark { Thoroughfare = street, Locality = area }]));

    // The street depends on how far north of the route's start the looked-up location is, in meters.
    void ArrangeStreetByNorthing(Func<double, string> streetAt) =>
        _geocoding.GetPlacemarksAsync(Arg.Any<double>(), Arg.Any<double>())
            .Returns(call =>
            {
                var northing = (call.ArgAt<double>(0) - RouteBuilder.Start.Latitude) * MetersPerDegreeLatitude;
                return Task.FromResult<IEnumerable<Placemark>>([new Placemark { Thoroughfare = streetAt(northing) }]);
            });

    CompositeWalkNamer Create(FakeHttpHandler handler) =>
        new(new GeocodingWalkNamer(_geocoding));

    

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
    public async Task SuggestNameAsync_OutAndBack_UsesTheMostCommonStreetNotTheFarthestOne()
    {
        // Only the turnaround, 1000 m out, is on Main Street; most of the route is along Elm Street.
        ArrangeStreetByNorthing(northing => northing >= 900 ? "Main Street" : "Elm Street");
        var namer = Create(FakeHttpHandler.Failing());

        var name = await namer.SuggestNameAsync(WalkBuilder.Create(points: RouteBuilder.OutAndBack(1000)));

        Assert.AreEqual("Elm Street Out & Back", name);
    }

    [TestMethod]
    public async Task SuggestNameAsync_StreetsTie_PrefersTheOneFarthestFromTheStart()
    {
        ArrangeStreetByNorthing(northing => northing switch
        {
            < 300 => "Elm Street",
            < 600 => "Oak Street",
            < 850 => "Pine Street",
            _ => "Main Street",
        });
        var namer = Create(FakeHttpHandler.Failing());

        var name = await namer.SuggestNameAsync(WalkBuilder.Create(points: RouteBuilder.OutAndBack(1000)));

        Assert.AreEqual("Pine Street Out & Back", name);
    }

    [TestMethod]
    public async Task SuggestNameAsync_Loop_AddsTheAreaToTheStreet()
    {
        ArrangePlace("Elm Street", "Riverside");
        var namer = Create(FakeHttpHandler.Failing());

        var name = await namer.SuggestNameAsync(WalkBuilder.Create(points: RouteBuilder.Square(1000)));

        Assert.AreEqual("Elm Street Loop, Riverside", name);
    }

    [TestMethod]
    public async Task SuggestNameAsync_LoopWithoutStreets_UsesTheMostCommonArea()
    {
        ArrangePlace(null, "Riverside");
        var namer = Create(FakeHttpHandler.Failing());

        var name = await namer.SuggestNameAsync(WalkBuilder.Create(points: RouteBuilder.Square(1000)));

        Assert.AreEqual("Riverside Loop", name);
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
