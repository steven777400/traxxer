using BruTile;
using BruTile.Cache;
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

    // out = Lift + Gain * (1 - hueRotated(in))
    // Lift = 0.05 / Gain = 0.90 reproduces the previous look. Raise Lift for brighter tiles
    // and keep Lift + Gain <= 1 so highlights (labels, roads) don't clip.
/*
 * Lift	Gain	Land result
0.05	0.90	about 29/255 (original)
0.10	0.90	about 43/255
0.14	0.86	about 52/255 (proposed)
0.20	0.80	about 65/255
*/
const float Lift = 0.2f;
const float Gain = 0.9f;

static readonly float[] DarkMatrix = CreateDarkMatrix(Lift, Gain);

static float[] CreateDarkMatrix(float lift, float gain)
{
    // CSS hue-rotate(180deg), row-major 3x3 (each row sums to 1).
    ReadOnlySpan<float> hue =
    [
         -0.574f, 1.430f,  0.144f,
          0.426f, 0.430f,  0.144f,
          0.426f, 1.430f, -0.856f,
    ];

    var matrix = new float[20];
    for (var row = 0; row < 3; row++)
    {
        for (var col = 0; col < 3; col++)
            matrix[row * 5 + col] = -gain * hue[row * 3 + col];

        matrix[row * 5 + 4] = lift + gain; // offset = lift + gain, since out = (lift + gain) - gain * hue * in
    }

    matrix[18] = 1; // alpha passthrough
    return matrix;
}

public DarkTileSource(string userAgent, IPersistentCache<byte[]> persistentCache)
    : base(
        new GlobalSphericalMercator(),
        UrlFormatter,
        name: "OpenStreetMap (dark)",
        persistentCache: persistentCache,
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
