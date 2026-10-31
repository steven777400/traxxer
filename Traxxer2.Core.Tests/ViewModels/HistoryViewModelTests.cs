using NSubstitute;
using Traxxer2.Core.Abstractions;
using Traxxer2.Core.Formatting;
using Traxxer2.Core.Messaging;
using Traxxer2.Core.Navigation;
using Traxxer2.Core.Persistence;
using Traxxer2.Core.Tests.Fakes;
using Traxxer2.Core.Tests.TestData;
using Traxxer2.Core.Tracking;
using Traxxer2.Core.ViewModels;

namespace Traxxer2.Core.Tests.ViewModels;

[TestClass]
public class HistoryViewModelTests
{
    static readonly DateTimeOffset Oldest = new(2025, 1, 1, 9, 0, 0, TimeSpan.Zero);
    static readonly DateTimeOffset Middle = new(2025, 2, 1, 9, 0, 0, TimeSpan.Zero);
    static readonly DateTimeOffset Newest = new(2025, 3, 1, 9, 0, 0, TimeSpan.Zero);

    readonly IWalkRepository _repository = Substitute.For<IWalkRepository>();
    readonly FakeWalkSavedSource _saved = new();
    readonly IDialogService _dialogs = Substitute.For<IDialogService>();
    readonly INavigationService _navigation = Substitute.For<INavigationService>();
    readonly IWalkDetailPresenter _presenter = Substitute.For<IWalkDetailPresenter>();
    readonly HistoryViewModel _vm;

    public HistoryViewModelTests()
    {
        ArrangeWalks();
        _navigation.NavigateToAsync(Arg.Any<string>()).Returns(Task.CompletedTask);
        _presenter.CanShowWalk.Returns(true);

        _vm = new HistoryViewModel(_repository, _saved, _dialogs, _navigation, _presenter);
    }

    static WalkSummary WalkAt(DateTimeOffset startedAt, Guid? id = null) =>
        WalkBuilder.Create(startedAt: startedAt, id: id);

    static WalkListResult Result(params WalkSummary[] walks) => new(walks.Select(WalkListEntry.From).ToArray(), 0);

    static Guid[] IdsOf(HistoryViewModel vm) => vm.Walks.Select(row => row.Id).ToArray();

    void ArrangeWalks(params WalkSummary[] walks) =>
        _repository.ListAsync(Arg.Any<CancellationToken>()).Returns(Result(walks));

    TaskCompletionSource<WalkListResult> ArrangePendingLoad()
    {
        var pending = new TaskCompletionSource<WalkListResult>();
        _repository.ListAsync(Arg.Any<CancellationToken>()).Returns(pending.Task);
        return pending;
    }

    void ArrangeLoadFailure() =>
        _repository.ListAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromException<WalkListResult>(new IOException("disk unreadable")));

    void VerifyListCalls(int count) => _ = _repository.Received(count).ListAsync(Arg.Any<CancellationToken>());

    void VerifyAlert(UserMessage message) =>
        _ = _dialogs.Received(1).ShowAlertAsync(message.Title, message.Body, "OK");

    void VerifyNoAlert() =>
        _ = _dialogs.DidNotReceiveWithAnyArgs().ShowAlertAsync(default!, default!, default!);

    // ---------------------------------------------------------------- Construction

    [TestMethod]
    public void Constructor_StartsEmptyAndNotLoaded()
    {
        Assert.IsEmpty(_vm.Walks);
        Assert.IsFalse(_vm.IsLoaded);
        Assert.IsFalse(_vm.IsLoading);
    }

    [TestMethod]
    public void Constructor_BeforeLoading_IsNotYetEmpty() => Assert.IsFalse(_vm.IsEmpty);

    [TestMethod]
    public void Constructor_SubscribesToSavedWalks() => Assert.IsTrue(_saved.HasSubscribers);

    [TestMethod]
    public void Constructor_NullRepository_Throws() =>
        Assert.Throws<ArgumentNullException>(() => new HistoryViewModel(null!, _saved, _dialogs, _navigation, _presenter));

    [TestMethod]
    public void Constructor_NullSavedSource_Throws() =>
        Assert.Throws<ArgumentNullException>(() => new HistoryViewModel(_repository, null!, _dialogs, _navigation, _presenter));

    [TestMethod]
    public void Constructor_NullDialogs_Throws() =>
        Assert.Throws<ArgumentNullException>(() => new HistoryViewModel(_repository, _saved, null!, _navigation, _presenter));

    [TestMethod]
    public void Constructor_NullNavigation_Throws() =>
        Assert.Throws<ArgumentNullException>(() => new HistoryViewModel(_repository, _saved, _dialogs, null!, _presenter));

    [TestMethod]
    public void Constructor_NullPresenter_Throws() =>
        Assert.Throws<ArgumentNullException>(() => new HistoryViewModel(_repository, _saved, _dialogs, _navigation, null!));

    // ---------------------------------------------------------------- Loading

    [TestMethod]
    public async Task LoadAsync_ListsWalksNewestFirst()
    {
        var oldest = WalkAt(Oldest);
        var newest = WalkAt(Newest);
        var middle = WalkAt(Middle);
        ArrangeWalks(oldest, newest, middle);

        await _vm.LoadAsync();

        CollectionAssert.AreEqual(new[] { newest.Id, middle.Id, oldest.Id }, IdsOf(_vm));
    }

    [TestMethod]
    public async Task LoadAsync_WalksStartingTogether_AreOrderedByIdSoTheListIsStable()
    {
        var low = new Guid("00000000-0000-0000-0000-000000000001");
        var high = new Guid("00000000-0000-0000-0000-000000000002");
        ArrangeWalks(WalkAt(Middle, high), WalkAt(Middle, low));

        await _vm.LoadAsync();

        CollectionAssert.AreEqual(new[] { low, high }, IdsOf(_vm));
    }

    [TestMethod]
    public async Task LoadAsync_ShowsEachWalkFormattedForDisplay()
    {
        var walk = WalkBuilder.Create(distanceMeters: 1609.344);
        ArrangeWalks(walk);

        await _vm.LoadAsync();

        Assert.HasCount(1, _vm.Walks);
        Assert.AreEqual(WalkHistoryRow.From(WalkListEntry.From(walk)), _vm.Walks[0]);
        Assert.AreEqual("00:12:34", _vm.Walks[0].DurationText);
        Assert.AreEqual(DistanceFormatter.Format(1609.344, DistanceUnit.Miles), _vm.Walks[0].DistanceText);
    }

    [TestMethod]
    public async Task LoadAsync_WithWalks_IsLoadedAndNotEmpty()
    {
        ArrangeWalks(WalkBuilder.Create());

        await _vm.LoadAsync();

        Assert.IsTrue(_vm.IsLoaded);
        Assert.IsFalse(_vm.IsEmpty);
        VerifyNoAlert();
    }

    [TestMethod]
    public async Task LoadAsync_WithNoWalks_IsLoadedAndEmpty()
    {
        await _vm.LoadAsync();

        Assert.IsTrue(_vm.IsLoaded);
        Assert.IsTrue(_vm.IsEmpty);
        VerifyNoAlert();
    }

    [TestMethod]
    public async Task LoadAsync_WhileLoading_IsLoadingUntilTheListArrives()
    {
        var pending = ArrangePendingLoad();

        var load = _vm.LoadAsync();

        Assert.IsTrue(_vm.IsLoading);
        Assert.IsFalse(_vm.IsLoaded);
        Assert.IsFalse(_vm.IsEmpty);

        pending.SetResult(Result());
        await load;

        Assert.IsFalse(_vm.IsLoading);
        Assert.IsTrue(_vm.IsLoaded);
    }

    [TestMethod]
    public async Task LoadAsync_CalledAgainAfterLoading_DoesNotReadTheRepositoryAgain()
    {
        await _vm.LoadAsync();
        await _vm.LoadAsync();

        VerifyListCalls(1);
    }

    [TestMethod]
    public async Task LoadAsync_CalledWhileALoadIsRunning_IsIgnored()
    {
        var pending = ArrangePendingLoad();

        var first = _vm.LoadAsync();
        await _vm.LoadAsync();
        pending.SetResult(Result(WalkBuilder.Create()));
        await first;

        VerifyListCalls(1);
        Assert.HasCount(1, _vm.Walks);
    }

    [TestMethod]
    public async Task LoadAsync_RepositoryThrows_ShowsTheLoadFailedAlertAndStaysUnloaded()
    {
        ArrangeLoadFailure();

        await _vm.LoadAsync();

        VerifyAlert(HistoryMessages.LoadFailed);
        Assert.IsFalse(_vm.IsLoaded);
        Assert.IsFalse(_vm.IsLoading);
        Assert.IsFalse(_vm.IsEmpty);
        Assert.IsEmpty(_vm.Walks);
    }

    [TestMethod]
    public async Task LoadAsync_AfterAFailedLoad_TriesAgain()
    {
        var walk = WalkBuilder.Create();
        _repository.ListAsync(Arg.Any<CancellationToken>()).Returns(
            Task.FromException<WalkListResult>(new IOException("disk unreadable")),
            Task.FromResult(Result(walk)));

        await _vm.LoadAsync();
        await _vm.LoadAsync();

        VerifyListCalls(2);
        Assert.IsTrue(_vm.IsLoaded);
        CollectionAssert.AreEqual(new[] { walk.Id }, IdsOf(_vm));
    }

    [TestMethod]
    public async Task LoadAsync_SomeWalksUnreadable_ShowsThemAndReportsTheCount()
    {
        var walk = WalkBuilder.Create();
        _repository.ListAsync(Arg.Any<CancellationToken>())
            .Returns(new WalkListResult([WalkListEntry.From(walk)], UnreadableCount: 2));

        await _vm.LoadAsync();

        CollectionAssert.AreEqual(new[] { walk.Id }, IdsOf(_vm));
        Assert.IsTrue(_vm.IsLoaded);
        VerifyAlert(HistoryMessages.UnreadableWalks(2));
    }

    [TestMethod]
    public async Task LoadAsync_NoWalksReadableButSomeUnreadable_IsEmptyAndReportsTheCount()
    {
        _repository.ListAsync(Arg.Any<CancellationToken>()).Returns(new WalkListResult([], UnreadableCount: 1));

        await _vm.LoadAsync();

        Assert.IsTrue(_vm.IsEmpty);
        VerifyAlert(HistoryMessages.UnreadableWalks(1));
    }

    [TestMethod]
    public async Task LoadAsync_UnreadableWalks_AreReportedOnlyOncePerRun()
    {
        _repository.ListAsync(Arg.Any<CancellationToken>()).Returns(new WalkListResult([], UnreadableCount: 3));

        await _vm.LoadAsync();
        await _vm.LoadAsync();

        _ = _dialogs.ReceivedWithAnyArgs(1).ShowAlertAsync(default!, default!, default!);
    }

    [TestMethod]
    public async Task LoadAsync_AlertIsShownOnlyAfterLoadingHasEnded()
    {
        ArrangeLoadFailure();
        bool? wasLoading = null;
        _dialogs.ShowAlertAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>()).Returns(_ =>
        {
            wasLoading = _vm.IsLoading;
            return Task.CompletedTask;
        });

        await _vm.LoadAsync();

        Assert.IsFalse(wasLoading);
    }

    [TestMethod]
    public async Task LoadAsync_AlertThrows_DoesNotEscape()
    {
        ArrangeLoadFailure();
        _dialogs.ShowAlertAsync(default!, default!, default!)
            .ReturnsForAnyArgs(Task.FromException(new InvalidOperationException("no window")));

        await _vm.LoadAsync();

        Assert.IsFalse(_vm.IsLoading);
    }

    [TestMethod]
    public async Task LoadAsync_RaisesPropertyChangedForIsEmpty()
    {
        var changed = new List<string?>();
        _vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        await _vm.LoadAsync();

        CollectionAssert.Contains(changed, nameof(HistoryViewModel.IsEmpty));
    }

    // ---------------------------------------------------------------- Live updates

    [TestMethod]
    public async Task WalkSaved_AfterLoading_IsAddedAtTheTop()
    {
        var older = WalkAt(Oldest);
        ArrangeWalks(older);
        await _vm.LoadAsync();
        var newer = WalkAt(Newest);

        _saved.Raise(newer);

        CollectionAssert.AreEqual(new[] { newer.Id, older.Id }, IdsOf(_vm));
        Assert.AreEqual(WalkHistoryRow.From(WalkListEntry.From(newer)), _vm.Walks[0]);
    }

    [TestMethod]
    public async Task WalkSaved_AfterLoading_IsInsertedAtItsDatePosition()
    {
        var oldest = WalkAt(Oldest);
        var newest = WalkAt(Newest);
        ArrangeWalks(newest, oldest);
        await _vm.LoadAsync();
        var middle = WalkAt(Middle);

        _saved.Raise(middle);

        CollectionAssert.AreEqual(new[] { newest.Id, middle.Id, oldest.Id }, IdsOf(_vm));
    }

    [TestMethod]
    public async Task WalkSaved_AfterLoading_FirstWalkEndsTheEmptyState()
    {
        await _vm.LoadAsync();
        Assert.IsTrue(_vm.IsEmpty);
        var changed = new List<string?>();
        _vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        _saved.Raise(WalkBuilder.Create());

        Assert.IsFalse(_vm.IsEmpty);
        CollectionAssert.Contains(changed, nameof(HistoryViewModel.IsEmpty));
    }

    [TestMethod]
    public async Task WalkSaved_SameWalkAgain_ReplacesItsRowInsteadOfDuplicating()
    {
        var walk = WalkAt(Middle);
        ArrangeWalks(walk);
        await _vm.LoadAsync();

        _saved.Raise(walk);

        CollectionAssert.AreEqual(new[] { walk.Id }, IdsOf(_vm));
    }

    [TestMethod]
    public async Task WalkSaved_WalkWithAnExistingIdButNewDetails_UpdatesTheRow()
    {
        var id = Guid.NewGuid();
        var original = WalkBuilder.Create(distanceMeters: 100, id: id);
        ArrangeWalks(original);
        await _vm.LoadAsync();
        var updated = WalkBuilder.Create(distanceMeters: 1609.344, id: id);

        _saved.Raise(updated);

        Assert.HasCount(1, _vm.Walks);
        Assert.AreEqual(WalkHistoryRow.From(WalkListEntry.From(updated)), _vm.Walks[0]);
    }

    [TestMethod]
    public async Task WalkSaved_BeforeLoading_IsNotShownButIsFoundWhenLoading()
    {
        var walk = WalkAt(Middle);

        _saved.Raise(walk);
        Assert.IsEmpty(_vm.Walks);

        ArrangeWalks(walk);
        await _vm.LoadAsync();

        CollectionAssert.AreEqual(new[] { walk.Id }, IdsOf(_vm));
    }

    [TestMethod]
    public async Task WalkSaved_WhileLoading_IsMergedWhenTheLoadEnds()
    {
        var pending = ArrangePendingLoad();
        var older = WalkAt(Oldest);
        var newer = WalkAt(Newest);

        var load = _vm.LoadAsync();
        _saved.Raise(newer);
        Assert.IsEmpty(_vm.Walks);

        pending.SetResult(Result(older));
        await load;

        CollectionAssert.AreEqual(new[] { newer.Id, older.Id }, IdsOf(_vm));
    }

    [TestMethod]
    public async Task WalkSaved_WhileLoadingAndAlreadyInTheResult_IsListedOnce()
    {
        var pending = ArrangePendingLoad();
        var walk = WalkAt(Middle);

        var load = _vm.LoadAsync();
        _saved.Raise(walk);
        pending.SetResult(Result(walk));
        await load;

        CollectionAssert.AreEqual(new[] { walk.Id }, IdsOf(_vm));
    }

    [TestMethod]
    public async Task WalkSaved_WhileALoadFails_IsFoundByTheRetry()
    {
        var walk = WalkAt(Middle);
        var failing = new TaskCompletionSource<WalkListResult>();
        _repository.ListAsync(Arg.Any<CancellationToken>()).Returns(failing.Task, Task.FromResult(Result(walk)));

        var load = _vm.LoadAsync();
        _saved.Raise(walk);
        failing.SetException(new IOException("disk unreadable"));
        await load;

        Assert.IsEmpty(_vm.Walks);

        await _vm.LoadAsync();

        CollectionAssert.AreEqual(new[] { walk.Id }, IdsOf(_vm));
    }

    [TestMethod]
    public async Task Dispose_StopsListeningToSavedWalks()
    {
        await _vm.LoadAsync();

        _vm.Dispose();
        _saved.Raise(WalkBuilder.Create());

        Assert.IsFalse(_saved.HasSubscribers);
        Assert.IsEmpty(_vm.Walks);
    }

    [TestMethod]
    public void Dispose_CalledTwice_DoesNotThrow()
    {
        _vm.Dispose();
        _vm.Dispose();
    }

    // ---------------------------------------------------------------- Opening a walk

    static WalkHistoryRow RowFor(WalkSummary walk) => WalkHistoryRow.From(WalkListEntry.From(walk));

    void ArrangeSavedWalk(WalkSummary walk) =>
        _repository.GetAsync(walk.Id, Arg.Any<CancellationToken>()).Returns(walk);

    [TestMethod]
    public async Task OpenWalkCommand_LoadsTheWalkGoesBackAndShowsItOnTheMainPage()
    {
        var walk = WalkBuilder.Create();
        ArrangeSavedWalk(walk);

        await _vm.OpenWalkCommand.ExecuteAsync(RowFor(walk));

        Received.InOrder(() =>
        {
            _navigation.NavigateToAsync(AppRoutes.Back);
            _presenter.ShowWalk(walk);
        });
        VerifyNoAlert();
    }

    [TestMethod]
    public async Task OpenWalkCommand_AsksForTheTappedWalk()
    {
        var walk = WalkBuilder.Create();
        ArrangeSavedWalk(walk);

        await _vm.OpenWalkCommand.ExecuteAsync(RowFor(walk));

        _ = _repository.Received(1).GetAsync(walk.Id, Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public async Task OpenWalkCommand_WhileAWalkIsBeingRecorded_AlertsAndDoesNothingElse()
    {
        var walk = WalkBuilder.Create();
        ArrangeSavedWalk(walk);
        _presenter.CanShowWalk.Returns(false);

        await _vm.OpenWalkCommand.ExecuteAsync(RowFor(walk));

        VerifyAlert(HistoryMessages.WalkInProgress);
        _ = _repository.DidNotReceiveWithAnyArgs().GetAsync(default, default);
        _ = _navigation.DidNotReceiveWithAnyArgs().NavigateToAsync(default!);
        _presenter.DidNotReceiveWithAnyArgs().ShowWalk(default!);
    }

    [TestMethod]
    public async Task OpenWalkCommand_WalkIsGone_AlertsAndStaysOnHistory()
    {
        var walk = WalkBuilder.Create();
        _repository.GetAsync(walk.Id, Arg.Any<CancellationToken>()).Returns((WalkSummary?)null);

        await _vm.OpenWalkCommand.ExecuteAsync(RowFor(walk));

        VerifyAlert(HistoryMessages.WalkUnavailable);
        _ = _navigation.DidNotReceiveWithAnyArgs().NavigateToAsync(default!);
        _presenter.DidNotReceiveWithAnyArgs().ShowWalk(default!);
    }

    [TestMethod]
    public async Task OpenWalkCommand_LoadingFails_AlertsAndStaysOnHistory()
    {
        var walk = WalkBuilder.Create();
        _repository.GetAsync(walk.Id, Arg.Any<CancellationToken>())
            .Returns(Task.FromException<WalkSummary?>(new IOException("disk unreadable")));

        await _vm.OpenWalkCommand.ExecuteAsync(RowFor(walk));

        VerifyAlert(HistoryMessages.WalkUnavailable);
        _ = _navigation.DidNotReceiveWithAnyArgs().NavigateToAsync(default!);
        _presenter.DidNotReceiveWithAnyArgs().ShowWalk(default!);
    }

    [TestMethod]
    public async Task OpenWalkCommand_TheAlertFails_DoesNotThrowAndAllowsTheNextTap()
    {
        var walk = WalkBuilder.Create();
        ArrangeSavedWalk(walk);
        _presenter.CanShowWalk.Returns(false);
        _dialogs.ShowAlertAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
            .Returns(Task.FromException(new InvalidOperationException("no page")));

        await _vm.OpenWalkCommand.ExecuteAsync(RowFor(walk));

        _presenter.CanShowWalk.Returns(true);
        await _vm.OpenWalkCommand.ExecuteAsync(RowFor(walk));

        _presenter.Received(1).ShowWalk(walk);
    }

    [TestMethod]
    public async Task OpenWalkCommand_NullRow_Throws() =>
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => _vm.OpenWalkCommand.ExecuteAsync(null));

    [TestMethod]
    public void OpenWalkCommand_WhileANavigationIsInFlight_IgnoresASecondTap()
    {
        var pending = new TaskCompletionSource();
        _navigation.NavigateToAsync(Arg.Any<string>()).Returns(pending.Task);
        var walk = WalkBuilder.Create();
        ArrangeSavedWalk(walk);
        var row = RowFor(walk);

        _vm.OpenWalkCommand.Execute(row);
        _vm.OpenWalkCommand.Execute(row);

        _ = _navigation.Received(1).NavigateToAsync(Arg.Any<string>());
        _presenter.DidNotReceiveWithAnyArgs().ShowWalk(default!);

        pending.SetResult();
    }

    [TestMethod]
    public async Task OpenWalkCommand_AfterANavigationCompletes_AllowsTheNextTap()
    {
        var walk = WalkBuilder.Create();
        ArrangeSavedWalk(walk);
        var row = RowFor(walk);

        await _vm.OpenWalkCommand.ExecuteAsync(row);
        await _vm.OpenWalkCommand.ExecuteAsync(row);

        _ = _navigation.Received(2).NavigateToAsync(AppRoutes.Back);
        _presenter.Received(2).ShowWalk(walk);
    }

    [TestMethod]
    public async Task OpenWalkCommand_NavigationFails_DoesNotShowTheWalkAndAllowsTheNextTap()
    {
        var walk = WalkBuilder.Create();
        ArrangeSavedWalk(walk);
        var row = RowFor(walk);
        _navigation.NavigateToAsync(Arg.Any<string>()).Returns(
            Task.FromException(new InvalidOperationException("no shell")),
            Task.CompletedTask);

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => _vm.OpenWalkCommand.ExecuteAsync(row));
        _presenter.DidNotReceiveWithAnyArgs().ShowWalk(default!);

        await _vm.OpenWalkCommand.ExecuteAsync(row);

        _ = _navigation.Received(2).NavigateToAsync(Arg.Any<string>());
        _presenter.Received(1).ShowWalk(walk);
    }
}
