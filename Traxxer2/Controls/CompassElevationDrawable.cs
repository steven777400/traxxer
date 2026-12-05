using Microsoft.Maui.Graphics;
using Traxxer2.Core.Tracking;
using Font = Microsoft.Maui.Graphics.Font;

namespace Traxxer2.Controls
{
    /// <summary>
    /// Draws the current elevation and a recent-trend arrow (↗, ↘ or →) in large outlined style centred over the
    /// elevation graph while in track-up compass mode. Matches <see cref="CompassSpeedDrawable"/>: light fill with a
    /// dark outline in light theme, dark fill with a light outline in dark theme. Draws nothing while
    /// <see cref="ElevationText"/> is empty.
    /// </summary>
    /// <remarks>
    /// Everything is drawn fully opaque; any translucency is applied to the owning view so the outline passes and the
    /// arrow stroke/fill do not show through each other.
    /// </remarks>
    public sealed class CompassElevationDrawable : IDrawable
    {
        const float FontSizeToHeight = 0.45f;
        const float IconToFontSize = 0.68f;
        const float GapToFontSize = 0.22f;
        const float OutlineToFontSize = 0.07f;
        const float MinOutline = 2;
        const float LineHeightToFontSize = 1.5f;
        const float HorizontalPadding = 8;
        const int OutlinePasses = 16;

        /// <summary>The formatted current elevation to draw, e.g. "380 ft"; empty to draw nothing.</summary>
        public string ElevationText { get; set; } = string.Empty;

        /// <summary>The recent elevation trend; <see cref="ElevationTrend.None"/> omits the arrow.</summary>
        public ElevationTrend Trend { get; set; } = ElevationTrend.None;

        /// <summary>Selects the dark or light colors.</summary>
        public bool IsDark { get; set; }

        public void Draw(ICanvas canvas, RectF dirtyRect)
        {
            if (string.IsNullOrEmpty(ElevationText))
                return;

            var width = dirtyRect.Width;
            var height = dirtyRect.Height;
            if (width <= 0 || height <= 0)
                return;

            var font = Font.DefaultBold;
            var hasIcon = Trend != ElevationTrend.None;

            var fontSize = height * FontSizeToHeight;
            var textWidth = MeasureWidth(canvas, ElevationText, font, fontSize);
            var iconSize = hasIcon ? fontSize * IconToFontSize : 0;
            var gap = hasIcon ? fontSize * GapToFontSize : 0;
            var outline = Math.Max(MinOutline, fontSize * OutlineToFontSize);

            // Shrink to fit on narrow screens or very long elevation strings.
            var maxContentWidth = width - 2 * (HorizontalPadding + outline);
            var contentWidth = textWidth + gap + iconSize;
            if (maxContentWidth > 0 && contentWidth > maxContentWidth)
            {
                fontSize *= maxContentWidth / contentWidth;
                textWidth = MeasureWidth(canvas, ElevationText, font, fontSize);
                iconSize = hasIcon ? fontSize * IconToFontSize : 0;
                gap = hasIcon ? fontSize * GapToFontSize : 0;
                outline = Math.Max(MinOutline, fontSize * OutlineToFontSize);
                contentWidth = textWidth + gap + iconSize;
            }

            var fill = IsDark ? Color.FromArgb("#202020") : Colors.White;
            var outlineColor = IsDark ? Colors.White : Color.FromArgb("#212121");

            var cy = dirtyRect.Top + height / 2;
            var startX = dirtyRect.Left + (width - contentWidth) / 2;

            canvas.SaveState();

            DrawOutlinedText(canvas, font, fontSize, outline, fill, outlineColor, startX + textWidth / 2, cy, textWidth);

            if (hasIcon)
                DrawTrendArrow(canvas, Trend, startX + textWidth + gap + iconSize / 2, cy, iconSize, outline, fill, outlineColor);

            canvas.RestoreState();
        }

        static float MeasureWidth(ICanvas canvas, string text, IFont font, float fontSize)
        {
            var measured = canvas.GetStringSize(text, font, fontSize).Width;
            return measured > 0 ? measured : text.Length * fontSize * 0.6f;
        }

        void DrawOutlinedText(
            ICanvas canvas,
            IFont font,
            float fontSize,
            float outline,
            Color fill,
            Color outlineColor,
            float centerX,
            float centerY,
            float textWidth)
        {
            canvas.Font = font;
            canvas.FontSize = fontSize;

            // Extra width around the measured text keeps DrawString from ever clipping or wrapping bold glyphs.
            var boxWidth = textWidth + fontSize;
            var boxHeight = fontSize * LineHeightToFontSize;
            var left = centerX - boxWidth / 2;
            var top = centerY - boxHeight / 2;

            canvas.FontColor = outlineColor;
            for (var i = 0; i < OutlinePasses; i++)
            {
                var angle = i * 2 * Math.PI / OutlinePasses;
                var dx = outline * (float)Math.Cos(angle);
                var dy = outline * (float)Math.Sin(angle);
                canvas.DrawString(ElevationText, left + dx, top + dy, boxWidth, boxHeight, HorizontalAlignment.Center, VerticalAlignment.Center);
            }

            canvas.FontColor = fill;
            canvas.DrawString(ElevationText, left, top, boxWidth, boxHeight, HorizontalAlignment.Center, VerticalAlignment.Center);
        }

        static void DrawTrendArrow(
            ICanvas canvas,
            ElevationTrend trend,
            float cx,
            float cy,
            float size,
            float outline,
            Color fill,
            Color outlineColor)
        {
            var angleRadians = trend switch
            {
                ElevationTrend.Up => -Math.PI / 4,
                ElevationTrend.Down => Math.PI / 4,
                _ => 0,
            };

            var r = size * 0.45f;
            var shaftHalf = size * 0.12f;
            var headHalf = size * 0.34f;
            var headBase = r * 0.05f;

            var cos = (float)Math.Cos(angleRadians);
            var sin = (float)Math.Sin(angleRadians);

            PointF Transform(float x, float y) => new(cx + x * cos - y * sin, cy + x * sin + y * cos);

            var arrow = new PathF();
            arrow.MoveTo(Transform(-r, -shaftHalf));
            arrow.LineTo(Transform(headBase, -shaftHalf));
            arrow.LineTo(Transform(headBase, -headHalf));
            arrow.LineTo(Transform(r, 0));
            arrow.LineTo(Transform(headBase, headHalf));
            arrow.LineTo(Transform(headBase, shaftHalf));
            arrow.LineTo(Transform(-r, shaftHalf));
            arrow.Close();

            // Stroke at 2x outline width first so half extends outward as a uniform outline, then fill over the inner half.
            canvas.StrokeColor = outlineColor;
            canvas.StrokeSize = outline * 2;
            canvas.StrokeLineJoin = LineJoin.Round;
            canvas.StrokeLineCap = LineCap.Round;
            canvas.DrawPath(arrow);

            canvas.FillColor = fill;
            canvas.FillPath(arrow);
        }
    }
}
