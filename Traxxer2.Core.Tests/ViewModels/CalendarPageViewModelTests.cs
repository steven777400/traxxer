using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Traxxer2.Core.Abstractions;
using Traxxer2.Core.Menu;
using Traxxer2.Core.Navigation;
using Traxxer2.Core.Persistence;
using Traxxer2.Core.Tests.Fakes;
using Traxxer2.Core.Tests.TestData;
using Traxxer2.Core.Tracking;
using Traxxer2.Core.ViewModels;

namespace Traxxer2.Core.Tests.ViewModels;

[TestClass]
public class CalendarPageViewModelTests
{
    readonly INavigationService _navigation = Substitute.For<INavigationService>();
    readonly IWalkRepository _repository = Substitute.For<IWalkRepository>();
    readonly IDialogService _dialogs = Substitute.For<IDialogService>();
    readonly IWalkDetailPresenter _presenter = Substitute.For<IWalkDetailPresenter>();
    readonly FakeTimeProvider _time = new(new DateTimeOffset(2025, 3, 20, 12, 0, 0, TimeSpan.Zero));
    readonly HistoryViewModel _history;
    readonly MenuViewModel _menu;
    readonly CalendarPageViewModel _vm;

    public CalendarPageViewModelTests()
    {
        _time.SetLocalTimeZone(TimeZoneInfo.Utc);
        _navigation.NavigateToAsync(Arg.Any<string>()).Returns(Task.CompletedTask);
        ArrangeWalks();

        _history = new HistoryViewModel(_repository, new FakeWalkSavedSource(), _dialogs, _presenter, timeProvider: _time);
        _menu = new MenuViewModel(_navigation, [], _history);
        _vm = new CalendarPageViewModel(_navigation, _history, _menu);
    }

    static WalkSummary Walk(int year, int month, int day, double meters = 1000) =>
        WalkBuilder.Create(distanceMeters: meters, startedAt: new DateTimeOffset(year, month, day, 9, 0, 0, TimeSpan.Zero));

    void ArrangeWalks(params WalkSummary[] walks) =>
        _repository.ListAsync(Arg.Any<CancellationToken>())
            .Returns(new WalkListResult(walks.Select(WalkListEntry.From).ToArray(), 0));

    CalendarDayCell Cell(int year, int month, int day) =>
        _vm.Calendar.Days.Single(cell => cell.Date == new DateOnly(year, month, day));

    // ---------------------------------------------------------------- Construction

    [TestMethod]
    public void Constructor_NullNavigation_Throws() =>
        Assert.Throws<ArgumentNullException>(() => new CalendarPageViewModel(null!, _history, _menu));

    [TestMethod]
    public void Constructor_NullHistory_Throws() =>
        Assert.Throws<ArgumentNullException>(() => new CalendarPageViewModel(_navigation, null!, _menu));

    [TestMethod]
    public void Constructor_NullMenu_Throws() =>
        Assert.Throws<ArgumentNullException>(() => new CalendarPageViewModel(_navigation, _history, null!));

    [TestMethod]
    public void Constructor_ExposesTheHistoryAndItsCalendar()
    {
        Assert.AreSame(_history, _vm.History);
        Assert.AreSame(_history.Calendar, _vm.Calendar);
    }

    // ---------------------------------------------------------------- Initialize

    [TestMethod]
    public async Task InitializeAsync_ShowsTheCurrentMonthAndLoadsTheWalks()
    {
        ArrangeWalks(Walk(2025, 3, 5));
        _vm.Calendar.ShowMonth(2020, 1);

        await _vm.InitializeAsync();

        Assert.AreEqual((2025, 3), (_vm.Calendar.SelectedYear, _vm.Calendar.Month));
        Assert.AreEqual(1000, Cell(2025, 3, 5).TotalMeters);
    }

    // ---------------------------------------------------------------- Close

    [TestMethod]
    public void CloseCommand_NavigatesBack()
    {
        _vm.CloseCommand.Execute(null);

        _ = _navigation.Received(1).NavigateToAsync(AppRoutes.Back);
    }

    // ---------------------------------------------------------------- Open a day

    [TestMethod]
    public async Task OpenDayCommand_FocusesTheDayGoesBackThenOpensTheMenu()
    {
        var walk = Walk(2025, 3, 5);
        ArrangeWalks(walk);
        await _history.LoadAsync();
        _vm.Calendar.ShowCurrentMonth();

        var navigation = new TaskCompletionSource();
        _navigation.NavigateToAsync(AppRoutes.Back).Returns(navigation.Task);

        var opening = _vm.OpenDayCommand.ExecuteAsync(Cell(2025, 3, 5));

        Assert.IsTrue(_history.IsDateGrouping);
        Assert.AreEqual(walk.Id, _history.Items.OfType<HistoryWalkItem>().Single().Row.Id);
        Assert.IsFalse(_menu.IsOpen, "The menu must wait until the main page is showing again.");

        navigation.SetResult();
        await opening;

        Assert.IsTrue(_menu.IsOpen);
        _ = _navigation.Received(1).NavigateToAsync(AppRoutes.Back);
    }

    [TestMethod]
    public async Task OpenDayCommand_DayWithoutWalks_DoesNothing()
    {
        await _history.LoadAsync();
        _vm.Calendar.ShowCurrentMonth();

        await _vm.OpenDayCommand.ExecuteAsync(Cell(2025, 3, 1));

        Assert.IsFalse(_menu.IsOpen);
        _ = _navigation.DidNotReceive().NavigateToAsync(Arg.Any<string>());
    }

    [TestMethod]
    public async Task OpenDayCommand_WhileAlreadyHandlingATap_IsIgnored()
    {
        ArrangeWalks(Walk(2025, 3, 5));
        await _history.LoadAsync();
        _vm.Calendar.ShowCurrentMonth();

        var navigation = new TaskCompletionSource();
        _navigation.NavigateToAsync(AppRoutes.Back).Returns(navigation.Task);

        var first = _vm.OpenDayCommand.ExecuteAsync(Cell(2025, 3, 5));
        await _vm.OpenDayCommand.ExecuteAsync(Cell(2025, 3, 5));

        navigation.SetResult();
        await first;

        _ = _navigation.Received(1).NavigateToAsync(AppRoutes.Back);
    }

    [TestMethod]
    public async Task OpenDayCommand_AfterANavigationFailure_CanBeUsedAgain()
    {
        ArrangeWalks(Walk(2025, 3, 5));
        await _history.LoadAsync();
        _vm.Calendar.ShowCurrentMonth();

        _navigation.NavigateToAsync(AppRoutes.Back)
            .Returns(Task.FromException(new InvalidOperationException("navigation failed")), Task.CompletedTask);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _vm.OpenDayCommand.ExecuteAsync(Cell(2025, 3, 5)));
        await _vm.OpenDayCommand.ExecuteAsync(Cell(2025, 3, 5));

        Assert.IsTrue(_menu.IsOpen);
    }
}
