using Microsoft.Maui.Graphics;
using Traxxer2.Core.Mapping;
using Font = Microsoft.Maui.Graphics.Font;

namespace Traxxer2.Controls
{
    /// <summary>
    /// Draws a <see cref="MapScaleBar"/> in the bottom-left corner of its bounds: a horizontal scale line of exact
    /// length <see cref="MapScaleBar.WidthPixels"/> with short upward end ticks and the distance label above it, on a
    /// translucent theme-aware pill so it stays legible over both light and dark map tiles.
    /// </summary>
    public sealed class ScaleBarDrawable : IDrawable
    {
        const float PaddingX = 8;
        const float PaddingTop = 4;
        const float PaddingBottom = 6;
        const float CornerRadius = 6;
        const float FontSize = 12;
        const float LabelGap = 2;
        const float TickHeight = 5;
        const float StrokeWidth = 2;

        public MapScaleBar ScaleBar { get; set; } = MapScaleBar.Empty;

        public bool IsDark { get; set; }

        public void Draw(ICanvas canvas, RectF dirtyRect)
        {
            if (!ScaleBar.HasData || dirtyRect.Width <= 0 || dirtyRect.Height <= 0)
                return;

            var font = Font.DefaultBold;
            var textSize = canvas.GetStringSize(ScaleBar.Label, font, FontSize);
            var labelHeight = Math.Max(textSize.Height, FontSize + 2);

            var barWidth = (float)ScaleBar.WidthPixels;
            var contentWidth = Math.Max(barWidth, textSize.Width);
            var pillWidth = contentWidth + 2 * PaddingX;
            var pillHeight = PaddingTop + labelHeight + LabelGap + TickHeight + PaddingBottom;

            var left = 0f;
            var top = Math.Max(0, dirtyRect.Height - pillHeight);

            var background = IsDark ? Color.FromArgb("#202020").WithAlpha(0.8f) : Colors.White.WithAlpha(0.8f);
            var ink = IsDark ? Colors.White : Color.FromArgb("#212121");

            canvas.SaveState();

            canvas.FillColor = background;
            canvas.FillRoundedRectangle(left, top, pillWidth, pillHeight, CornerRadius);

            var barLeft = left + PaddingX;
            var barRight = barLeft + barWidth;
            var barY = top + pillHeight - PaddingBottom;
            var tickTop = barY - TickHeight;

            var path = new PathF();
            path.MoveTo(barLeft, tickTop);
            path.LineTo(barLeft, barY);
            path.LineTo(barRight, barY);
            path.LineTo(barRight, tickTop);

            canvas.StrokeColor = ink;
            canvas.StrokeSize = StrokeWidth;
            canvas.StrokeLineCap = LineCap.Square;
            canvas.StrokeLineJoin = LineJoin.Miter;
            canvas.DrawPath(path);

            var labelBoxWidth = textSize.Width <= barWidth ? barWidth : textSize.Width;
            var labelAlignment = textSize.Width <= barWidth ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            canvas.Font = font;
            canvas.FontSize = FontSize;
            canvas.FontColor = ink;
            canvas.DrawString(
                ScaleBar.Label,
                barLeft,
                top + PaddingTop,
                labelBoxWidth,
                labelHeight,
                labelAlignment,
                VerticalAlignment.Center);

            canvas.RestoreState();
        }
    }
}
