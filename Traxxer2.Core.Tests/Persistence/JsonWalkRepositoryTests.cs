using System.Text.Json;
using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Persistence;
using Traxxer2.Core.Tests.Naming;
using Traxxer2.Core.Tests.TestData;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Tests.Persistence;

[TestClass]
public class JsonWalkRepositoryTests
{
    string _root = null!;
    string _directory = null!;
    JsonWalkRepository _repository = null!;

    [TestInitialize]
    public void Setup()
    {
        _root = Path.Combine(Path.GetTempPath(), "traxxer2-tests", Guid.NewGuid().ToString("N"));
        _directory = Path.Combine(_root, "walks");
        _repository = new JsonWalkRepository(_directory);
    }

    [TestCleanup]
    public void Cleanup()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    string PathFor(Guid id) => Path.Combine(_directory, $"{id:D}.json");

    string IndexPath => Path.Combine(_directory, "index.json");

    async Task<WalkRecord> ReadAsync(Guid id)
    {
        await using var stream = File.OpenRead(PathFor(id));
        var record = await JsonSerializer.DeserializeAsync(stream, WalkJsonContext.Default.WalkRecord);
        return record!;
    }

    async Task<WalkIndexRecord> ReadIndexAsync()
    {
        await using var stream = File.OpenRead(IndexPath);
        var record = await JsonSerializer.DeserializeAsync(stream, WalkJsonContext.Default.WalkIndexRecord);
        return record!;
    }

    static Guid[] IdsOf(WalkListResult result) => result.Walks.Select(walk => walk.Id).ToArray();

    [TestMethod]
    public async Task SaveAsync_MissingDirectory_CreatesIt()
    {
        Assert.IsFalse(Directory.Exists(_directory));

        await _repository.SaveAsync(WalkBuilder.Create());

        Assert.IsTrue(Directory.Exists(_directory));
    }

    [TestMethod]
    public async Task SaveAsync_WritesAFileNamedAfterTheWalkId()
    {
        var walk = WalkBuilder.Create();

        await _repository.SaveAsync(walk);

        var files = Directory.GetFiles(_directory);
        Assert.HasCount(1, files);
        Assert.AreEqual(PathFor(walk.Id), files[0]);
    }

    [TestMethod]
    public async Task SaveAsync_RoundTripsTheWalk()
    {
        var first = new Location(40.5, -75.25)
        {
            Altitude = 120.5,
            Accuracy = 4.5,
            VerticalAccuracy = 8,
            Speed = 1.4,
            Course = 90,
            Timestamp = new DateTimeOffset(2025, 1, 15, 8, 31, 0, TimeSpan.Zero),
        };
        var second = LocationBuilder.At(40.51, -75.26, accuracy: 6);
        var walk = WalkBuilder.Create(distanceMeters: 1234.5, points: [first, second]);

        await _repository.SaveAsync(walk);

        var record = await ReadAsync(walk.Id);
        Assert.AreEqual(WalkRecord.CurrentVersion, record.Version);
        Assert.AreEqual(walk.Id, record.Id);
        Assert.AreEqual(walk.StartedAt, record.StartedAt);
        Assert.AreEqual(walk.StartedAt.Offset, record.StartedAt.Offset);
        Assert.AreEqual(walk.Duration, record.Duration);
        Assert.AreEqual(1234.5, record.DistanceMeters);
        Assert.HasCount(2, record.Points);

        Assert.AreEqual(new TrackPointRecord(40.5, -75.25, 120.5, 4.5, 8, 1.4, 90, first.Timestamp), record.Points[0]);
        Assert.AreEqual(40.51, record.Points[1].Latitude);
        Assert.AreEqual(-75.26, record.Points[1].Longitude);
        Assert.AreEqual(6, record.Points[1].Accuracy);
    }

    [TestMethod]
    public async Task SaveAsync_WalkWithStops_WritesThemAndReadsThemBack()
    {
        var startedAt = new DateTimeOffset(2025, 1, 15, 8, 33, 0, TimeSpan.FromHours(-5));
        var stop = new WalkStop(
            LocationBuilder.At(40.0005, -75.0002, timestamp: startedAt, altitude: 12.5),
            startedAt,
            TimeSpan.FromSeconds(95));
        var walk = WalkBuilder.Create(stops: [stop]);

        await _repository.SaveAsync(walk);

        var json = await File.ReadAllTextAsync(PathFor(walk.Id));
        Assert.IsTrue(json.Contains("\"stops\"", StringComparison.Ordinal));

        var loaded = await _repository.GetAsync(walk.Id);
        Assert.IsNotNull(loaded);
        Assert.HasCount(1, loaded.Stops);
        Assert.AreEqual(40.0005, loaded.Stops[0].Location.Latitude);
        Assert.AreEqual(-75.0002, loaded.Stops[0].Location.Longitude);
        Assert.AreEqual(12.5, loaded.Stops[0].Location.Altitude);
        Assert.AreEqual(startedAt, loaded.Stops[0].StartedAt);
        Assert.AreEqual(TimeSpan.FromSeconds(95), loaded.Stops[0].Duration);
    }

    [TestMethod]
    public async Task SaveAsync_WalkWithoutStops_WritesNoStopsEntry()
    {
        var walk = WalkBuilder.Create();

        await _repository.SaveAsync(walk);

        var json = await File.ReadAllTextAsync(PathFor(walk.Id));
        Assert.IsFalse(json.Contains("stops", StringComparison.OrdinalIgnoreCase));
    }

    [TestMethod]
    public async Task GetAsync_WalkFileFromBeforeStops_LoadsWithNoStops()
    {
        var walk = WalkBuilder.Create();
        await _repository.SaveAsync(walk);

        var loaded = await _repository.GetAsync(walk.Id);

        Assert.IsNotNull(loaded);
        Assert.IsEmpty(loaded.Stops);
    }

    [TestMethod]
    public async Task SaveAsync_ResumedWalk_WritesTheGapsAndReadsThemBack()
    {
        var points = new[]
        {
            LocationBuilder.At(40.0, -75.0),
            LocationBuilder.At(40.001, -75.0),
            LocationBuilder.At(40.1, -75.0),
            LocationBuilder.At(40.101, -75.0),
            LocationBuilder.At(40.2, -75.0),
        };
        var walk = WalkBuilder.Create(points: points, resumeIndexes: [2, 4]);

        await _repository.SaveAsync(walk);

        var json = await File.ReadAllTextAsync(PathFor(walk.Id));
        Assert.IsTrue(json.Contains("\"resumeIndexes\"", StringComparison.Ordinal));

        var loaded = await _repository.GetAsync(walk.Id);
        Assert.IsNotNull(loaded);
        CollectionAssert.AreEqual(new[] { 2, 4 }, loaded.ResumeIndexes.ToArray());
    }

    [TestMethod]
    public async Task SaveAsync_WalkThatWasNeverResumed_WritesNoResumeIndexes()
    {
        var walk = WalkBuilder.Create();

        await _repository.SaveAsync(walk);

        var json = await File.ReadAllTextAsync(PathFor(walk.Id));
        Assert.IsFalse(json.Contains("resumeIndexes", StringComparison.OrdinalIgnoreCase));

        var loaded = await _repository.GetAsync(walk.Id);
        Assert.IsNotNull(loaded);
        Assert.IsEmpty(loaded.ResumeIndexes);
    }

    [TestMethod]
    public async Task SaveAsync_ResumingAWalk_ReplacesTheStoredWalkAndItsGaps()
    {
        var earlier = WalkBuilder.Create();
        await _repository.SaveAsync(earlier);
        var resumed = WalkBuilder.Create(
            id: earlier.Id,
            points: [.. earlier.Points, LocationBuilder.At(40.1, -75.0), LocationBuilder.At(40.101, -75.0)],
            resumeIndexes: [earlier.Points.Count]);

        await _repository.SaveAsync(resumed);

        var loaded = await _repository.GetAsync(earlier.Id);
        Assert.IsNotNull(loaded);
        Assert.HasCount(4, loaded.Points);
        CollectionAssert.AreEqual(new[] { 2 }, loaded.ResumeIndexes.ToArray());
    }

    [TestMethod]
    public async Task SaveAsync_OmitsSensorValuesThatAreUnknown()
    {
        var walk = WalkBuilder.Create(points: [LocationBuilder.At(40.0, -75.0)]);

        await _repository.SaveAsync(walk);

        var json = await File.ReadAllTextAsync(PathFor(walk.Id));
        Assert.IsFalse(json.Contains("altitude", StringComparison.OrdinalIgnoreCase));
        Assert.IsFalse(json.Contains("speed", StringComparison.OrdinalIgnoreCase));
        Assert.IsFalse(json.Contains("null", StringComparison.OrdinalIgnoreCase));
        Assert.IsTrue(json.Contains("\"latitude\"", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task SaveAsync_SameWalkTwice_ReplacesTheFile()
    {
        var id = Guid.NewGuid();

        await _repository.SaveAsync(WalkBuilder.Create(distanceMeters: 100, id: id));
        await _repository.SaveAsync(WalkBuilder.Create(distanceMeters: 200, id: id));

        Assert.HasCount(1, Directory.GetFiles(_directory));
        Assert.AreEqual(200, (await ReadAsync(id)).DistanceMeters);
    }

    [TestMethod]
    public async Task SaveAsync_DifferentWalks_AreStoredSeparately()
    {
        var one = WalkBuilder.Create(distanceMeters: 100);
        var two = WalkBuilder.Create(distanceMeters: 200);

        await _repository.SaveAsync(one);
        await _repository.SaveAsync(two);

        Assert.HasCount(2, Directory.GetFiles(_directory));
        Assert.AreEqual(100, (await ReadAsync(one.Id)).DistanceMeters);
        Assert.AreEqual(200, (await ReadAsync(two.Id)).DistanceMeters);
    }

    [TestMethod]
    public async Task SaveAsync_Success_LeavesNoTemporaryFiles()
    {
        await _repository.SaveAsync(WalkBuilder.Create());

        Assert.IsEmpty(Directory.GetFiles(_directory, "*.tmp"));
    }

    [TestMethod]
    public async Task SaveAsync_WhenTheFileCannotBeReplaced_ThrowsAndLeavesNoTemporaryFile()
    {
        var walk = WalkBuilder.Create();
        Directory.CreateDirectory(PathFor(walk.Id));

        Exception? error = null;
        try
        {
            await _repository.SaveAsync(walk);
        }
        catch (Exception ex)
        {
            error = ex;
        }

        Assert.IsNotNull(error);
        Assert.IsEmpty(Directory.GetFiles(_directory, "*.tmp"));
    }

    [TestMethod]
    public async Task SaveAsync_AlreadyCancelled_ThrowsAndWritesNothing()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(
            () => _repository.SaveAsync(WalkBuilder.Create(), cts.Token));

        Assert.IsFalse(Directory.Exists(_directory));
    }

    [TestMethod]
    public async Task SaveAsync_NullWalk_Throws() =>
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => _repository.SaveAsync(null!));

    [TestMethod]
    public void Constructor_BlankDirectory_Throws() =>
        Assert.Throws<ArgumentException>(() => new JsonWalkRepository(" "));

    // ---------------------------------------------------------------- Listing

    [TestMethod]
    public async Task ListAsync_MissingDirectory_ReturnsNothingAndCreatesNothing()
    {
        var result = await _repository.ListAsync();

        Assert.IsEmpty(result.Walks);
        Assert.AreEqual(0, result.UnreadableCount);
        Assert.IsFalse(Directory.Exists(_directory));
    }

    [TestMethod]
    public async Task ListAsync_EmptyDirectory_ReturnsNothingAndWritesNoIndex()
    {
        Directory.CreateDirectory(_directory);

        var result = await _repository.ListAsync();

        Assert.IsEmpty(result.Walks);
        Assert.IsFalse(File.Exists(IndexPath));
    }

    [TestMethod]
    public async Task ListAsync_ReturnsTheWalksNewestFirst()
    {
        var oldest = WalkBuilder.Create(startedAt: WalkBuilder.StartedAt);
        var middle = WalkBuilder.Create(startedAt: WalkBuilder.StartedAt.AddDays(1));
        var newest = WalkBuilder.Create(startedAt: WalkBuilder.StartedAt.AddDays(2));
        await _repository.SaveAsync(middle);
        await _repository.SaveAsync(newest);
        await _repository.SaveAsync(oldest);

        var result = await _repository.ListAsync();

        CollectionAssert.AreEqual(new[] { newest.Id, middle.Id, oldest.Id }, IdsOf(result));
        Assert.AreEqual(0, result.UnreadableCount);
    }

    [TestMethod]
    public async Task ListAsync_ReturnsTheSummaryOfEachWalk()
    {
        var walk = WalkBuilder.Create(distanceMeters: 1234.5);
        await _repository.SaveAsync(walk);

        var result = await _repository.ListAsync();

        var entry = result.Walks.Single();
        Assert.AreEqual(
            new WalkListEntry(walk.Id, walk.StartedAt, walk.Duration, 1234.5)
            {
                Route = RoutePreview.From(walk.Points),
                Area = WalkArea.From(walk.Points),
            },
            entry);
        Assert.IsNotNull(entry.Route);
        Assert.AreEqual(walk.StartedAt.Offset, entry.StartedAt.Offset);
    }

    [TestMethod]
    public async Task ListAsync_PreservesManualNameMetadataInTheIndex()
    {
        var walk = WalkBuilder.Create() with
        {
            Name = "My walk",
            NameIsAutomatic = false,
            NamePending = false,
        };
        await _repository.SaveAsync(walk);
        await _repository.ListAsync();
        var secondRepository = new JsonWalkRepository(_directory);

        var entry = (await secondRepository.ListAsync()).Walks.Single();

        Assert.AreEqual("My walk", entry.Name);
        Assert.IsFalse(entry.NameIsAutomatic);
        Assert.IsFalse(entry.NamePending);
    }

    [TestMethod]
    public async Task ListAsync_WalksStartedAtTheSameInstant_AreOrderedByIdSoTheOrderIsStable()
    {
        var first = WalkBuilder.Create(id: new Guid("00000000-0000-0000-0000-000000000001"));
        var second = WalkBuilder.Create(id: new Guid("00000000-0000-0000-0000-000000000002"));
        await _repository.SaveAsync(second);
        await _repository.SaveAsync(first);

        var result = await _repository.ListAsync();

        CollectionAssert.AreEqual(new[] { first.Id, second.Id }, IdsOf(result));
    }

    [TestMethod]
    public async Task ListAsync_FirstListing_WritesTheIndex()
    {
        var walk = WalkBuilder.Create();
        await _repository.SaveAsync(walk);

        await _repository.ListAsync();

        var index = await ReadIndexAsync();
        Assert.AreEqual(WalkIndexRecord.CurrentVersion, index.Version);
        Assert.AreEqual(walk.Id, index.Walks.Single().Id);
    }

    [TestMethod]
    public async Task ListAsync_WithAnIndex_DoesNotReadTheWalkFiles()
    {
        var one = WalkBuilder.Create(startedAt: WalkBuilder.StartedAt);
        var two = WalkBuilder.Create(startedAt: WalkBuilder.StartedAt.AddDays(1));
        await _repository.SaveAsync(one);
        await _repository.SaveAsync(two);
        await _repository.ListAsync();

        // If the walk files were read again, these would now be unreadable.
        await File.WriteAllTextAsync(PathFor(one.Id), "not json");
        await File.WriteAllTextAsync(PathFor(two.Id), "not json");
        var result = await _repository.ListAsync();

        CollectionAssert.AreEqual(new[] { two.Id, one.Id }, IdsOf(result));
        Assert.AreEqual(0, result.UnreadableCount);
    }

    [TestMethod]
    public async Task ListAsync_MissingIndex_RebuildsItFromTheWalkFiles()
    {
        var one = WalkBuilder.Create(startedAt: WalkBuilder.StartedAt);
        var two = WalkBuilder.Create(startedAt: WalkBuilder.StartedAt.AddDays(1));
        await _repository.SaveAsync(one);
        await _repository.SaveAsync(two);
        await _repository.ListAsync();
        File.Delete(IndexPath);

        var result = await _repository.ListAsync();

        CollectionAssert.AreEqual(new[] { two.Id, one.Id }, IdsOf(result));
        Assert.HasCount(2, (await ReadIndexAsync()).Walks);
    }

    [TestMethod]
    public async Task ListAsync_CorruptIndex_RebuildsIt()
    {
        var walk = WalkBuilder.Create();
        await _repository.SaveAsync(walk);
        await _repository.ListAsync();
        await File.WriteAllTextAsync(IndexPath, "{ this is not json");

        var result = await _repository.ListAsync();

        CollectionAssert.AreEqual(new[] { walk.Id }, IdsOf(result));
        Assert.AreEqual(walk.Id, (await ReadIndexAsync()).Walks.Single().Id);
    }

    [TestMethod]
    public async Task ListAsync_IndexFromAnUnknownVersion_RebuildsIt()
    {
        var walk = WalkBuilder.Create();
        await _repository.SaveAsync(walk);
        await File.WriteAllTextAsync(IndexPath, "{\"version\":99,\"walks\":[]}");

        var result = await _repository.ListAsync();

        CollectionAssert.AreEqual(new[] { walk.Id }, IdsOf(result));
        Assert.AreEqual(WalkIndexRecord.CurrentVersion, (await ReadIndexAsync()).Version);
    }

    // ---------------------------------------------------------------- Route previews

    [TestMethod]
    public async Task ListAsync_BuiltFromTheWalkFiles_IncludesTheRoutePreview()
    {
        var walk = WalkBuilder.Create(points: RouteBuilder.Square(200));
        await _repository.SaveAsync(walk);

        var result = await _repository.ListAsync();

        var route = result.Walks.Single().Route;
        Assert.IsNotNull(route);
        Assert.AreEqual(RoutePreview.From(walk.Points), route);
    }

    [TestMethod]
    public async Task ListAsync_FromTheIndex_IncludesTheRoutePreview()
    {
        var walk = WalkBuilder.Create(points: RouteBuilder.Square(200));
        await _repository.SaveAsync(walk);
        await _repository.ListAsync();

        // If the walk file were read again, the walk would now be unreadable and have no route.
        await File.WriteAllTextAsync(PathFor(walk.Id), "not json");
        var result = await _repository.ListAsync();

        Assert.AreEqual(RoutePreview.From(walk.Points), result.Walks.Single().Route);
        Assert.AreEqual(0, result.UnreadableCount);
    }

    [TestMethod]
    public async Task SaveAsync_WithAnIndex_StoresTheRoutePreviewInIt()
    {
        await _repository.SaveAsync(WalkBuilder.Create());
        await _repository.ListAsync();
        var added = WalkBuilder.Create(points: RouteBuilder.Square(200));

        await _repository.SaveAsync(added);

        var stored = (await ReadIndexAsync()).Walks.Single(entry => entry.Id == added.Id).Route;
        Assert.IsNotNull(stored);
        CollectionAssert.AreEqual(RoutePreview.From(added.Points)!.ToCoordinates(), stored);
    }

    [TestMethod]
    public async Task SaveAsync_SameWalkAgainWithANewName_KeepsTheRoutePreview()
    {
        var walk = WalkBuilder.Create(points: RouteBuilder.Square(200));
        await _repository.SaveAsync(walk);
        await _repository.ListAsync();

        await _repository.SaveAsync(walk with { Name = "Lakeside Loop", NamePending = false });

        var entry = (await _repository.ListAsync()).Walks.Single();
        Assert.AreEqual("Lakeside Loop", entry.Name);
        Assert.AreEqual(RoutePreview.From(walk.Points), entry.Route);
    }

    [TestMethod]
    public async Task ListAsync_WalkWithoutARoute_HasNoRoutePreview()
    {
        var walk = WalkBuilder.Create(points: []);
        await _repository.SaveAsync(walk);

        var fromFiles = await _repository.ListAsync();
        var fromIndex = await _repository.ListAsync();

        Assert.IsNull(fromFiles.Walks.Single().Route);
        Assert.IsNull(fromIndex.Walks.Single().Route);
        Assert.IsNull((await ReadIndexAsync()).Walks.Single().Route);
        Assert.AreEqual(0, fromIndex.UnreadableCount);
    }

    [TestMethod]
    public async Task ListAsync_IndexFromBeforeRoutePreviews_IsRebuiltFromTheWalkFilesWithThem()
    {
        var walk = WalkBuilder.Create(points: RouteBuilder.Square(200));
        await _repository.SaveAsync(walk);
        await File.WriteAllTextAsync(
            IndexPath,
            $"{{\"version\":1,\"walks\":[{{\"id\":\"{walk.Id:D}\",\"startedAt\":\"2025-01-15T08:30:00-05:00\"," +
            "\"duration\":\"00:12:34\",\"distanceMeters\":100}]}");

        var result = await _repository.ListAsync();

        Assert.AreEqual(RoutePreview.From(walk.Points), result.Walks.Single().Route);
        var index = await ReadIndexAsync();
        Assert.AreEqual(WalkIndexRecord.CurrentVersion, index.Version);
        Assert.IsNotNull(index.Walks.Single().Route);
    }

    [TestMethod]
    public async Task ListAsync_FromTheIndex_IncludesTheArea()
    {
        var walk = WalkBuilder.Create(points: RouteBuilder.Square(200));
        await _repository.SaveAsync(walk);
        await _repository.ListAsync();

        await File.WriteAllTextAsync(PathFor(walk.Id), "not json");
        var result = await _repository.ListAsync();

        Assert.IsNotNull(result.Walks.Single().Area);
        Assert.AreEqual(WalkArea.From(walk.Points), result.Walks.Single().Area);
    }

    [TestMethod]
    public async Task ListAsync_IndexFromBeforeAreas_IsRebuiltFromTheWalkFilesWithThem()
    {
        var walk = WalkBuilder.Create(points: RouteBuilder.Square(200));
        await _repository.SaveAsync(walk);
        await File.WriteAllTextAsync(
            IndexPath,
            $"{{\"version\":2,\"walks\":[{{\"id\":\"{walk.Id:D}\",\"startedAt\":\"2025-01-15T08:30:00-05:00\"," +
            "\"duration\":\"00:12:34\",\"distanceMeters\":100}]}");

        var result = await _repository.ListAsync();

        Assert.AreEqual(WalkArea.From(walk.Points), result.Walks.Single().Area);
        var index = await ReadIndexAsync();
        Assert.AreEqual(WalkIndexRecord.CurrentVersion, index.Version);
        Assert.IsNotNull(index.Walks.Single().Area);
    }

    [TestMethod]
    public async Task ListAsync_IndexEntryWithAnInvalidRoute_ListsTheWalkWithoutOne()
    {
        var walk = WalkBuilder.Create(points: RouteBuilder.Square(200));
        await _repository.SaveAsync(walk);
        await File.WriteAllTextAsync(
            IndexPath,
            $"{{\"version\":{WalkIndexRecord.CurrentVersion},\"walks\":[{{\"id\":\"{walk.Id:D}\"," +
            "\"startedAt\":\"2025-01-15T08:30:00-05:00\",\"duration\":\"00:12:34\",\"distanceMeters\":100," +
            "\"route\":[0.5]}]}");

        var result = await _repository.ListAsync();

        var entry = result.Walks.Single();
        Assert.AreEqual(walk.Id, entry.Id);
        Assert.IsNull(entry.Route);
        Assert.AreEqual(0, result.UnreadableCount);
    }

    [TestMethod]
    public async Task ListAsync_IndexEntryWithoutAWalkFile_IsDropped()
    {
        var kept = WalkBuilder.Create(startedAt: WalkBuilder.StartedAt);
        var removed = WalkBuilder.Create(startedAt: WalkBuilder.StartedAt.AddDays(1));
        await _repository.SaveAsync(kept);
        await _repository.SaveAsync(removed);
        await _repository.ListAsync();
        File.Delete(PathFor(removed.Id));

        var result = await _repository.ListAsync();

        CollectionAssert.AreEqual(new[] { kept.Id }, IdsOf(result));
        Assert.AreEqual(kept.Id, (await ReadIndexAsync()).Walks.Single().Id);
    }

    [TestMethod]
    public async Task ListAsync_WalkFileMissingFromTheIndex_IsAdded()
    {
        var walk = WalkBuilder.Create(distanceMeters: 321);
        await _repository.SaveAsync(walk);
        await _repository.ListAsync();
        var copiedId = Guid.NewGuid();
        File.Copy(PathFor(walk.Id), PathFor(copiedId));

        var result = await _repository.ListAsync();

        Assert.HasCount(2, result.Walks);
        Assert.IsTrue(result.Walks.Any(entry => entry.Id == copiedId && entry.DistanceMeters == 321));
        Assert.HasCount(2, (await ReadIndexAsync()).Walks);
    }

    [TestMethod]
    public async Task ListAsync_UnreadableWalkFile_IsCountedAndSkipped()
    {
        var good = WalkBuilder.Create();
        await _repository.SaveAsync(good);
        await File.WriteAllTextAsync(PathFor(Guid.NewGuid()), "not json");

        var first = await _repository.ListAsync();
        var second = await _repository.ListAsync();

        CollectionAssert.AreEqual(new[] { good.Id }, IdsOf(first));
        Assert.AreEqual(1, first.UnreadableCount);
        Assert.AreEqual(1, second.UnreadableCount);
        Assert.HasCount(1, (await ReadIndexAsync()).Walks);
    }

    [TestMethod]
    public async Task ListAsync_WalkFromANewerFormat_IsCountedAsUnreadable()
    {
        Directory.CreateDirectory(_directory);
        var id = Guid.NewGuid();
        await File.WriteAllTextAsync(
            PathFor(id),
            $"{{\"version\":99,\"id\":\"{id:D}\",\"startedAt\":\"2025-01-15T08:30:00-05:00\"," +
            "\"duration\":\"00:12:34\",\"distanceMeters\":100,\"points\":[]}");

        var result = await _repository.ListAsync();

        Assert.IsEmpty(result.Walks);
        Assert.AreEqual(1, result.UnreadableCount);
    }

    [TestMethod]
    public async Task ListAsync_IgnoresTheIndexTemporaryFilesAndOtherFiles()
    {
        var walk = WalkBuilder.Create();
        await _repository.SaveAsync(walk);
        await _repository.ListAsync();
        await File.WriteAllTextAsync(PathFor(Guid.NewGuid()) + ".tmp", "partial");
        await File.WriteAllTextAsync(Path.Combine(_directory, "notes.json"), "not a walk");

        var result = await _repository.ListAsync();

        CollectionAssert.AreEqual(new[] { walk.Id }, IdsOf(result));
        Assert.AreEqual(0, result.UnreadableCount);
    }

    [TestMethod]
    public async Task SaveAsync_BeforeAnyListing_DoesNotCreateAnIndex()
    {
        await _repository.SaveAsync(WalkBuilder.Create());

        Assert.IsFalse(File.Exists(IndexPath));
    }

    [TestMethod]
    public async Task SaveAsync_WithAnIndex_AddsTheWalkToIt()
    {
        await _repository.SaveAsync(WalkBuilder.Create());
        await _repository.ListAsync();
        var added = WalkBuilder.Create(distanceMeters: 777);

        await _repository.SaveAsync(added);

        var index = await ReadIndexAsync();
        Assert.HasCount(2, index.Walks);
        Assert.AreEqual(777, index.Walks.Single(entry => entry.Id == added.Id).DistanceMeters);
    }

    [TestMethod]
    public async Task SaveAsync_SameWalkTwice_ListsOneEntryWithTheLatestValues()
    {
        var id = Guid.NewGuid();
        await _repository.SaveAsync(WalkBuilder.Create(distanceMeters: 100, id: id));
        await _repository.ListAsync();

        await _repository.SaveAsync(WalkBuilder.Create(distanceMeters: 200, id: id));

        var result = await _repository.ListAsync();
        Assert.AreEqual(200, result.Walks.Single().DistanceMeters);
        Assert.AreEqual(200, (await ReadIndexAsync()).Walks.Single().DistanceMeters);
    }

    [TestMethod]
    public async Task SaveAsync_WhenTheIndexCannotBeUpdated_StillSavesAndLaterListingsRecover()
    {
        var first = WalkBuilder.Create(startedAt: WalkBuilder.StartedAt);
        var second = WalkBuilder.Create(startedAt: WalkBuilder.StartedAt.AddDays(1));
        await _repository.SaveAsync(first);
        await _repository.ListAsync();
        Directory.CreateDirectory(IndexPath + ".tmp");

        await _repository.SaveAsync(second);

        Assert.IsTrue(File.Exists(PathFor(second.Id)));
        Assert.IsFalse(File.Exists(IndexPath));

        Directory.Delete(IndexPath + ".tmp");
        var result = await _repository.ListAsync();

        CollectionAssert.AreEqual(new[] { second.Id, first.Id }, IdsOf(result));
    }

    [TestMethod]
    public async Task ListAsync_AlreadyCancelled_Throws()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => _repository.ListAsync(cts.Token));
    }

    [TestMethod]
    public async Task SaveAsyncAndListAsync_RunningTogether_LoseNoWalksAndLeaveAValidIndex()
    {
        await _repository.SaveAsync(WalkBuilder.Create());
        await _repository.ListAsync();

        var tasks = new List<Task>();
        for (var i = 0; i < 10; i++)
            tasks.Add(Task.Run(() => _repository.SaveAsync(WalkBuilder.Create())));
        for (var i = 0; i < 4; i++)
            tasks.Add(Task.Run(() => _repository.ListAsync()));

        await Task.WhenAll(tasks);

        var result = await _repository.ListAsync();
        Assert.HasCount(11, result.Walks);
        Assert.AreEqual(0, result.UnreadableCount);
        Assert.HasCount(11, (await ReadIndexAsync()).Walks);
        Assert.IsEmpty(Directory.GetFiles(_directory, "*.tmp"));
    }

    // ---------------------------------------------------------------- Deleting walks

    [TestMethod]
    public async Task DeleteAsync_SelectedIds_RemovesOnlyThoseWalksAndRebuildsTheIndex()
    {
        var first = WalkBuilder.Create();
        var second = WalkBuilder.Create();
        var third = WalkBuilder.Create();
        await _repository.SaveAsync(first);
        await _repository.SaveAsync(second);
        await _repository.SaveAsync(third);
        await _repository.ListAsync();

        await _repository.DeleteAsync([first.Id, third.Id, third.Id]);

        Assert.IsFalse(File.Exists(PathFor(first.Id)));
        Assert.IsTrue(File.Exists(PathFor(second.Id)));
        Assert.IsFalse(File.Exists(PathFor(third.Id)));
        Assert.IsFalse(File.Exists(IndexPath));
        CollectionAssert.AreEqual(new[] { second.Id }, IdsOf(await _repository.ListAsync()));
    }

    [TestMethod]
    public async Task DeleteAsync_MissingWalk_DoesNothing()
    {
        var walk = WalkBuilder.Create();
        await _repository.SaveAsync(walk);

        await _repository.DeleteAsync([Guid.NewGuid()]);

        Assert.IsTrue(File.Exists(PathFor(walk.Id)));
        CollectionAssert.AreEqual(new[] { walk.Id }, IdsOf(await _repository.ListAsync()));
    }

    [TestMethod]
    public async Task SaveAsync_AfterDeletion_CannotRecreateTheWalkFromAStaleNameUpdate()
    {
        var walk = WalkBuilder.Create();
        await _repository.SaveAsync(walk);
        await _repository.DeleteAsync([walk.Id]);

        await Assert.ThrowsExactlyAsync<IOException>(() => _repository.SaveAsync(walk with { Name = "Stale update" }));

        Assert.IsNull(await _repository.GetAsync(walk.Id));
    }

    [TestMethod]
    public async Task DeleteAllAsync_RemovesReadableAndUnreadableWalkFiles()
    {
        var walk = WalkBuilder.Create();
        await _repository.SaveAsync(walk);
        var corruptId = Guid.NewGuid();
        await File.WriteAllTextAsync(PathFor(corruptId), "not json");
        await _repository.ListAsync();

        await _repository.DeleteAllAsync();

        Assert.IsFalse(File.Exists(PathFor(walk.Id)));
        Assert.IsFalse(File.Exists(PathFor(corruptId)));
        Assert.IsFalse(File.Exists(IndexPath));
        Assert.IsEmpty((await _repository.ListAsync()).Walks);
    }

    [TestMethod]
    public async Task DeleteAllAsync_AlreadyCancelled_ThrowsWithoutDeleting()
    {
        var walk = WalkBuilder.Create();
        await _repository.SaveAsync(walk);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => _repository.DeleteAllAsync(cts.Token));

        Assert.IsTrue(File.Exists(PathFor(walk.Id)));
    }

    // ---------------------------------------------------------------- Loading one walk

    [TestMethod]
    public async Task GetAsync_SavedWalk_ReturnsItWithItsPoints()
    {
        var first = new Location(40.5, -75.25)
        {
            Altitude = 120.5,
            Accuracy = 4.5,
            VerticalAccuracy = 8,
            Speed = 1.4,
            Course = 90,
            Timestamp = new DateTimeOffset(2025, 1, 15, 8, 31, 0, TimeSpan.Zero),
        };
        var second = LocationBuilder.At(40.51, -75.26, accuracy: 6);
        var walk = WalkBuilder.Create(distanceMeters: 1234.5, points: [first, second]);
        await _repository.SaveAsync(walk);

        var loaded = await _repository.GetAsync(walk.Id);

        Assert.IsNotNull(loaded);
        Assert.AreEqual(walk.Id, loaded.Id);
        Assert.AreEqual(walk.StartedAt, loaded.StartedAt);
        Assert.AreEqual(walk.StartedAt.Offset, loaded.StartedAt.Offset);
        Assert.AreEqual(walk.Duration, loaded.Duration);
        Assert.AreEqual(1234.5, loaded.DistanceMeters);
        Assert.HasCount(2, loaded.Points);

        Assert.AreEqual(40.5, loaded.Points[0].Latitude);
        Assert.AreEqual(-75.25, loaded.Points[0].Longitude);
        Assert.AreEqual(120.5, loaded.Points[0].Altitude);
        Assert.AreEqual(4.5, loaded.Points[0].Accuracy);
        Assert.AreEqual(8, loaded.Points[0].VerticalAccuracy);
        Assert.AreEqual(1.4, loaded.Points[0].Speed);
        Assert.AreEqual(90, loaded.Points[0].Course);
        Assert.AreEqual(first.Timestamp, loaded.Points[0].Timestamp);

        Assert.AreEqual(40.51, loaded.Points[1].Latitude);
        Assert.AreEqual(-75.26, loaded.Points[1].Longitude);
        Assert.AreEqual(6, loaded.Points[1].Accuracy);
        Assert.IsNull(loaded.Points[1].Altitude);
        Assert.IsNull(loaded.Points[1].Speed);
    }

    [TestMethod]
    public async Task GetAsync_WalkWithoutPoints_ReturnsItWithNoPoints()
    {
        var walk = WalkBuilder.Create(points: []);
        await _repository.SaveAsync(walk);

        var loaded = await _repository.GetAsync(walk.Id);

        Assert.IsNotNull(loaded);
        Assert.IsEmpty(loaded.Points);
    }

    [TestMethod]
    public async Task GetAsync_PicksTheRequestedWalk()
    {
        var one = WalkBuilder.Create(distanceMeters: 100);
        var two = WalkBuilder.Create(distanceMeters: 200);
        await _repository.SaveAsync(one);
        await _repository.SaveAsync(two);

        var loaded = await _repository.GetAsync(two.Id);

        Assert.IsNotNull(loaded);
        Assert.AreEqual(two.Id, loaded.Id);
        Assert.AreEqual(200, loaded.DistanceMeters);
    }

    [TestMethod]
    public async Task GetAsync_MissingDirectory_ReturnsNull()
    {
        Assert.IsNull(await _repository.GetAsync(Guid.NewGuid()));
        Assert.IsFalse(Directory.Exists(_directory));
    }

    [TestMethod]
    public async Task GetAsync_UnknownWalk_ReturnsNull()
    {
        await _repository.SaveAsync(WalkBuilder.Create());

        Assert.IsNull(await _repository.GetAsync(Guid.NewGuid()));
    }

    [TestMethod]
    public async Task GetAsync_CorruptFile_ReturnsNull()
    {
        Directory.CreateDirectory(_directory);
        var id = Guid.NewGuid();
        await File.WriteAllTextAsync(PathFor(id), "not json");

        Assert.IsNull(await _repository.GetAsync(id));
    }

    [TestMethod]
    public async Task GetAsync_FileWithoutAWalkInIt_ReturnsNull()
    {
        Directory.CreateDirectory(_directory);
        var id = Guid.NewGuid();
        await File.WriteAllTextAsync(PathFor(id), "null");

        Assert.IsNull(await _repository.GetAsync(id));
    }

    [TestMethod]
    public async Task GetAsync_WalkWithoutAPointList_ReturnsNull()
    {
        Directory.CreateDirectory(_directory);
        var id = Guid.NewGuid();
        await File.WriteAllTextAsync(
            PathFor(id),
            $"{{\"version\":1,\"id\":\"{id:D}\",\"startedAt\":\"2025-01-15T08:30:00-05:00\"," +
            "\"duration\":\"00:12:34\",\"distanceMeters\":100}");

        Assert.IsNull(await _repository.GetAsync(id));
    }

    [TestMethod]
    public async Task GetAsync_WalkFromANewerFormat_ReturnsNull()
    {
        Directory.CreateDirectory(_directory);
        var id = Guid.NewGuid();
        await File.WriteAllTextAsync(
            PathFor(id),
            $"{{\"version\":99,\"id\":\"{id:D}\",\"startedAt\":\"2025-01-15T08:30:00-05:00\"," +
            "\"duration\":\"00:12:34\",\"distanceMeters\":100,\"points\":[]}");

        Assert.IsNull(await _repository.GetAsync(id));
    }

    [TestMethod]
    public async Task GetAsync_PathThatIsADirectory_ReturnsNull()
    {
        var id = Guid.NewGuid();
        Directory.CreateDirectory(PathFor(id));

        Assert.IsNull(await _repository.GetAsync(id));
    }

    [TestMethod]
    public async Task GetAsync_AlreadyCancelled_Throws()
    {
        var walk = WalkBuilder.Create();
        await _repository.SaveAsync(walk);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => _repository.GetAsync(walk.Id, cts.Token));
    }
}
