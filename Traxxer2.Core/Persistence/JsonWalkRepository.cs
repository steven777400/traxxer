using System.Text.Json;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Persistence;

/// <summary>
/// Stores each walk as <c>{id}.json</c> in a single directory. A walk is written to a temporary file and then moved
/// into place, so an interrupted save never leaves a truncated walk behind.
/// </summary>
public sealed class JsonWalkRepository : IWalkRepository
{
    const string FileExtension = ".json";
    const string TempExtension = ".tmp";

    readonly string _directory;

    /// <param name="directory">Where walk files are kept. Created on first save if it does not exist.</param>
    public JsonWalkRepository(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);

        _directory = directory;
    }

    public async Task SaveAsync(WalkSummary walk, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(walk);
        cancellationToken.ThrowIfCancellationRequested();

        var record = WalkRecord.From(walk);

        Directory.CreateDirectory(_directory);

        var path = Path.Combine(_directory, walk.Id.ToString("D") + FileExtension);
        var tempPath = path + TempExtension;

        try
        {
            await using (var stream = new FileStream(
                tempPath, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize: 4096, useAsync: true))
            {
                await JsonSerializer.SerializeAsync(stream, record, WalkJsonContext.Default.WalkRecord, cancellationToken);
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
