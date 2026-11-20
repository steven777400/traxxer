using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Persistence;

/// <summary>
/// Stores each walk as <c>{id}.json</c> in a single directory. A walk is written to a temporary file and then moved
/// into place, so an interrupted save never leaves a truncated walk behind.
/// </summary>
/// <remarks>
/// Listing walks must not parse every walk's recorded track, so a summary of each walk (including a tiny
/// <see cref="RoutePreview"/> of its route) is cached in <c>index.json</c> beside the walk files (see
/// <see cref="WalkIndexRecord"/>). The walk files are the source of
/// truth: every listing is reconciled against the files actually present, and a missing, corrupt or stale index is
/// repaired from them. Index upkeep is best effort and never fails a save.
/// <para>
/// File access and JSON parsing always run on the thread pool, so the repository can be called from the UI thread
/// without blocking it. <see cref="WalkDeleted"/> is still raised on the thread that asked for the deletion.
/// </para>
/// </remarks>
public sealed class JsonWalkRepository : IWalkRepository
{
    const string FileExtension = ".json";
    const string TempExtension = ".tmp";
    const string IndexFileName = "index" + FileExtension;
    const string WalkIdFormat = "D";
    const int BufferSize = 4096;

    readonly Lazy<string> _directory;

    // Serializes writes to walk files and the index with deletion. A pending automatic rename must not
    // recreate a walk after the user has deleted it.
    readonly SemaphoreSlim _indexLock = new(1, 1);
    readonly HashSet<Guid> _deletedIds = [];

    /// <param name="directory">Where walk files are kept. Created on first save if it does not exist.</param>
    public JsonWalkRepository(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);

        _directory = new Lazy<string>(() => directory);
    }

    /// <param name="directory">
    /// Supplies where walk files are kept. It is first called when a walk is read or written, on the thread pool, so use
    /// this when finding the directory touches the disk (as Android's app data directory does). The directory is
    /// created on first save if it does not exist.
    /// </param>
    public JsonWalkRepository(Func<string> directory)
    {
        ArgumentNullException.ThrowIfNull(directory);

        // PublicationOnly: a failed lookup is tried again next time rather than remembered forever.
        _directory = new Lazy<string>(() =>
        {
            var path = directory();
            ArgumentException.ThrowIfNullOrWhiteSpace(path, nameof(directory));
            return path;
        }, LazyThreadSafetyMode.PublicationOnly);
    }

    public event EventHandler<Guid>? WalkDeleted;

    public async Task SaveAsync(WalkSummary walk, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(walk);
        cancellationToken.ThrowIfCancellationRequested();

        var record = WalkRecord.From(walk);

        await ResumeOnThreadPool();

        Directory.CreateDirectory(WalkDirectory);

        await _indexLock.WaitAsync(cancellationToken);
        try
        {
            if (_deletedIds.Contains(walk.Id))
                throw new IOException("The walk has been deleted.");

            await WriteAtomicallyAsync(WalkPath(walk.Id), record, WalkJsonContext.Default.WalkRecord, cancellationToken);

            // The walk is safely stored from here on; keeping the index current is only an optimization.
            await UpdateIndexAsync(WalkListEntry.From(walk));
        }
        finally
        {
            _indexLock.Release();
        }
    }

    public async Task<WalkListResult> ListAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await ResumeOnThreadPool();

        if (!Directory.Exists(WalkDirectory))
            return new WalkListResult([], 0);

        await _indexLock.WaitAsync(cancellationToken);
        try
        {
            var walkIds = EnumerateWalkIds();
            var indexed = await TryReadIndexAsync(cancellationToken);

            var entries = new Dictionary<Guid, WalkListEntry>();
            var changed = false;

            // Keep only index entries that still have a walk file; a duplicate id also means the index needs rewriting.
            foreach (var entry in indexed ?? [])
            {
                if (!walkIds.Contains(entry.Id) || !entries.TryAdd(entry.Id, entry))
                    changed = true;
            }

            // Walks the index does not know about (index missing, corrupt or out of date) are read from their files.
            var unreadable = 0;
            foreach (var id in walkIds)
            {
                if (entries.ContainsKey(id))
                    continue;

                if (await TryReadEntryAsync(id, cancellationToken) is not { } walk)
                {
                    unreadable++;
                    continue;
                }

                entries.Add(id, walk);
                changed = true;
            }

            var walks = entries.Values
                .OrderByDescending(walk => walk.StartedAt)
                .ThenBy(walk => walk.Id)
                .ToArray();

            if (changed)
                await TryWriteIndexAsync(walks);

            return new WalkListResult(walks, unreadable);
        }
        finally
        {
            _indexLock.Release();
        }
    }

    public async Task<WalkSummary?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await ResumeOnThreadPool();

        try
        {
            await using var stream = new FileStream(
                WalkPath(id), FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true);
            var record = await JsonSerializer.DeserializeAsync(stream, WalkJsonContext.Default.WalkRecord, cancellationToken);

            if (record is null || record.Version > WalkRecord.CurrentVersion || record.Points is null)
                return null;

            return record.ToSummary();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    public async Task DeleteAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        cancellationToken.ThrowIfCancellationRequested();

        var uniqueIds = ids.Distinct().ToArray();
        if (uniqueIds.Length == 0)
            return;

        RaiseWalkDeleted(await DeleteFilesAsync(uniqueIds, cancellationToken));
    }

    public async Task DeleteAllAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        RaiseWalkDeleted(await DeleteFilesAsync(ids: null, cancellationToken));
    }

    /// <summary>
    /// Deletes the files of the walks <paramref name="ids"/> (every walk file when null) and the index, on the thread
    /// pool. Returns the ids to announce as deleted, which is none when there is no walk directory.
    /// </summary>
    async Task<Guid[]> DeleteFilesAsync(Guid[]? ids, CancellationToken cancellationToken)
    {
        await ResumeOnThreadPool();

        if (!Directory.Exists(WalkDirectory))
            return [];

        await _indexLock.WaitAsync(cancellationToken);
        try
        {
            ids ??= EnumerateWalkIds().ToArray();
            foreach (var id in ids)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _deletedIds.Add(id);
                File.Delete(WalkPath(id));
            }

            return ids;
        }
        finally
        {
            TryDelete(IndexPath);
            _indexLock.Release();
        }
    }

    // Called back on the thread that asked for the deletion (the UI thread in the app), where subscribers update the UI.
    void RaiseWalkDeleted(Guid[] ids)
    {
        foreach (var id in ids)
            WalkDeleted?.Invoke(this, id);
    }

    string WalkDirectory => _directory.Value;

    /// <summary>
    /// Continues the calling method on the thread pool, so file access and JSON parsing never run on the caller's
    /// thread (the UI thread in the app). The caller's own await still resumes on its original context.
    /// </summary>
    static ConfiguredTaskAwaitable ResumeOnThreadPool() =>
        Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);

    string WalkPath(Guid id) => Path.Combine(WalkDirectory, id.ToString(WalkIdFormat) + FileExtension);

    string IndexPath => Path.Combine(WalkDirectory, IndexFileName);

    /// <summary>The ids of the walk files present. Only files named after a walk id count, so the index and temporary files are ignored.</summary>
    HashSet<Guid> EnumerateWalkIds()
    {
        var ids = new HashSet<Guid>();

        foreach (var file in Directory.EnumerateFiles(WalkDirectory, "*" + FileExtension))
        {
            if (Guid.TryParseExact(Path.GetFileNameWithoutExtension(file), WalkIdFormat, out var id))
                ids.Add(id);
        }

        return ids;
    }

    /// <summary>Reads a walk's summary from its file, or returns null if the file cannot be read as a walk.</summary>
    async Task<WalkListEntry?> TryReadEntryAsync(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = new FileStream(
                WalkPath(id), FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true);
            var record = await JsonSerializer.DeserializeAsync(stream, WalkJsonContext.Default.WalkRecord, cancellationToken);

            if (record is null || record.Version > WalkRecord.CurrentVersion)
                return null;

            var points = record.Points?.Select(point => point.ToLocation()).ToArray();

            return new WalkListEntry(id, record.StartedAt, record.Duration, record.DistanceMeters)
            {
                Name = record.Name,
                NameIsAutomatic = record.NameIsAutomatic,
                NamePending = record.NamePending,
                Route = points is null ? null : RoutePreview.From(points),
                Area = points is null ? null : WalkArea.From(points),
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Reads the index, or returns null if it is missing, unreadable or written by an unknown version.</summary>
    async Task<IReadOnlyList<WalkListEntry>?> TryReadIndexAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = new FileStream(
                IndexPath, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true);
            var record = await JsonSerializer.DeserializeAsync(stream, WalkJsonContext.Default.WalkIndexRecord, cancellationToken);

            if (record is null || record.Version != WalkIndexRecord.CurrentVersion || record.Walks is null)
                return null;

            return record.Walks.Select(walk => walk.ToEntry()).ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Adds or replaces <paramref name="entry"/> in an existing, readable index. A missing or corrupt index is left
    /// for the next listing to rebuild, so saving never has to read every walk.
    /// </summary>
    async Task UpdateIndexAsync(WalkListEntry entry)
    {
        if (await TryReadIndexAsync(CancellationToken.None) is not { } indexed)
            return;

        await TryWriteIndexAsync(indexed.Where(walk => walk.Id != entry.Id).Append(entry));
    }

    /// <summary>
    /// Writes the index, never throwing: if that fails the index is deleted instead, so a stale copy cannot linger and
    /// the next listing rebuilds it from the walk files. Callers must hold <see cref="_indexLock"/>.
    /// </summary>
    async Task TryWriteIndexAsync(IEnumerable<WalkListEntry> walks)
    {
        try
        {
            await WriteAtomicallyAsync(
                IndexPath, WalkIndexRecord.From(walks), WalkJsonContext.Default.WalkIndexRecord, CancellationToken.None);
        }
        catch (Exception)
        {
            // The index is only a cache of the walk files, so no failure here may reach the caller.
            TryDelete(IndexPath);
        }
    }

    static async Task WriteAtomicallyAsync<T>(
        string path, T value, JsonTypeInfo<T> typeInfo, CancellationToken cancellationToken)
    {
        var tempPath = path + TempExtension;

        try
        {
            await using (var stream = new FileStream(
                tempPath, FileMode.Create, FileAccess.Write, FileShare.None, BufferSize, useAsync: true))
            {
                await JsonSerializer.SerializeAsync(stream, value, typeInfo, cancellationToken);
                await stream.FlushAsync(cancellationToken);
            }

            File.Move(tempPath, path, overwrite: true);
        }
        catch
        {
            TryDelete(tempPath);
            throw;
        }
    }

    static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort: the original failure is what the caller needs to see.
        }
    }
}
