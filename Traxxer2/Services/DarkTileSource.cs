using BruTile;
using BruTile.Predefined;
using BruTile.Web;
using SkiaSharp;

namespace Traxxer2.Services;

/// <summary>
/// OpenStreetMap tiles recolored for dark mode: each downloaded tile has its brightness inverted while its hues are
/// kept (the CSS <c>invert(100%) hue-rotate(180deg)</c> trick), so land turns dark gray, water stays blue and parks
/// stay green, with a little contrast taken off so the map is not pure black.
/// </summary>
public sealed class DarkTileSource : HttpTileSource
{
    const string UrlFormatter = "https://tile.openstreetmap.org/{z}/{x}/{y}.png";

    // Row-major 4x5 color matrix (R, G, B, A, offset per output channel, offsets normalized to 0..1): brightness
    // inverted around the hue axis, then scaled by 0.9 around mid-gray.
    static readonly float[] DarkMatrix =
    [
        0.5166f, -1.2870f, -0.1296f, 0, 0.95f,
        -0.3834f, -0.3870f, -0.1296f, 0, 0.95f,
        -0.3834f, -1.2870f, 0.7704f, 0, 0.95f,
        0, 0, 0, 1, 0,
    ];

    public DarkTileSource(string userAgent)
        : base(
            new GlobalSphericalMercator(),
            UrlFormatter,
            name: "OpenStreetMap (dark)",
            attribution: new Attribution("© OpenStreetMap contributors", "https://www.openstreetmap.org/copyright"),
            configureHttpRequestMessage: request => request.Headers.TryAddWithoutValidation("User-Agent", userAgent))
    {
    }

    public override async Task<byte[]?> GetTileAsync(HttpClient httpClient, TileInfo tileInfo, CancellationToken? cancellationToken = null)
    {
        var tile = await base.GetTileAsync(httpClient, tileInfo, cancellationToken).ConfigureAwait(false);
        return tile is null ? null : Darken(tile);
    }

    /// <summary>Returns <paramref name="tile"/> recolored for dark mode, or unchanged if it cannot be decoded.</summary>
    static byte[] Darken(byte[] tile)
    {
        using var source = SKBitmap.Decode(tile);
        if (source is null)
            return tile;

        using var target = new SKBitmap(source.Width, source.Height);
        using (var canvas = new SKCanvas(target))
        using (var filter = SKColorFilter.CreateColorMatrix(DarkMatrix))
        using (var paint = new SKPaint { ColorFilter = filter })
        {
            canvas.DrawBitmap(source, 0, 0, paint);
        }

        using var image = SKImage.FromBitmap(target);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}
