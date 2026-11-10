using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Traxxer2.Core.Abstractions;
using Traxxer2.Core.Formatting;
using Traxxer2.Core.Persistence;
using Traxxer2.Core.Tests.Fakes;
using Traxxer2.Core.Tests.TestData;
using Traxxer2.Core.Tracking;
using Traxxer2.Core.ViewModels;

namespace Traxxer2.Core.Tests.ViewModels;

[TestClass]
public class HistoryViewModelCalendarTests
{
    readonly IWalkRepository _repository = Substitute.For<IWalkRepository>();
    readonly FakeWalkSavedSource _saved = new();
    readonly IDialogService _dialogs = Substitute.For<IDialogService>();
    readonly IWalkDetailPresenter _presenter = Substitute.For<IWalkDetailPresenter>();
    readonly FakeTimeProvider _time = new(new DateTimeOffset(2025, 3, 20, 12, 0, 0, TimeSpan.Zero));
    readonly HistoryViewModel _vm;

    public HistoryViewModelCalendarTests()
    {
        _time.SetLocalTimeZone(TimeZoneInfo.Utc);
        ArrangeWalks();
        _vm = new HistoryViewModel(_repository, _saved, _dialogs, _presenter, timeProvider: _time);
    }

    static WalkSummary Walk(int year, int month, int day, double meters = 1000) =>
        WalkBuilder.Create(distanceMeters: meters, startedAt: new DateTimeOffset(year, month, day, 9, 0, 0, TimeSpan.Zero));

    void ArrangeWalks(params WalkSummary[] walks) =>
        _repository.ListAsync(Arg.Any<CancellationToken>())
            .Returns(new WalkListResult(walks.Select(WalkListEntry.From).ToArray(), 0));

    CalendarDayCell Cell(int year, int month, int day) =>
        _vm.Calendar.Days.Single(cell => cell.Date == new DateOnly(year, month, day));

    [TestMethod]
    public async Task ShowCurrentMonth_ShowsTodaysMonthWithWalkTotals()
    {
        ArrangeWalks(Walk(2025, 3, 5));
        await _vm.LoadAsync();

        _vm.Calendar.ShowCurrentMonth();

        Assert.AreEqual(2025, _vm.Calendar.SelectedYear);
        Assert.AreEqual(3, _vm.Calendar.Month);
        Assert.AreEqual(1000, Cell(2025, 3, 5).TotalMeters);
        Assert.IsTrue(Cell(2025, 3, 20).IsToday);
    }

    [TestMethod]
    public void PreviousAndNext_CrossYearBoundaries()
    {
        _vm.Calendar.ShowMonth(2025, 1);

        _vm.Calendar.PreviousMonthCommand.Execute(null);
        Assert.AreEqual((2024, 12), (_vm.Calendar.SelectedYear, _vm.Calendar.Month));

        _vm.Calendar.NextMonthCommand.Execute(null);
        _vm.Calendar.NextMonthCommand.Execute(null);
        Assert.AreEqual((2025, 2), (_vm.Calendar.SelectedYear, _vm.Calendar.Month));
    }

    [TestMethod]
    public async Task PickingMonthAndYear_RebuildsDays()
    {
        ArrangeWalks(Walk(2023, 7, 4, 2000));
        await _vm.LoadAsync();
        _vm.Calendar.ShowCurrentMonth();

        CollectionAssert.AreEqual(new[] { 2025, 2023 }, _vm.Calendar.Years.ToArray());

        _vm.Calendar.SelectedYear = 2023;
        _vm.Calendar.SelectedMonthIndex = 6;

        Assert.AreEqual(2000, Cell(2023, 7, 4).TotalMeters);
    }

    [TestMethod]
    public void ClearedPickerSelection_KeepsShownMonth()
    {
        _vm.Calendar.ShowCurrentMonth();

        _vm.Calendar.SelectedMonthIndex = -1;
        _vm.Calendar.SelectedYear = 0;

        Assert.AreEqual((2025, 3), (_vm.Calendar.SelectedYear, _vm.Calendar.Month));
    }

    [TestMethod]
    public async Task OpenDay_ShowsDateListWithOnlyThatDayExpanded()
    {
        var target = Walk(2024, 6, 10);
        var newest = Walk(2025, 3, 5);
        ArrangeWalks(Walk(2024, 6, 12), target, newest);
        await _vm.LoadAsync();
        _vm.Calendar.ShowMonth(2024, 6);

        HistoryGroupHeader? scrolledTo = null;
        _vm.ScrollToRequested += (_, header) => scrolledTo = header;

        _vm.OpenDayCommand.Execute(Cell(2024, 6, 10));

        Assert.IsTrue(_vm.IsDateGrouping);
        var headers = _vm.Items.OfType<HistoryGroupHeader>().ToDictionary(header => header.Key, header => header.IsExpanded);
        Assert.IsFalse(headers["2025"]);
        Assert.IsTrue(headers["2024"]);
        Assert.IsTrue(headers["2024-06"]);
        Assert.IsTrue(headers["2024-06-10"]);
        Assert.IsFalse(headers["2024-06-12"]);
        Assert.AreEqual("2024-06-10", scrolledTo?.Key);
        Assert.IsTrue(_vm.Items.OfType<HistoryWalkItem>().Single().Row.Id == target.Id);
    }

    [TestMethod]
    public async Task OpenDay_WithoutWalks_DoesNothing()
    {
        await _vm.LoadAsync();
        _vm.SetGroupingCommand.Execute(HistoryGrouping.Location);
        _vm.Calendar.ShowCurrentMonth();

        var scrolled = false;
        _vm.ScrollToRequested += (_, _) => scrolled = true;

        _vm.OpenDayCommand.Execute(Cell(2025, 3, 1));

        Assert.IsTrue(_vm.IsLocationGrouping);
        Assert.IsFalse(scrolled);
    }

    [TestMethod]
    public async Task SavedWalk_UpdatesCalendarTotals()
    {
        await _vm.LoadAsync();
        _vm.Calendar.ShowCurrentMonth();

        _saved.Raise(Walk(2025, 3, 18, 1500));

        Assert.AreEqual(1500, Cell(2025, 3, 18).TotalMeters);
    }

    static string Distance(double meters) =>
        DistanceFormatter.Format(meters, TrackingStatusFormatter.DisplayUnit);

    [TestMethod]
    public async Task Summary_CurrentMonth_AveragesOverDaysSoFarIncludingToday()
    {
        ArrangeWalks(Walk(2025, 3, 5, 1000), Walk(2025, 3, 20, 3000));
        await _vm.LoadAsync();

        _vm.Calendar.ShowCurrentMonth();

        // Today is the 20th, so the 4000 m total is spread over 20 days.
        Assert.IsTrue(_vm.Calendar.HasSummary);
        Assert.AreEqual(Distance(4000), _vm.Calendar.TotalDistanceText);
        Assert.AreEqual(Distance(200), _vm.Calendar.AverageDistanceText);
    }

    [TestMethod]
    public async Task Summary_PastMonth_AveragesOverWholeMonth()
    {
        ArrangeWalks(Walk(2025, 2, 10, 2800), Walk(2025, 3, 5, 5000));
        await _vm.LoadAsync();

        _vm.Calendar.ShowMonth(2025, 2);

        Assert.IsTrue(_vm.Calendar.HasSummary);
        Assert.AreEqual(Distance(2800), _vm.Calendar.TotalDistanceText);
        Assert.AreEqual(Distance(100), _vm.Calendar.AverageDistanceText);
    }

    [TestMethod]
    public async Task Summary_LeapFebruary_AveragesOver29Days()
    {
        ArrangeWalks(Walk(2024, 2, 10, 2900));
        await _vm.LoadAsync();

        _vm.Calendar.ShowMonth(2024, 2);

        Assert.AreEqual(Distance(100), _vm.Calendar.AverageDistanceText);
    }

    [TestMethod]
    public async Task Summary_MonthWithoutWalks_ShowsZero()
    {
        await _vm.LoadAsync();

        _vm.Calendar.ShowCurrentMonth();

        Assert.IsTrue(_vm.Calendar.HasSummary);
        Assert.AreEqual(Distance(0), _vm.Calendar.TotalDistanceText);
        Assert.AreEqual(Distance(0), _vm.Calendar.AverageDistanceText);
    }

    [TestMethod]
    public async Task Summary_FutureMonth_IsHidden_AndReturnsWhenShowingCurrentMonth()
    {
        await _vm.LoadAsync();

        _vm.Calendar.ShowMonth(2025, 4);
        Assert.IsFalse(_vm.Calendar.HasSummary);

        _vm.Calendar.ShowMonth(2026, 1);
        Assert.IsFalse(_vm.Calendar.HasSummary);

        _vm.Calendar.ShowCurrentMonth();
        Assert.IsTrue(_vm.Calendar.HasSummary);
    }

    [TestMethod]
    public async Task SavedWalk_UpdatesSummary()
    {
        await _vm.LoadAsync();
        _vm.Calendar.ShowCurrentMonth();

        _saved.Raise(Walk(2025, 3, 18, 4000));

        Assert.AreEqual(Distance(4000), _vm.Calendar.TotalDistanceText);
        Assert.AreEqual(Distance(200), _vm.Calendar.AverageDistanceText);
    }
}
