using Microsoft.Maui.Networking;
using NSubstitute;
using Traxxer2.Core.Naming;
using Traxxer2.Core.Persistence;
using Traxxer2.Core.Tests.Fakes;
using Traxxer2.Core.Tests.TestData;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Tests.Naming;

[TestClass]
public class WalkNamingServiceTests
{
    readonly IWalkRepository _repository = Substitute.For<IWalkRepository>();
    readonly FakeWalkSavedSource _saved = new();
    readonly IWalkNamer _namer = Substitute.For<IWalkNamer>();
    readonly IConnectivity _connectivity = Substitute.For<IConnectivity>();
    readonly WalkNamingService _service;

    public WalkNamingServiceTests()
    {
        _connectivity.NetworkAccess.Returns(NetworkAccess.Internet);
        _service = new WalkNamingService(_repository, _saved, _namer, _connectivity);
    }

    static WalkSummary Pending() =>
        WalkBuilder.Create() with { Name = "Morning walk", NameIsAutomatic = true, NamePending = true };

    void ArrangeStored(WalkSummary walk) =>
        _repository.GetAsync(walk.Id, Arg.Any<CancellationToken>()).Returns(walk);

    void ArrangeSuggestion(string? name) =>
        _namer.SuggestNameAsync(Arg.Any<WalkSummary>(), Arg.Any<CancellationToken>()).Returns(name);

    [TestMethod]
    public async Task RenameAsync_SavesTrimmedManualNameAndAnnouncesIt()
    {
        var walk = Pending();
        ArrangeStored(walk);
        WalkSummary? named = null;
        _service.WalkNamed += (_, value) => named = value;

        Assert.IsTrue(await _service.RenameAsync(walk.Id, "  My favorite loop  "));

        _ = _repository.Received(1).SaveAsync(
            Arg.Is<WalkSummary>(saved =>
                saved.Name == "My favorite loop" &&
                !saved.NameIsAutomatic &&
                !saved.NamePending),
            Arg.Any<CancellationToken>());
        Assert.IsNotNull(named);
        Assert.AreEqual("My favorite loop", named.Name);
    }

    [TestMethod]
    public async Task RenameAsync_SaveFails_ReturnsFalseWithoutAnnouncing()
    {
        var walk = Pending();
        ArrangeStored(walk);
        _repository.SaveAsync(Arg.Any<WalkSummary>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new IOException("disk full")));
        var named = 0;
        _service.WalkNamed += (_, _) => named++;

        Assert.IsFalse(await _service.RenameAsync(walk.Id, "My walk"));
        Assert.AreEqual(0, named);
    }

    [TestMethod]
    public async Task NameAsync_PendingWalkInCustomNamedLocation_ReusesThatNameWhileOffline()
    {
        _connectivity.NetworkAccess.Returns(NetworkAccess.None);
        var pending = Pending();
        var custom = WalkBuilder.Create(startedAt: pending.StartedAt.AddDays(-1)) with
        {
            Name = "My neighborhood loop",
            NameIsAutomatic = false,
            NamePending = false,
        };
        ArrangeStored(pending);
        _repository.ListAsync(Arg.Any<CancellationToken>()).Returns(new WalkListResult(
            [WalkListEntry.From(custom), WalkListEntry.From(pending)], 0));

        Assert.IsTrue(await _service.NameAsync(pending.Id));

        _ = _repository.Received(1).SaveAsync(
            Arg.Is<WalkSummary>(walk =>
                walk.Id == pending.Id &&
                walk.Name == custom.Name &&
                walk.NameIsAutomatic &&
                !walk.NamePending),
            Arg.Any<CancellationToken>());
        _ = _namer.DidNotReceiveWithAnyArgs().SuggestNameAsync(default!, default);
    }

    [TestMethod]
    public async Task NameAsync_CustomNamedWalkWithDissimilarDistance_DoesNotSupplyName()
    {
        _connectivity.NetworkAccess.Returns(NetworkAccess.None);
        var pending = Pending();
        var custom = WalkBuilder.Create(
                distanceMeters: pending.DistanceMeters * 2,
                startedAt: pending.StartedAt.AddDays(-1)) with
        {
            Name = "Long route",
            NameIsAutomatic = false,
            NamePending = false,
        };
        ArrangeStored(pending);
        _repository.ListAsync(Arg.Any<CancellationToken>()).Returns(new WalkListResult(
            [WalkListEntry.From(custom), WalkListEntry.From(pending)], 0));

        Assert.IsFalse(await _service.NameAsync(pending.Id));

        _ = _repository.DidNotReceiveWithAnyArgs().SaveAsync(default!, default);
    }

    [TestMethod]
    public async Task NameAsync_SkipsNearbyCustomNameWithDissimilarDistance_AndUsesNextSimilarOne()
    {
        _connectivity.NetworkAccess.Returns(NetworkAccess.None);
        var pending = Pending();
        var newestButLong = WalkBuilder.Create(
                distanceMeters: pending.DistanceMeters * 2,
                startedAt: pending.StartedAt.AddDays(-1)) with
        {
            Name = "Long route",
            NameIsAutomatic = false,
            NamePending = false,
        };
        var similar = WalkBuilder.Create(
                distanceMeters: pending.DistanceMeters * 1.2,
                startedAt: pending.StartedAt.AddDays(-2)) with
        {
            Name = "Short loop",
            NameIsAutomatic = false,
            NamePending = false,
        };
        ArrangeStored(pending);
        _repository.ListAsync(Arg.Any<CancellationToken>()).Returns(new WalkListResult(
            [WalkListEntry.From(newestButLong), WalkListEntry.From(similar), WalkListEntry.From(pending)], 0));

        Assert.IsTrue(await _service.NameAsync(pending.Id));

        _ = _repository.Received(1).SaveAsync(
            Arg.Is<WalkSummary>(walk => walk.Name == "Short loop"),
            Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public async Task NameAsync_PendingWalk_IgnoresAutomaticNamesFromMatchingLocations()
    {
        _connectivity.NetworkAccess.Returns(NetworkAccess.None);
        var pending = Pending();
        var automatic = WalkBuilder.Create(startedAt: pending.StartedAt.AddDays(-1)) with
        {
            Name = "Automatic park name",
            NameIsAutomatic = true,
            NamePending = false,
        };
        ArrangeStored(pending);
        _repository.ListAsync(Arg.Any<CancellationToken>()).Returns(new WalkListResult(
            [WalkListEntry.From(automatic), WalkListEntry.From(pending)], 0));

        Assert.IsFalse(await _service.NameAsync(pending.Id));

        _ = _repository.DidNotReceiveWithAnyArgs().SaveAsync(default!, default);
    }

    [TestMethod]
    public async Task NameAsync_PendingWalk_IsSavedWithTheSuggestedName()
    {
        var walk = Pending();
        ArrangeStored(walk);
        ArrangeSuggestion("Lakeside Park Loop");
        var named = new List<WalkSummary>();
        _service.WalkNamed += (_, w) => named.Add(w);

        Assert.IsTrue(await _service.NameAsync(walk.Id));

        _ = _repository.Received(1).SaveAsync(
            Arg.Is<WalkSummary>(w => w.Id == walk.Id && w.Name == "Lakeside Park Loop" && !w.NamePending && w.NameIsAutomatic),
            Arg.Any<CancellationToken>());
        Assert.AreEqual("Lakeside Park Loop", named.Single().Name);
    }

    [TestMethod]
    public async Task NameAsync_UserRenamedWhileLookingUp_KeepsTheUsersName()
    {
        var walk = Pending();
        _repository.GetAsync(walk.Id, Arg.Any<CancellationToken>())
            .Returns(walk, walk with { Name = "My walk", NameIsAutomatic = false, NamePending = false });
        ArrangeSuggestion("Lakeside Park Loop");

        Assert.IsFalse(await _service.NameAsync(walk.Id));

        _ = _repository.DidNotReceiveWithAnyArgs().SaveAsync(default!, default);
    }

    [TestMethod]
    public async Task NameAsync_NoSuggestion_LeavesTheWalkPending()
    {
        var walk = Pending();
        ArrangeStored(walk);
        ArrangeSuggestion(null);

        Assert.IsFalse(await _service.NameAsync(walk.Id));

        _ = _repository.DidNotReceiveWithAnyArgs().SaveAsync(default!, default);
    }

    [TestMethod]
    public async Task NameAsync_WalkAlreadyNamed_IsNotLookedUp()
    {
        var walk = WalkBuilder.Create() with { Name = "Done", NameIsAutomatic = true };
        ArrangeStored(walk);

        Assert.IsFalse(await _service.NameAsync(walk.Id));

        _ = _namer.DidNotReceiveWithAnyArgs().SuggestNameAsync(default!, default);
    }

    [TestMethod]
    public async Task RetryPendingAsync_Offline_CanStillReuseCustomNames()
    {
        _connectivity.NetworkAccess.Returns(NetworkAccess.None);
        _repository.ListAsync(Arg.Any<CancellationToken>()).Returns(new WalkListResult([], 0));

        await _service.RetryPendingAsync();

        _ = _repository.Received(1).ListAsync(Arg.Any<CancellationToken>());
        _ = _namer.DidNotReceiveWithAnyArgs().SuggestNameAsync(default!, default);
    }

    [TestMethod]
    public async Task RetryPendingAsync_NamesOnlyPendingWalks()
    {
        var pending = Pending();
        var done = WalkBuilder.Create() with { Name = "Done" };
        _repository.ListAsync(Arg.Any<CancellationToken>()).Returns(new WalkListResult(
            [WalkListEntry.From(pending), WalkListEntry.From(done)], 0));
        ArrangeStored(pending);
        ArrangeSuggestion("Lakeside Park Loop");

        await _service.RetryPendingAsync();

        _ = _repository.Received(1).SaveAsync(Arg.Is<WalkSummary>(w => w.Id == pending.Id), Arg.Any<CancellationToken>());
        _ = _repository.DidNotReceive().GetAsync(done.Id, Arg.Any<CancellationToken>());
    }

    [TestMethod]
    public void Dispose_StopsListening()
    {
        _service.Dispose();

        Assert.IsFalse(_saved.HasSubscribers);
    }
}
