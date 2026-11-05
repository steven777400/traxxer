namespace Traxxer2.Core.Abstractions;

/// <summary>The device's photo library.</summary>
public interface IPhotoLibrary
{
    /// <summary>Saves <paramref name="png"/> as a new picture named <paramref name="fileName"/>.</summary>
    Task SavePngAsync(byte[] png, string fileName);
}
