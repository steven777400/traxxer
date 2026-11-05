using Traxxer2.Core.Abstractions;
using Traxxer2.Core.Export;
using Traxxer2.Core.Tracking;
using Traxxer2.Core.ViewModels;

namespace Traxxer2.Services;

/// <summary>
/// <see cref="IWalkExportService"/> that writes the export to the app's cache directory and hands it to the share
/// sheet, or saves the image to the photo library.
/// </summary>
public sealed class WalkExportService(IWalkImageRenderer renderer, IPhotoLibrary photos) : IWalkExportService
{
    public async Task ShareGpxAsync(WalkSummary walk)
    {
        var path = Path.Combine(FileSystem.CacheDirectory, FileName(walk, ".gpx"));
        await File.WriteAllTextAsync(path, GpxWriter.Write(walk));

        await Share.Default.RequestAsync(new ShareFileRequest
        {
            Title = Title(walk),
            File = new ShareFile(path, "application/gpx+xml"),
        });
    }

    public async Task ShareImageAsync(WalkSummary walk, WalkDetailSummary detail)
    {
        var png = await renderer.RenderPngAsync(walk, detail);
        var path = Path.Combine(FileSystem.CacheDirectory, FileName(walk, ".png"));
        await File.WriteAllBytesAsync(path, png);

        await Share.Default.RequestAsync(new ShareFileRequest
        {
            Title = Title(walk),
            File = new ShareFile(path, "image/png"),
        });
    }

    public async Task SaveImageAsync(WalkSummary walk, WalkDetailSummary detail)
    {
        var png = await renderer.RenderPngAsync(walk, detail);
        await photos.SavePngAsync(png, FileName(walk, ".png"));
    }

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
