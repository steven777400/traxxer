using System.Collections.Specialized;
using Microsoft.Maui.Devices.Sensors;
using NSubstitute;
using Traxxer2.Core.Abstractions;
using Traxxer2.Core.Persistence;
using Traxxer2.Core.Tests.Fakes;
using Traxxer2.Core.Tests.TestData;
using Traxxer2.Core.Tracking;
using Traxxer2.Core.ViewModels;

namespace Traxxer2.Core.Tests.ViewModels;

[TestClass]
public class HistoryViewModelGroupingTests
{
    readonly IWalkRepository _repository = Substitute.For<IWalkRepository>();
    readonly FakeWalkSavedSource _saved = new();
    readonly IDialogService _dialogs = Substitute.For<IDialogService>();
    readonly IWalkDetailPresenter _presenter = Substitute.For<IWalkDetailPresenter>();
    readonly IMapService _map = Substitute.For<IMapService>();
    readonly HistoryViewModel _vm;

    public HistoryViewModelGroupingTests()
    {
        ArrangeWalks();
        _vm = new HistoryViewModel(_repository, _saved, _dialogs, _presenter, map: _map);
    }

    static DateTimeOffset At(int year, int month, int day, int hour = 9) => new(year, month, day, hour, 0, 0, TimeSpan.Zero);

    static WalkSummary Walk(DateTimeOffset startedAt, string? name = null, double latitude = 40) =>
        WalkBuilder.Create(
            startedAt: startedAt,
            points: [LocationBuilder.At(latitude, -75), LocationBuilder.At(latitude + 0.002, -75)]) with { Name = name };

    void ArrangeWalks(params WalkSummary[] walks) =>
        _repository.ListAsync(Arg.Any<CancellationToken>())
            .Returns(new WalkListResult(walks.Select(WalkListEntry.From).ToArray(), 0));

    string[] Lines() => _vm.Items
        .Select(item => item switch
        {
            HistoryGroupHeader header => $"{header.Level}:{header.Title}{(header.IsExpanded ? "" : "+")}",
            HistoryWalkItem walk => $"{walk.Level}:{walk.Row.Id}",
            _ => "?",
        })
        .ToArray();

    HistoryGroupHeader HeaderTitled(string title) =>
        _vm.Items.OfType<HistoryGroupHeader>().Single(header => header.Title == title);

    [TestMethod]
    public void StartsGroupedByDate()
    {
        Assert.AreEqual(HistoryGrouping.Date, _vm.Grouping);
        Assert.IsTrue(_vm.IsDateGrouping);
        Assert.IsFalse(_vm.IsLocationGrouping);
    }

    [TestMethod]
    public async Task Date_NewestYearAndMonthStartExpanded_OthersCollapsed()
    {
        var newest = Walk(At(2025, 3, 5));
        var sameMonth = Walk(At(2025, 3, 1));
        var olderMonth = Walk(At(2025, 1, 2));
        var olderYear = Walk(At(2024, 12, 31));
        ArrangeWalks(olderYear, olderMonth, sameMonth, newest);

        await _vm.LoadAsync();

        CollectionAssert.AreEqual(
            new[]
            {
                "0:2025", "1:March", "2:Wed, Mar 5", $"3:{newest.Id}", "2:Sat, Mar 1", $"3:{sameMonth.Id}",
                "1:January+", "0:2024+",
            },
            Lines(),
            string.Join(" | ", Lines()));
    }

    [TestMethod]
    public async Task Date_NoWalksThisMonth_ExpandsTheLastMonthWithWalks()
    {
        ArrangeWalks(Walk(At(2020, 6, 1)), Walk(At(2020, 2, 1)));

        await _vm.LoadAsync();

        Assert.IsTrue(HeaderTitled("June").IsExpanded);
        Assert.IsFalse(HeaderTitled("February").IsExpanded);
    }

    [TestMethod]
    public async Task ToggleGroup_CollapsesAndExpandsInPlace()
    {
        var walk = Walk(At(2025, 3, 5));
        ArrangeWalks(walk, Walk(At(2024, 1, 1)));
        await _vm.LoadAsync();
        var before = Lines();
        var actions = new List<NotifyCollectionChangedAction>();
        _vm.Items.CollectionChanged += (_, e) => actions.Add(e.Action);

        var year = HeaderTitled("2025");
        _vm.ToggleGroupCommand.Execute(year);

        CollectionAssert.AreEqual(new[] { "0:2025+", "0:2024+" }, Lines());
        Assert.IsFalse(year.IsExpanded);

        _vm.ToggleGroupCommand.Execute(year);

        CollectionAssert.AreEqual(before, Lines());
        Assert.IsTrue(actions.All(action => action is NotifyCollectionChangedAction.Add or NotifyCollectionChangedAction.Remove));
        Assert.AreSame(year, _vm.Items[0]);
    }

    [TestMethod]
    public async Task ToggleGroup_ExpandingAParent_RestoresChildrenAsTheyWere()
    {
        ArrangeWalks(Walk(At(2025, 3, 5)), Walk(At(2025, 1, 5)));
        await _vm.LoadAsync();

        _vm.ToggleGroupCommand.Execute(HeaderTitled("March"));
        _vm.ToggleGroupCommand.Execute(HeaderTitled("2025"));
        _vm.ToggleGroupCommand.Execute(HeaderTitled("2025"));

        CollectionAssert.AreEqual(new[] { "0:2025", "1:March+", "1:January+" }, Lines());
    }

    [TestMethod]
    public async Task ExpandedState_SurvivesANewlySavedWalk()
    {
        ArrangeWalks(Walk(At(2025, 3, 5)), Walk(At(2024, 1, 5)));
        await _vm.LoadAsync();
        _vm.ToggleGroupCommand.Execute(HeaderTitled("2024"));

        _saved.Raise(Walk(At(2025, 3, 6)));

        Assert.IsTrue(HeaderTitled("2024").IsExpanded);
        Assert.HasCount(2, _vm.Items.OfType<HistoryWalkItem>().Where(item => item.Row.StartedAt.Year == 2025));
    }

    [TestMethod]
    public async Task Location_OrdersPlacesByDistanceFromTheMapCenter_NearestExpanded()
    {
        var far = Walk(At(2025, 3, 5), "Far Park", latitude: 41);
        var near = Walk(At(2025, 1, 5), "Near Park", latitude: 40);
        ArrangeWalks(far, near);
        _map.Center.Returns(LocationBuilder.At(40.001, -75));
        await _vm.LoadAsync();

        _vm.SetGroupingCommand.Execute(HistoryGrouping.Location);

        Assert.IsTrue(_vm.IsLocationGrouping);
        CollectionAssert.AreEqual(new[] { "0:Near Park", $"1:{near.Id}", "0:Far Park+" }, Lines());
        StringAssert.Contains(HeaderTitled("Near Park").SummaryText, "Here");
    }

    [TestMethod]
    public async Task Location_WithoutAMapCenter_OrdersPlacesByNewestWalk()
    {
        ArrangeWalks(Walk(At(2025, 1, 5), "Near Park", latitude: 40), Walk(At(2025, 3, 5), "Far Park", latitude: 41));
        _map.Center.Returns((Location?)null);
        await _vm.LoadAsync();

        _vm.SetGroupingCommand.Execute(HistoryGrouping.Location);

        CollectionAssert.AreEqual(
            new[] { "Far Park", "Near Park" },
            _vm.Items.OfType<HistoryGroupHeader>().Select(header => header.Title).ToArray());
    }

    [TestMethod]
    public async Task RefreshMapCenter_ReordersPlaces()
    {
        ArrangeWalks(Walk(At(2025, 1, 5), "South", latitude: 40), Walk(At(2025, 3, 5), "North", latitude: 41));
        _map.Center.Returns(LocationBuilder.At(40, -75));
        await _vm.LoadAsync();
        _vm.SetGroupingCommand.Execute(HistoryGrouping.Location);

        _map.Center.Returns(LocationBuilder.At(41, -75));
        _vm.RefreshMapCenter();

        Assert.AreEqual("North", ((HistoryGroupHeader)_vm.Items[0]).Title);
    }

    [TestMethod]
    public async Task SwitchingBackToDate_ShowsDateSections()
    {
        ArrangeWalks(Walk(At(2025, 3, 5), "Park"));
        await _vm.LoadAsync();

        _vm.SetGroupingCommand.Execute(HistoryGrouping.Location);
        _vm.SetGroupingCommand.Execute(HistoryGrouping.Date);

        Assert.AreEqual("2025", ((HistoryGroupHeader)_vm.Items[0]).Title);
    }

    [TestMethod]
    public async Task Location_DifferentRoutesFromSameStart_AreSeparateSections()
    {
        var origin = LocationBuilder.At(47.02, -122.92);
        var westLoop = WalkBuilder.Create(
                distanceMeters: 1800,
                startedAt: At(2025, 3, 1),
                points:
                [
                    origin,
                    LocationBuilder.At(47.02, -122.928),
                    LocationBuilder.At(47.023, -122.928),
                    LocationBuilder.At(47.023, -122.92),
                    origin,
                ]) with { Name = "West Loop" };
        var eastLoop = WalkBuilder.Create(
                distanceMeters: 1800,
                startedAt: At(2025, 3, 2),
                points:
                [
                    origin,
                    LocationBuilder.At(47.02, -122.912),
                    LocationBuilder.At(47.023, -122.912),
                    LocationBuilder.At(47.023, -122.92),
                    origin,
                ]) with { Name = "East Loop" };
        ArrangeWalks(westLoop, eastLoop);
        _map.Center.Returns((Location?)null);
        await _vm.LoadAsync();

        _vm.SetGroupingCommand.Execute(HistoryGrouping.Location);

        CollectionAssert.AreEqual(
            new[] { "East Loop", "West Loop" },
            _vm.Items.OfType<HistoryGroupHeader>().Select(header => header.Title).ToArray());
    }
}
