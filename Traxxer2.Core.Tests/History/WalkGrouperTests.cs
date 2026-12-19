using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.History;
using Traxxer2.Core.Naming;
using Traxxer2.Core.Tests.TestData;
using Traxxer2.Core.Tracking;
using Traxxer2.Core.ViewModels;

namespace Traxxer2.Core.Tests.History;

[TestClass]
public class WalkGrouperTests
{
    static readonly DateTimeOffset Day1 = new(2025, 1, 1, 9, 0, 0, TimeSpan.Zero);

    static WalkHistoryRow Row(DateTimeOffset startedAt, string? name = null, WalkArea? area = null, bool pending = false) =>
        WalkHistoryRow.From(WalkListEntry.From(WalkBuilder.Create(startedAt: startedAt)) with
        {
            Name = name,
            NamePending = pending,
            Area = area,
        });

    static WalkHistoryRow RowWithRoute(DateTimeOffset startedAt, string? name, Location[] points, double distanceMeters, bool pending = false) =>
        WalkHistoryRow.From(WalkListEntry.From(WalkBuilder.Create(distanceMeters: distanceMeters, startedAt: startedAt, points: points)) with
        {
            Name = name,
            NamePending = pending,
        });

    static WalkArea Box(double lat, double lon, double size = 0.005) => new(lat, lon, lat, lon, lat + size, lon + size);

    // ---------------------------------------------------------------- Location

    [TestMethod]
    public void Location_SameName_IsOneGroup()
    {
        var a = Row(Day1, "Lakeside Loop", Box(40, -75));
        var b = Row(Day1.AddDays(1), "lakeside loop", Box(41, -75));

        var groups = RouteSimilarity.Group([a, b], null);

        Assert.HasCount(1, groups);
        CollectionAssert.AreEqual(new[] { b.Id, a.Id }, groups[0].Walks.Select(row => row.Id).ToArray());
    }

    [TestMethod]
    public void Location_SimilarRoutesWithDifferentNames_AreOneGroup()
    {
        var loop = new[]
        {
            LocationBuilder.At(40.0, -75.0),
            LocationBuilder.At(40.0, -74.994),
            LocationBuilder.At(40.003, -74.994),
            LocationBuilder.At(40.003, -75.0),
            LocationBuilder.At(40.0, -75.0),
        };
        var a = RowWithRoute(Day1, "A", loop, distanceMeters: 1700);
        var b = RowWithRoute(Day1.AddDays(1), "B", loop.Reverse().ToArray(), distanceMeters: 1720);

        var groups = RouteSimilarity.Group([a, b], null);

        Assert.HasCount(1, groups);
    }

    [TestMethod]
    public void Location_OverlappingBoxesWithDifferentRoutes_AreSeparateGroups()
    {
        var perimeter = new[]
        {
            LocationBuilder.At(40.0, -75.0),
            LocationBuilder.At(40.0, -74.995),
            LocationBuilder.At(40.004, -74.995),
            LocationBuilder.At(40.004, -75.0),
            LocationBuilder.At(40.0, -75.0),
        };
        var bowtie = new[]
        {
            LocationBuilder.At(40.0, -75.0),
            LocationBuilder.At(40.004, -74.995),
            LocationBuilder.At(40.0, -74.995),
            LocationBuilder.At(40.004, -75.0),
            LocationBuilder.At(40.0, -75.0),
        };
        var a = RowWithRoute(Day1, "Perimeter", perimeter, distanceMeters: 1700);
        var b = RowWithRoute(Day1.AddDays(1), "Cross", bowtie, distanceMeters: 1900);

        Assert.HasCount(2, RouteSimilarity.Group([a, b], null));
    }

    [TestMethod]
    public void Location_SameRouteWithDissimilarDistance_AreSeparateGroups()
    {
        var loop = new[]
        {
            LocationBuilder.At(40.0, -75.0),
            LocationBuilder.At(40.0, -74.994),
            LocationBuilder.At(40.003, -74.994),
            LocationBuilder.At(40.003, -75.0),
            LocationBuilder.At(40.0, -75.0),
        };
        var oneLap = RowWithRoute(Day1, "One Lap", loop, distanceMeters: 1700);
        var twoLaps = RowWithRoute(Day1.AddDays(1), "Two Laps", loop, distanceMeters: 3400);

        Assert.HasCount(2, RouteSimilarity.Group([oneLap, twoLaps], null));
    }

    [TestMethod]
    public void Location_ChainOfMatches_IsMergedTransitively()
    {
        var a = Row(Day1, "Park", Box(40, -75));
        var b = Row(Day1.AddDays(1), "Park", Box(42, -75));
        var c = Row(Day1.AddDays(2), "River", Box(42, -75));

        Assert.HasCount(1, RouteSimilarity.Group([a, b, c], null));
    }

    [TestMethod]
    public void Location_PendingOrMissingNames_DoNotLinkWalks()
    {
        var a = Row(Day1, "Morning walk", Box(40, -75), pending: true);
        var b = Row(Day1, "Morning walk", Box(42, -75), pending: true);
        var c = Row(Day1, null, Box(44, -75));
        var d = Row(Day1, null, Box(46, -75));

        Assert.HasCount(4, RouteSimilarity.Group([a, b, c, d], null));
    }

    [TestMethod]
    public void Location_OrdersByDistanceFromTheReference_UnknownLast()
    {
        var far = Row(Day1, "Far", Box(41, -75));
        var near = Row(Day1, "Near", Box(40, -75));
        var unknown = Row(Day1.AddDays(5), "Unknown");

        var groups = RouteSimilarity.Group([far, unknown, near], LocationBuilder.At(40.001, -74.999));

        CollectionAssert.AreEqual(new[] { "Near", "Far", "Unknown" }, groups.Select(group => group.Title).ToArray());
        Assert.AreEqual(0, groups[0].DistanceMeters);
        Assert.IsNull(groups[2].DistanceMeters);
    }

    [TestMethod]
    public void Location_WithoutReference_OrdersByNewestWalk()
    {
        var older = Row(Day1, "Older", Box(40, -75));
        var newer = Row(Day1.AddDays(1), "Newer", Box(41, -75));

        var groups = RouteSimilarity.Group([older, newer], null);

        CollectionAssert.AreEqual(new[] { "Newer", "Older" }, groups.Select(group => group.Title).ToArray());
        Assert.IsNull(groups[0].DistanceMeters);
    }

    [TestMethod]
    public void Location_Title_IsTheMostCommonName_TiesToTheNewest()
    {
        var area = Box(40, -75);
        var common = RouteSimilarity.Group(
            [Row(Day1, "Park", area), Row(Day1.AddDays(1), "Park", area), Row(Day1.AddDays(2), "River", area)], null);
        var tie = RouteSimilarity.Group([Row(Day1, "Park", area), Row(Day1.AddDays(1), "River", area)], null);

        Assert.AreEqual("Park", common.Single().Title);
        Assert.AreEqual("River", tie.Single().Title);
    }

    [TestMethod]
    public void Location_Title_FallsBackToTheNewestWalksHeading()
    {
        var walk = Row(Day1, null, Box(40, -75));

        Assert.AreEqual(walk.TitleText, RouteSimilarity.Group([walk], null).Single().Title);
    }

    [TestMethod]
    public void Location_Key_IsTheOldestWalksId()
    {
        var older = Row(Day1, "Park");
        var newer = Row(Day1.AddDays(1), "Park");

        Assert.AreEqual(older.Id.ToString("N"), RouteSimilarity.Group([newer, older], null).Single().Key);
    }

    // ---------------------------------------------------------------- Date

    [TestMethod]
    public void Date_GroupsByYearMonthAndDay_NewestFirst()
    {
        var walks = new[]
        {
            Row(new DateTimeOffset(2024, 12, 31, 9, 0, 0, TimeSpan.Zero)),
            Row(new DateTimeOffset(2025, 3, 1, 9, 0, 0, TimeSpan.Zero)),
            Row(new DateTimeOffset(2025, 3, 1, 18, 0, 0, TimeSpan.Zero)),
            Row(new DateTimeOffset(2025, 3, 5, 9, 0, 0, TimeSpan.Zero)),
            Row(new DateTimeOffset(2025, 1, 2, 9, 0, 0, TimeSpan.Zero)),
        };

        var years = WalkDateGrouper.Group(walks);

        CollectionAssert.AreEqual(new[] { 2025, 2024 }, years.Select(year => year.Year).ToArray());
        CollectionAssert.AreEqual(new[] { 3, 1 }, years[0].Months.Select(month => month.Month).ToArray());
        CollectionAssert.AreEqual(new[] { 5, 1 }, years[0].Months[0].Days.Select(day => day.Day).ToArray());
        CollectionAssert.AreEqual(
            new[] { walks[2].Id, walks[1].Id },
            years[0].Months[0].Days[1].Walks.Select(row => row.Id).ToArray());
    }

    [TestMethod]
    public void Date_UsesTheWallClockDateWhereTheWalkWasRecorded()
    {
        // 07:05 at UTC+9 on Mar 2 is still Mar 1 in UTC.
        var walk = Row(new DateTimeOffset(2025, 3, 2, 7, 5, 0, TimeSpan.FromHours(9)));

        Assert.AreEqual(2, WalkDateGrouper.Group([walk]).Single().Months.Single().Days.Single().Day);
    }
}
