using System.Text.Json;
using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Persistence;
using Traxxer2.Core.Tests.TestData;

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

    async Task<WalkRecord> ReadAsync(Guid id)
    {
        await using var stream = File.OpenRead(PathFor(id));
        var record = await JsonSerializer.DeserializeAsync(stream, WalkJsonContext.Default.WalkRecord);
        return record!;
    }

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
}
