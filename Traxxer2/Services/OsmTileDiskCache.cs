using BruTile;
using BruTile.Cache;
using Microsoft.Extensions.Logging;

namespace Traxxer2.Services;

sealed class OsmTileDiskCache(Func<string> directory, ILogger<OsmTileDiskCache> logger) : IPersistentCache<byte[]>
{
    static readonly TimeSpan MinimumLifetime = TimeSpan.FromDays(7);

    // Finding the cache directory touches the disk on Android, so it waits for the first tile read or write, which
    // happens on the map's tile-fetching threads instead of the UI thread. PublicationOnly retries a failed lookup.
    readonly Lazy<string> _directory = new(directory, LazyThreadSafetyMode.PublicationOnly);

    public void Add(TileIndex index, byte[] tile)
    {
        var path = PathFor(index);
        var temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(temporaryPath, tile);
            File.Move(temporaryPath, path, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not cache OpenStreetMap tile {Zoom}/{Column}/{Row}", index.Level, index.Col, index.Row);
        }
        finally
        {
            try
            {
                File.Delete(temporaryPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogDebug(ex, "Could not remove temporary OpenStreetMap tile {Path}", temporaryPath);
            }
        }
    }

    public void Remove(TileIndex index)
    {
        try
        {
            File.Delete(PathFor(index));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not remove cached OpenStreetMap tile {Zoom}/{Column}/{Row}", index.Level, index.Col, index.Row);
        }
    }

    public byte[]? Find(TileIndex index)
    {
        var path = PathFor(index);
        try
        {
            if (!File.Exists(path))
                return null;

            if (DateTime.UtcNow - File.GetLastWriteTimeUtc(path) >= MinimumLifetime)
            {
                Remove(index);
                return null;
            }

            return File.ReadAllBytes(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not read cached OpenStreetMap tile {Zoom}/{Column}/{Row}", index.Level, index.Col, index.Row);
            return null;
        }
    }

    string PathFor(TileIndex index) => Path.Combine(_directory.Value, index.Level.ToString(), index.Col.ToString(), $"{index.Row}.png");
}
