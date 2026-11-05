using NSubstitute;
using Traxxer2.Core.Abstractions;
using Traxxer2.Core.Menu;
using Traxxer2.Core.Persistence;
using Traxxer2.Core.Tests.Fakes;
using Traxxer2.Core.Tests.TestData;
using Traxxer2.Core.Tracking;
using Traxxer2.Core.ViewModels;

namespace Traxxer2.Core.Tests.ViewModels;

[TestClass]
public class MenuViewModelTests
{
    static readonly AppMenuItem About = new("about", "About", "info", "about-route");
    static readonly AppMenuItem Settings = new("settings", "Settings", "settings", "settings-route");

    readonly INavigationService _navigation = Substitute.For<INavigationService>();
    readonly IWalkRepository _repository = Substitute.For<IWalkRepository>();
    readonly IDialogService _dialogs = Substitute.For<IDialogService>();
    readonly IWalkDetailPresenter _presenter = Substitute.For<IWalkDetailPresenter>();
    readonly IMapService _map = Substitute.For<IMapService>();
    readonly HistoryViewModel _history;
    readonly MenuViewModel _vm;

    public MenuViewModelTests()
    {
        _navigation.NavigateToAsync(Arg.Any<string>()).Returns(Task.CompletedTask);
        _repository.ListAsync(Arg.Any<CancellationToken>()).Returns(new WalkListResult(Array.Empty<WalkListEntry>(), 0));
        _presenter.CanShowWalk.Returns(true);

        _history = new HistoryViewModel(_repository, new FakeWalkSavedSource(), _dialogs, _presenter, map: _map);
        _vm = new MenuViewModel(_navigation, [About, Settings], _history);
    }

    static WalkHistoryRow RowFor(WalkSummary walk) => WalkHistoryRow.From(WalkListEntry.From(walk));

    WalkSummary ArrangeSavedWalk()
    {
        var walk = WalkBuilder.Create();
        _repository.GetAsync(walk.Id, Arg.Any<CancellationToken>()).Returns(walk);
        return walk;
    }

    void VerifyListCalls(int count) => _ = _repository.Received(count).ListAsync(Arg.Any<CancellationToken>());

    // ---------------------------------------------------------------- Construction

    [TestMethod]
    public void Constructor_StartsClosed() => Assert.IsFalse(_vm.IsOpen);

    [TestMethod]
    public void Constructor_ExposesTheSuppliedItemsInOrder()
    {
        Assert.HasCount(2, _vm.Items);
        Assert.AreSame(About, _vm.Items[0]);
        Assert.AreSame(Settings, _vm.Items[1]);
    }

    [TestMethod]
    public void Constructor_ExposesTheHistory() => Assert.AreSame(_history, _vm.History);

    [TestMethod]
    public void Constructor_NullNavigation_Throws() =>
        Assert.Throws<ArgumentNullException>(() => new MenuViewModel(null!, [About], _history));

    [TestMethod]
    public void Constructor_NullItems_Throws() =>
        Assert.Throws<ArgumentNullException>(() => new MenuViewModel(_navigation, null!, _history));

    [TestMethod]
    public void Constructor_NullHistory_Throws() =>
        Assert.Throws<ArgumentNullException>(() => new MenuViewModel(_navigation, [About], null!));

    [TestMethod]
    public void Constructor_DoesNotLoadTheHistory() => VerifyListCalls(0);

    [TestMethod]
    public void Opening_NotesTheMapCenter()
    {
        _vm.OpenCommand.Execute(null);

        _ = _map.Received(1).Center;
    }

    [TestMethod]
    public void Closing_DoesNotReadTheMapCenter()
    {
        _vm.OpenCommand.Execute(null);
        _map.ClearReceivedCalls();

        _vm.CloseCommand.Execute(null);

        _ = _map.DidNotReceive().Center;
    }

    // ---------------------------------------------------------------- Open / close

    [TestMethod]
    public void OpenCommand_OpensTheMenu()
    {
        _vm.OpenCommand.Execute(null);

        Assert.IsTrue(_vm.IsOpen);
    }

    [TestMethod]
    public void OpenCommand_WhenAlreadyOpen_StaysOpen()
    {
        _vm.OpenCommand.Execute(null);
        _vm.OpenCommand.Execute(null);

        Assert.IsTrue(_vm.IsOpen);
    }

    [TestMethod]
    public void CloseCommand_ClosesAnOpenMenu()
    {
        _vm.OpenCommand.Execute(null);

        _vm.CloseCommand.Execute(null);

        Assert.IsFalse(_vm.IsOpen);
    }

    [TestMethod]
    public void CloseCommand_WhenAlreadyClosed_StaysClosed()
    {
        _vm.CloseCommand.Execute(null);

        Assert.IsFalse(_vm.IsOpen);
    }

    [TestMethod]
    public void ToggleCommand_FlipsTheOpenState()
    {
        _vm.ToggleCommand.Execute(null);
        Assert.IsTrue(_vm.IsOpen);

        _vm.ToggleCommand.Execute(null);
        Assert.IsFalse(_vm.IsOpen);
    }

    [TestMethod]
    public void Opening_RaisesPropertyChangedForIsOpen()
    {
        var changed = new List<string?>();
        _vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        _vm.OpenCommand.Execute(null);

        CollectionAssert.Contains(changed, nameof(MenuViewModel.IsOpen));
    }

    // ---------------------------------------------------------------- History list

    [TestMethod]
    public void Opening_StartsLoadingTheHistory()
    {
        _vm.OpenCommand.Execute(null);

        VerifyListCalls(1);
        Assert.IsTrue(_history.IsLoaded);
    }

    [TestMethod]
    public void Closing_DoesNotLoadTheHistory()
    {
        _vm.CloseCommand.Execute(null);

        VerifyListCalls(0);
    }

    [TestMethod]
    public void OpeningAgain_DoesNotReloadTheHistory()
    {
        _vm.OpenCommand.Execute(null);
        _vm.CloseCommand.Execute(null);

        _vm.OpenCommand.Execute(null);

        VerifyListCalls(1);
    }

    [TestMethod]
    public void Opening_AfterAFailedLoad_TriesToLoadTheHistoryAgain()
    {
        _repository.ListAsync(Arg.Any<CancellationToken>())
            .Returns(
                Task.FromException<WalkListResult>(new IOException("disk unreadable")),
                Task.FromResult(new WalkListResult(Array.Empty<WalkListEntry>(), 0)));

        _vm.OpenCommand.Execute(null);
        Assert.IsFalse(_history.IsLoaded);
        _vm.CloseCommand.Execute(null);

        _vm.OpenCommand.Execute(null);

        VerifyListCalls(2);
        Assert.IsTrue(_history.IsLoaded);
    }

    [TestMethod]
    public async Task OpeningAWalkFromTheHistory_ClosesTheMenu()
    {
        var walk = ArrangeSavedWalk();
        _vm.OpenCommand.Execute(null);

        await _history.OpenWalkCommand.ExecuteAsync(RowFor(walk));

        Assert.IsFalse(_vm.IsOpen);
        _presenter.Received(1).ShowWalk(walk);
    }

    [TestMethod]
    public async Task OpeningAWalkFromTheHistory_WhileAWalkIsBeingRecorded_KeepsTheMenuOpen()
    {
        var walk = ArrangeSavedWalk();
        _presenter.CanShowWalk.Returns(false);
        _vm.OpenCommand.Execute(null);

        await _history.OpenWalkCommand.ExecuteAsync(RowFor(walk));

        Assert.IsTrue(_vm.IsOpen);
        _presenter.DidNotReceiveWithAnyArgs().ShowWalk(default!);
    }

    // ---------------------------------------------------------------- Selecting an entry

    [TestMethod]
    public async Task SelectCommand_NavigatesToTheItemsRoute()
    {
        await _vm.SelectCommand.ExecuteAsync(Settings);

        _ = _navigation.Received(1).NavigateToAsync("settings-route");
    }

    [TestMethod]
    public async Task SelectCommand_ClosesTheMenu()
    {
        _vm.OpenCommand.Execute(null);

        await _vm.SelectCommand.ExecuteAsync(About);

        Assert.IsFalse(_vm.IsOpen);
    }

    [TestMethod]
    public async Task SelectCommand_ClosesTheMenuBeforeNavigating()
    {
        _vm.OpenCommand.Execute(null);
        bool? wasOpenWhenNavigating = null;
        _navigation.NavigateToAsync(Arg.Any<string>()).Returns(_ =>
        {
            wasOpenWhenNavigating = _vm.IsOpen;
            return Task.CompletedTask;
        });

        await _vm.SelectCommand.ExecuteAsync(About);

        Assert.IsFalse(wasOpenWhenNavigating);
    }

    [TestMethod]
    public void SelectCommand_WhileANavigationIsInFlight_IgnoresASecondTap()
    {
        var pending = new TaskCompletionSource();
        _navigation.NavigateToAsync(Arg.Any<string>()).Returns(pending.Task);

        _vm.SelectCommand.Execute(About);
        var canExecuteWhileInFlight = _vm.SelectCommand.CanExecute(About);
        _vm.SelectCommand.Execute(About);

        Assert.IsFalse(canExecuteWhileInFlight);
        _ = _navigation.Received(1).NavigateToAsync("about-route");

        pending.SetResult();
    }

    [TestMethod]
    public async Task SelectCommand_AfterANavigationCompletes_AllowsTheNextSelection()
    {
        await _vm.SelectCommand.ExecuteAsync(About);
        await _vm.SelectCommand.ExecuteAsync(Settings);

        Received.InOrder(() =>
        {
            _ = _navigation.NavigateToAsync("about-route");
            _ = _navigation.NavigateToAsync("settings-route");
        });
    }
}
