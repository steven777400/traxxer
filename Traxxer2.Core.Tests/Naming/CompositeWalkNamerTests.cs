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
