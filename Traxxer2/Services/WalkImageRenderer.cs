using System.Globalization;
using System.Text;
using BruTile;
using BruTile.Cache;
using SkiaSharp;
using Svg.Skia;
using Traxxer2.Core.Abstractions;
using Traxxer2.Core.Export;
using Traxxer2.Core.Mapping;
using Traxxer2.Core.Tracking;
using Traxxer2.Core.ViewModels;

namespace Traxxer2.Services;

/// <summary>
/// Draws a walk as a PNG without using the screen: OpenStreetMap tiles fitted to the route with the route on top,
/// then a band with the title, date, elevation graph and stats. Tiles that fail to load within
/// <see cref="TileTimeout"/> are left blank rather than failing the export.
/// </summary>
public sealed class WalkImageRenderer(HttpClient http, IPersistentCache<byte[]> tileCache) : IWalkImageRenderer
{
    const int ImageWidth = 1080;
    const int MapHeight = 1080;
    const int BandHeight = 600;
    const int TitleLineHeight = 64;
    const int TileSize = 256;
    const double MaxZoom = 18;
    const double FitMarginFraction = 0.15;
    const float Padding = 48;
    const float RouteWidth = 8;
    const float GapWidthFraction = 0.6f;
    const float FlagSize = 64;
    static readonly TimeSpan TileTimeout = TimeSpan.FromSeconds(15);

    static readonly SKColor RouteColor = new(33, 150, 243);
    static readonly SKColor GapColor = new(128, 128, 128);
    static readonly SKColor TextColor = new(33, 33, 33);
    static readonly SKColor SecondaryTextColor = new(117, 117, 117);
    static readonly SKColor MapBackground = new(229, 227, 223);

    public async Task<byte[]> RenderPngAsync(WalkSummary walk, WalkDetailSummary detail, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(walk);
        ArgumentNullException.ThrowIfNull(detail);

        var view = MapView.Fit(walk.Points, ImageWidth, MapHeight);
        var tiles = await FetchTilesAsync(view, cancellationToken);

        try
        {
            // The image shows only the day of the walk, not the time it started.
            var dateText = walk.StartedAt.ToLocalTime().ToString("ddd, MMM d, yyyy", CultureInfo.CurrentCulture);
            var titleText = detail.HasName ? detail.Name! : dateText;
            var maxTextWidth = ImageWidth - 2 * Padding;

            using var bold = SKTypeface.FromFamilyName("sans-serif", SKFontStyle.Bold);
            using var regular = SKTypeface.FromFamilyName("sans-serif", SKFontStyle.Normal);
            using var titleFont = new SKFont(bold, 52);

            var titleLines = TextWrapper.Wrap(titleText, maxTextWidth, s => MeasureWithFallback(s, titleFont));
            var titleLineHeight = Math.Max(TitleLineHeight, (int)MathF.Ceiling(titleFont.Spacing));
            var extraTitleHeight = Math.Max(0, titleLines.Count - 1) * titleLineHeight;
            var bandHeight = BandHeight + extraTitleHeight;

            var info = new SKImageInfo(ImageWidth, MapHeight + bandHeight);
            using var surface = SKSurface.Create(info);
            var canvas = surface.Canvas;
            canvas.Clear(SKColors.White);

            DrawMap(canvas, view, tiles, walk.Points, walk.ResumeIndexes, walk.Stops, UTurnDetector.Find(walk.Points, walk.Stops));
            DrawBand(canvas, detail, MapHeight, bandHeight, bold, regular, titleFont, titleLines, titleLineHeight, dateText);

            using var image = surface.Snapshot();
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            return data.ToArray();
        }
        finally
        {
            foreach (var tile in tiles)
                tile.Bitmap?.Dispose();
        }
    }

    async Task<List<Tile>> FetchTilesAsync(MapView view, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TileTimeout);

        var tiles = view.VisibleTiles().ToList();
        var count = 1 << view.TileZoom;
        await Task.WhenAll(tiles.Select(async tile =>
        {
            try
            {
                var x = ((tile.X % count) + count) % count;
                var index = new TileIndex(x, tile.Y, view.TileZoom);
                var bytes = tileCache.Find(index);
                if (bytes is null)
                {
                    bytes = await http.GetByteArrayAsync(
                        $"https://tile.openstreetmap.org/{view.TileZoom}/{x}/{tile.Y}.png", timeout.Token);
                    tileCache.Add(index, bytes);
                }

                tile.Bitmap = SKBitmap.Decode(bytes);
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }
        }));

        return tiles;
    }

    static void DrawMap(
        SKCanvas canvas,
        MapView view,
        List<Tile> tiles,
        IReadOnlyList<Location> points,
        IReadOnlyList<int> resumeIndexes,
        IReadOnlyList<WalkStop> stops,
        IReadOnlyList<Location> uTurns)
    {
        canvas.Save();
        canvas.ClipRect(new SKRect(0, 0, ImageWidth, MapHeight));
        canvas.Clear(MapBackground);

        using (var tilePaint = new SKPaint())
        {
            foreach (var tile in tiles)
            {
                if (tile.Bitmap is null)
                    continue;

                canvas.DrawBitmap(tile.Bitmap, view.TileRect(tile.X, tile.Y), tilePaint);
            }
        }

        if (points.Count >= 2)
        {
            var sections = TrackSections.Split(points, resumeIndexes);

            using var routePaint = new SKPaint
            {
                Color = RouteColor,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = RouteWidth,
                StrokeCap = SKStrokeCap.Round,
                StrokeJoin = SKStrokeJoin.Round,
                IsAntialias = true,
            };

            // The gaps are not walked: they are dashed, gray and thinner, as on the map in the app.
            using var gapDash = SKPathEffect.CreateDash([RouteWidth * 2, RouteWidth * 1.5f], 0);
            using var gapPaint = new SKPaint
            {
                Color = GapColor,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = RouteWidth * GapWidthFraction,
                StrokeCap = SKStrokeCap.Butt,
                IsAntialias = true,
                PathEffect = gapDash,
            };

            foreach (var walked in sections.Walked)
            {
                if (walked.Count < 2)
                    continue;

                using var path = ToPath(view, walked);
                canvas.DrawPath(path, routePaint);
            }

            foreach (var gap in sections.Gaps)
            {
                using var path = ToPath(view, gap);
                canvas.DrawPath(path, gapPaint);
            }
        }

        DrawCenteredIcons(canvas, view, FlagIcons.StopResource, stops.Select(stop => stop.Location).ToList());
        DrawCenteredIcons(canvas, view, FlagIcons.UTurnResource, uTurns);
        DrawFlags(canvas, view, points);
        DrawAttribution(canvas);
        canvas.Restore();
    }

    static SKPath ToPath(MapView view, IReadOnlyList<Location> points)
    {
        var path = new SKPath();
        path.MoveTo(view.ToPixel(points[0]));
        for (var i = 1; i < points.Count; i++)
            path.LineTo(view.ToPixel(points[i]));

        return path;
    }

    /// <summary>
    /// Draws an icon centered on each location: the pause icon where the user stood still, or the U-turn icon where
    /// the track turned back on itself. Both go under the flags.
    /// </summary>
    static void DrawCenteredIcons(SKCanvas canvas, MapView view, string resource, IReadOnlyList<Location> locations)
    {
        if (locations.Count == 0)
            return;

        using var stream = FlagIcons.Open(resource);
        using var svg = new SKSvg();
        if (svg.Load(stream) is not { } picture)
            return;

        var scale = FlagSize / (float)FlagIcons.Size;
        foreach (var location in locations)
        {
            var center = view.ToPixel(location);
            canvas.Save();
            canvas.Translate(center.X - FlagSize / 2, center.Y - FlagSize / 2);
            canvas.Scale(scale);
            canvas.DrawPicture(picture);
            canvas.Restore();
        }
    }

    /// <summary>
    /// Draws the start flag on the first point and the finish flag on the last. When the two would overlap the finish
    /// flag hangs upside down from its point, so both stay on their exact points and can be seen.
    /// </summary>
    static void DrawFlags(SKCanvas canvas, MapView view, IReadOnlyList<Location> points)
    {
        if (points.Count < 2)
            return;

        var scale = FlagSize / (float)FlagIcons.Size;
        var start = view.ToPixel(points[0]);
        var end = view.ToPixel(points[^1]);
        var hang = FlagPlacement.Overlaps((start.X, start.Y), (end.X, end.Y), FlagSize, FlagSize);

        DrawFlag(canvas, FlagIcons.StartResource, start, scale, hanging: false);
        DrawFlag(canvas, hang ? FlagIcons.HangingFinishResource : FlagIcons.FinishResource, end, scale, hang);
    }

    static void DrawFlag(SKCanvas canvas, string resource, SKPoint anchor, float scale, bool hanging)
    {
        using var stream = FlagIcons.Open(resource);
        using var svg = new SKSvg();
        if (svg.Load(stream) is not { } picture)
            return;

        canvas.Save();
        // The foot of the pole goes on the anchor: the bottom of an upright flag, the top of a hanging one.
        canvas.Translate(anchor.X - (float)FlagIcons.PoleX * scale, hanging ? anchor.Y : anchor.Y - FlagSize);
        canvas.Scale(scale);
        canvas.DrawPicture(picture);
        canvas.Restore();
    }

    static void DrawAttribution(SKCanvas canvas)
    {
        const string text = "© OpenStreetMap contributors";
        using var font = new SKFont(SKTypeface.Default, 24);
        var width = font.MeasureText(text);
        var box = new SKRect(ImageWidth - width - 24, MapHeight - 44, ImageWidth, MapHeight);

        using var background = new SKPaint { Color = SKColors.White.WithAlpha(200) };
        canvas.DrawRect(box, background);

        using var paint = new SKPaint { Color = TextColor, IsAntialias = true };
        canvas.DrawText(text, ImageWidth - 12, MapHeight - 14, SKTextAlign.Right, font, paint);
    }

    static void DrawBand(
        SKCanvas canvas,
        WalkDetailSummary detail,
        float top,
        int bandHeight,
        SKTypeface bold,
        SKTypeface regular,
        SKFont titleFont,
        IReadOnlyList<string> titleLines,
        int titleLineHeight,
        string dateText)
    {
        using var dateFont = new SKFont(regular, 34);
        using var labelFont = new SKFont(regular, 32);
        using var valueFont = new SKFont(bold, 48);
        using var text = new SKPaint { Color = TextColor, IsAntialias = true };
        using var secondary = new SKPaint { Color = SecondaryTextColor, IsAntialias = true };

        var maxTextWidth = ImageWidth - 2 * Padding;
        var extraTitleHeight = bandHeight - BandHeight;
        var y = top + Padding + 48;
        for (var i = 0; i < titleLines.Count; i++)
        {
            if (i > 0)
                y += titleLineHeight;

            DrawTextWithFallback(canvas, titleLines[i], Padding, y, titleFont, text);
        }

        if (detail.HasName)
        {
            y += 50;
            DrawTextWithFallback(canvas, Ellipsize(dateText, dateFont, maxTextWidth), Padding, y, dateFont, secondary);
        }

        var graphTop = top + 190 + extraTitleHeight;
        var graph = new SKRect(Padding, graphTop, ImageWidth - Padding, graphTop + 200);
        if (detail.HasElevation)
            DrawElevation(canvas, detail, graph, labelFont, secondary);

        var labelY = top + bandHeight - Padding - 64;
        var valueY = top + bandHeight - Padding;
        string[] labels = ["Length", "Time", "Avg speed"];
        string[] values = [detail.LengthText, detail.TimeText, detail.SpeedText];
        var columnWidth = (ImageWidth - 2 * Padding) / 3;
        for (var i = 0; i < 3; i++)
        {
            var x = Padding + columnWidth * (i + 0.5f);
            canvas.DrawText(labels[i], x, labelY, SKTextAlign.Center, labelFont, secondary);
            canvas.DrawText(values[i], x, valueY, SKTextAlign.Center, valueFont, text);
        }
    }

    static void DrawElevation(SKCanvas canvas, WalkDetailSummary detail, SKRect area, SKFont labelFont, SKPaint labelPaint)
    {
        var profile = detail.Elevation;
        var samples = profile.Samples;

        var labelWidth = Math.Max(labelFont.MeasureText(detail.MaxElevationText), labelFont.MeasureText(detail.MinElevationText));
        var plot = new SKRect(area.Left + labelWidth + 16, area.Top + 8, area.Right, area.Bottom - 8);

        var range = Math.Max(profile.MaxMeters - profile.MinMeters, 1);
        var distance = Math.Max(profile.TotalDistanceMeters, 1);
        var startDistance = samples[0].DistanceMeters;

        SKPoint ToPoint(ElevationSample sample) => new(
            plot.Left + (float)((sample.DistanceMeters - startDistance) / distance) * plot.Width,
            plot.Bottom - (float)((sample.ElevationMeters - profile.MinMeters) / range) * plot.Height);

        using var line = new SKPath();
        line.MoveTo(ToPoint(samples[0]));
        for (var i = 1; i < samples.Count; i++)
            line.LineTo(ToPoint(samples[i]));

        using var fill = new SKPath(line);
        fill.LineTo(ToPoint(samples[^1]).X, plot.Bottom);
        fill.LineTo(ToPoint(samples[0]).X, plot.Bottom);
        fill.Close();

        using var fillPaint = new SKPaint { Color = RouteColor.WithAlpha(60), Style = SKPaintStyle.Fill, IsAntialias = true };
        using var linePaint = new SKPaint
        {
            Color = RouteColor,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 4,
            StrokeJoin = SKStrokeJoin.Round,
            IsAntialias = true,
        };
        canvas.DrawPath(fill, fillPaint);
        canvas.DrawPath(line, linePaint);

        canvas.DrawText(detail.MaxElevationText, area.Left, plot.Top + labelFont.Size * 0.8f, SKTextAlign.Left, labelFont, labelPaint);
        canvas.DrawText(detail.MinElevationText, area.Left, plot.Bottom, SKTextAlign.Left, labelFont, labelPaint);
    }

    static string Ellipsize(string value, SKFont font, float maxWidth)
    {
        if (MeasureWithFallback(value, font) <= maxWidth)
            return value;

        for (var length = value.Length - 1; length > 0; length--)
        {
            if (char.IsLowSurrogate(value[length]))
                continue;

            var candidate = value[..length].TrimEnd() + "…";
            if (MeasureWithFallback(candidate, font) <= maxWidth)
                return candidate;
        }

        return "…";
    }

    /// <summary>
    /// Draws left-aligned text, switching to a system font that has the glyph for characters the font lacks
    /// (such as the arrow in "Elm Street → Main Street"), which would otherwise be drawn as a box.
    /// </summary>
    static void DrawTextWithFallback(SKCanvas canvas, string value, float x, float y, SKFont font, SKPaint paint)
    {
        foreach (var (run, runFont) in FontRuns(value, font))
        {
            using (runFont == font ? null : runFont)
            {
                canvas.DrawText(run, x, y, SKTextAlign.Left, runFont, paint);
                x += runFont.MeasureText(run);
            }
        }
    }

    static float MeasureWithFallback(string value, SKFont font)
    {
        var width = 0f;
        foreach (var (run, runFont) in FontRuns(value, font))
        {
            using (runFont == font ? null : runFont)
                width += runFont.MeasureText(run);
        }

        return width;
    }

    /// <summary>Splits <paramref name="value"/> into runs that can each be drawn with one font. Fallback fonts must be disposed by the caller.</summary>
    static IEnumerable<(string Run, SKFont Font)> FontRuns(string value, SKFont font)
    {
        var primary = font.Typeface ?? SKTypeface.Default;
        var builder = new StringBuilder();
        SKTypeface? current = null;

        foreach (var rune in value.EnumerateRunes())
        {
            var typeface = primary.ContainsGlyph(rune.Value)
                ? primary
                : SKFontManager.Default.MatchCharacter(primary.FamilyName, primary.FontStyle, null, rune.Value) ?? primary;

            if (current is not null && typeface.FamilyName != current.FamilyName && builder.Length > 0)
            {
                yield return (builder.ToString(), FontFor(current));
                builder.Clear();
            }

            current = typeface;
            builder.Append(rune.ToString());
        }

        if (builder.Length > 0 && current is not null)
            yield return (builder.ToString(), FontFor(current));

        SKFont FontFor(SKTypeface typeface) =>
            typeface == primary ? font : new SKFont(typeface, font.Size);
    }

    sealed class Tile(int x, int y)
    {
        public int X { get; } = x;
        public int Y { get; } = y;
        public SKBitmap? Bitmap { get; set; }
    }

    /// <summary>
    /// A Web Mercator view of the walk: world coordinates are normalized to 0..1, and <see cref="WorldPixels"/> is
    /// the width of the whole world in image pixels at the (fractional) zoom chosen to fit the route.
    /// </summary>
    sealed class MapView
    {
        double _left;
        double _top;
        int _width;
        int _height;

        public double WorldPixels { get; private set; }
        public int TileZoom { get; private set; }

        public static MapView Fit(IReadOnlyList<Location> points, int width, int height)
        {
            double minX = 0.5, maxX = 0.5, minY = 0.5, maxY = 0.5;
            if (points.Count > 0)
            {
                (minX, minY) = Normalize(points[0]);
                (maxX, maxY) = (minX, minY);
                foreach (var point in points)
                {
                    var (x, y) = Normalize(point);
                    minX = Math.Min(minX, x);
                    maxX = Math.Max(maxX, x);
                    minY = Math.Min(minY, y);
                    maxY = Math.Max(maxY, y);
                }
            }

            var spanX = (maxX - minX) * (1 + 2 * FitMarginFraction);
            var spanY = (maxY - minY) * (1 + 2 * FitMarginFraction);
            var maxWorld = TileSize * Math.Pow(2, MaxZoom);
            var world = Math.Min(
                spanX > 0 ? width / spanX : maxWorld,
                spanY > 0 ? height / spanY : maxWorld);
            world = Math.Clamp(world, TileSize, maxWorld);

            var zoom = Math.Log2(world / TileSize);
            var centerX = (minX + maxX) / 2;
            var centerY = (minY + maxY) / 2;

            return new MapView
            {
                WorldPixels = world,
                TileZoom = (int)Math.Clamp(Math.Ceiling(zoom - 1e-9), 0, MaxZoom),
                _left = centerX - width / 2.0 / world,
                _top = centerY - height / 2.0 / world,
                _width = width,
                _height = height,
            };
        }

        public IEnumerable<Tile> VisibleTiles()
        {
            var count = 1 << TileZoom;
            var firstX = (int)Math.Floor(_left * count);
            var lastX = (int)Math.Floor((_left + _width / WorldPixels) * count);
            var firstY = Math.Max(0, (int)Math.Floor(_top * count));
            var lastY = Math.Min(count - 1, (int)Math.Floor((_top + _height / WorldPixels) * count));

            for (var y = firstY; y <= lastY; y++)
                for (var x = firstX; x <= lastX; x++)
                    yield return new Tile(x, y);
        }

        public SKRect TileRect(int x, int y)
        {
            var count = 1 << TileZoom;
            var size = (float)(WorldPixels / count);
            var left = (float)((x / (double)count - _left) * WorldPixels);
            var top = (float)((y / (double)count - _top) * WorldPixels);
            return new SKRect(left, top, left + size, top + size);
        }

        public SKPoint ToPixel(Location location)
        {
            var (x, y) = Normalize(location);
            return new SKPoint((float)((x - _left) * WorldPixels), (float)((y - _top) * WorldPixels));
        }

        static (double X, double Y) Normalize(Location location)
        {
            var latitude = Math.Clamp(location.Latitude, -85.05112878, 85.05112878) * Math.PI / 180;
            var x = (location.Longitude + 180) / 360;
            var y = (1 - Math.Log(Math.Tan(latitude) + 1 / Math.Cos(latitude)) / Math.PI) / 2;
            return (x, y);
        }
    }
}
