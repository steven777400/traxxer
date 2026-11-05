using Android.Content;
using Android.Provider;
using Traxxer2.Core.Abstractions;

namespace Traxxer2.Services;

/// <summary>Saves pictures to Pictures/Traxxer2 through MediaStore; needs no storage permission on Android 10+.</summary>
public sealed class AndroidPhotoLibrary : IPhotoLibrary
{
    const string Album = "Traxxer2";

    public async Task SavePngAsync(byte[] png, string fileName)
    {
        ArgumentNullException.ThrowIfNull(png);

        var resolver = Platform.AppContext.ContentResolver
            ?? throw new InvalidOperationException("The photo library is not available.");

        var values = new ContentValues();
        values.Put(MediaStore.IMediaColumns.DisplayName, fileName);
        values.Put(MediaStore.IMediaColumns.MimeType, "image/png");
        values.Put(MediaStore.IMediaColumns.RelativePath, $"{Android.OS.Environment.DirectoryPictures}/{Album}");
        values.Put(MediaStore.IMediaColumns.IsPending, 1);

        var collection = MediaStore.Images.Media.GetContentUri(MediaStore.VolumeExternalPrimary)
            ?? throw new InvalidOperationException("The photo library is not available.");
        var uri = resolver.Insert(collection, values)
            ?? throw new IOException("The picture could not be created in the photo library.");

        try
        {
            await using (var stream = resolver.OpenOutputStream(uri)
                ?? throw new IOException("The picture could not be written to the photo library."))
            {
                await stream.WriteAsync(png);
            }

            var done = new ContentValues();
            done.Put(MediaStore.IMediaColumns.IsPending, 0);
            resolver.Update(uri, done, null, null);
        }
        catch
        {
            resolver.Delete(uri, null, null);
            throw;
        }
    }
}
