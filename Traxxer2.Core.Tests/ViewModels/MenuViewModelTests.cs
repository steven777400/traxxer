using NSubstitute;
using Traxxer2.Core.Abstractions;
using Traxxer2.Core.Menu;
using Traxxer2.Core.ViewModels;

namespace Traxxer2.Core.Tests.ViewModels;

[TestClass]
public class MenuViewModelTests
{
    static readonly AppMenuItem History = new("history", "History", "history", "history-route");
    static readonly AppMenuItem Settings = new("settings", "Settings", "settings", "settings-route");

    readonly INavigationService _navigation = Substitute.For<INavigationService>();
    readonly MenuViewModel _vm;

    public MenuViewModelTests()
    {
        _navigation.NavigateToAsync(Arg.Any<string>()).Returns(Task.CompletedTask);
        _vm = new MenuViewModel(_navigation, [History, Settings]);
    }

    // ---------------------------------------------------------------- Construction

    [TestMethod]
    public void Constructor_StartsClosed() => Assert.IsFalse(_vm.IsOpen);

    [TestMethod]
    public void Constructor_ExposesTheSuppliedItemsInOrder()
    {
        Assert.HasCount(2, _vm.Items);
        Assert.AreSame(History, _vm.Items[0]);
        Assert.AreSame(Settings, _vm.Items[1]);
    }

    [TestMethod]
    public void Constructor_NullNavigation_Throws() =>
        Assert.Throws<ArgumentNullException>(() => new MenuViewModel(null!, [History]));

    [TestMethod]
    public void Constructor_NullItems_Throws() =>
        Assert.Throws<ArgumentNullException>(() => new MenuViewModel(_navigation, null!));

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

        await _vm.SelectCommand.ExecuteAsync(History);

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

        await _vm.SelectCommand.ExecuteAsync(History);

        Assert.IsFalse(wasOpenWhenNavigating);
    }

    [TestMethod]
    public void SelectCommand_WhileANavigationIsInFlight_IgnoresASecondTap()
    {
        var pending = new TaskCompletionSource();
        _navigation.NavigateToAsync(Arg.Any<string>()).Returns(pending.Task);

        _vm.SelectCommand.Execute(History);
        var canExecuteWhileInFlight = _vm.SelectCommand.CanExecute(History);
        _vm.SelectCommand.Execute(History);

        Assert.IsFalse(canExecuteWhileInFlight);
        _ = _navigation.Received(1).NavigateToAsync("history-route");

        pending.SetResult();
    }

    [TestMethod]
    public async Task SelectCommand_AfterANavigationCompletes_AllowsTheNextSelection()
    {
        await _vm.SelectCommand.ExecuteAsync(History);
        await _vm.SelectCommand.ExecuteAsync(Settings);

        Received.InOrder(() =>
        {
            _ = _navigation.NavigateToAsync("history-route");
            _ = _navigation.NavigateToAsync("settings-route");
        });
    }
}
