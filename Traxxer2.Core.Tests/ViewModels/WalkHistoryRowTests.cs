using System.Globalization;
using Traxxer2.Core.Tests.Naming;
using Traxxer2.Core.Tests.TestData;
using Traxxer2.Core.Tracking;
using Traxxer2.Core.ViewModels;

namespace Traxxer2.Core.Tests.ViewModels;

[TestClass]
public class WalkHistoryRowTests
{
    static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    static WalkHistoryRow RowFor(WalkSummary walk) => WalkHistoryRow.From(WalkListEntry.From(walk), Invariant);

    [TestMethod]
    public void From_NullWalk_Throws() =>
        Assert.Throws<ArgumentNullException>(() => WalkHistoryRow.From(null!));

    // ---------------------------------------------------------------- Heading and date line

    [TestMethod]
    public void NamedWalk_HeadsTheRowWithTheNameAndShowsTheDateBelowIt()
    {
        var row = RowFor(WalkBuilder.Create() with { Name = "Lakeside Park Loop" });

        Assert.AreEqual("Lakeside Park Loop", row.TitleText);
        Assert.IsTrue(row.HasSubtitle);
        Assert.AreEqual(row.DateText, row.SubtitleText);
    }

    [TestMethod]
    public void UnnamedWalk_HeadsTheRowWithTheDateAndHasNoDateLine()
    {
        var row = RowFor(WalkBuilder.Create());

        Assert.AreEqual(row.DateText, row.TitleText);
        Assert.IsFalse(row.HasSubtitle);
        Assert.AreEqual(string.Empty, row.SubtitleText);
    }

    [TestMethod]
    public void WalkWithABlankName_IsTreatedAsUnnamed()
    {
        var row = RowFor(WalkBuilder.Create() with { Name = "   " });

        Assert.AreEqual(row.DateText, row.TitleText);
        Assert.IsFalse(row.HasSubtitle);
    }

    [TestMethod]
    public void DurationAndDistance_AreFormattedForTheBottomRow()
    {
        var row = RowFor(WalkBuilder.Create(distanceMeters: 1609.344));

        Assert.AreEqual("00:12:34", row.DurationText);
        Assert.AreEqual("1.00 mi", row.DistanceText);
    }

    // ---------------------------------------------------------------- Route thumbnail

    [TestMethod]
    public void WalkWithARoute_HasARouteToDraw()
    {
        var walk = WalkBuilder.Create(points: RouteBuilder.Square(200));

        var row = RowFor(walk);

        Assert.IsTrue(row.HasRoute);
        Assert.AreEqual(RoutePreview.From(walk.Points), row.Route);
    }

    [TestMethod]
    public void WalkWithoutARoute_HasNothingToDraw()
    {
        var row = RowFor(WalkBuilder.Create(points: []));

        Assert.IsFalse(row.HasRoute);
        Assert.IsNull(row.Route);
    }

    [TestMethod]
    public void RowsForTheSameWalk_AreEqual() =>
        Assert.AreEqual(
            RowFor(WalkBuilder.Create(id: Guid.Empty, points: RouteBuilder.Square(200))),
            RowFor(WalkBuilder.Create(id: Guid.Empty, points: RouteBuilder.Square(200))));

    [TestMethod]
    public void RowsWithDifferentRoutes_AreNotEqual() =>
        Assert.AreNotEqual(
            RowFor(WalkBuilder.Create(id: Guid.Empty, points: RouteBuilder.Square(200))),
            RowFor(WalkBuilder.Create(id: Guid.Empty, points: RouteBuilder.Straight(200))));
}
