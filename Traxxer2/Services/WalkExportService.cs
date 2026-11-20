using Traxxer2.Core.Abstractions;
using Traxxer2.Core.Export;
using Traxxer2.Core.Tracking;
using Traxxer2.Core.ViewModels;

namespace Traxxer2.Services;

/// <summary>
/// <see cref="IWalkExportService"/> that writes the export to the app's cache directory and hands it to the share
/// sheet, or saves the image to the photo library. Drawing and file access run on the thread pool, never on the caller's
/// (UI) thread.
/// </summary>
public sealed class WalkExportService(IWalkImageRenderer renderer, IPhotoLibrary photos) : IWalkExportService
{
    public async Task ShareGpxAsync(WalkSummary walk)
    {
        var path = await WriteToCacheAsync(FileName(walk, ".gpx"), file => File.WriteAllTextAsync(file, GpxWriter.Write(walk)));

        await ShareFileAsync(new ShareFileRequest
        {
            Title = Title(walk),
            File = new ShareFile(path, "application/gpx+xml"),
        });
    }

    public async Task ShareImageAsync(WalkSummary walk, WalkDetailSummary detail)
    {
        var png = await RenderPngAsync(walk, detail);
        var path = await WriteToCacheAsync(FileName(walk, ".png"), file => File.WriteAllBytesAsync(file, png));

        await ShareFileAsync(new ShareFileRequest
        {
            Title = Title(walk),
            File = new ShareFile(path, "image/png"),
        });
    }

    public async Task SaveImageAsync(WalkSummary walk, WalkDetailSummary detail)
    {
        var png = await RenderPngAsync(walk, detail);
        await Task.Run(() => photos.SavePngAsync(png, FileName(walk, ".png")));
    }

    // Drawing the image (which also reads cached map tiles from disk) is slow enough to stall the UI thread.
    Task<byte[]> RenderPngAsync(WalkSummary walk, WalkDetailSummary detail) =>
        Task.Run(() => renderer.RenderPngAsync(walk, detail));

    // Finding the cache directory touches the disk on Android, as does writing the file, so both stay off the UI thread.
    static Task<string> WriteToCacheAsync(string fileName, Func<string, Task> write) =>
        Task.Run(async () =>
        {
            var path = Path.Combine(FileSystem.CacheDirectory, fileName);
            await write(path);
            return path;
        });

    // On Android the share sheet first copies the file to a location other apps can read, on the calling thread, then
    // starts the chooser as a new task, which works from any thread. Other platforms must show it from the UI thread.
    static Task ShareFileAsync(ShareFileRequest request) =>
#if ANDROID
        Task.Run(() => Share.Default.RequestAsync(request));
#else
        Share.Default.RequestAsync(request);
#endif

    static string Title(WalkSummary walk) => string.IsNullOrWhiteSpace(walk.Name) ? "Walk" : walk.Name;

    /// <summary>
    /// A file name made from the walk's date and name. Only letters, digits and a few plain punctuation marks are
    /// kept; arrows (as in "Elm Street → Main Street") become "to" and anything else becomes a space.
    /// </summary>
    static string FileName(WalkSummary walk, string extension)
    {
        var date = walk.StartedAt.ToLocalTime().ToString("yyyy-MM-dd HHmm");
        var name = string.IsNullOrWhiteSpace(walk.Name) ? "Walk" : walk.Name;

        var builder = new System.Text.StringBuilder();
        foreach (var c in name)
        {
            if (char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '\'' or ',' or '&')
                builder.Append(c);
            else if (c is '→' or '←' or '↔' or '⇄' or '⇆')
                builder.Append(" to ");
            else
                builder.Append(' ');
        }

        var safeName = string.Join(' ', builder.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (safeName.Length > 60)
            safeName = safeName[..60].Trim();
        if (safeName.Length == 0)
            safeName = "Walk";

        return $"{date} {safeName}{extension}";
    }
}
