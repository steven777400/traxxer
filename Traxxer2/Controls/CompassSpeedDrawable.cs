namespace Traxxer2.Controls
{
    /// <summary>
    /// Draws the speed in large outlined digits at the centre of the map circle of the track-up compass (see
    /// <see cref="CompassRingDrawable"/>). Light theme: light digits with a dark outline; dark theme: dark digits with a
    /// light outline. Draws nothing while <see cref="SpeedText"/> is empty.
    /// </summary>
    /// <remarks>
    /// The graphics canvas cannot outline text, so the outline is the text drawn in the outline colour at several offsets
    /// around a circle, with the fill drawn once on top. Everything is drawn fully opaque; any translucency is applied to
    /// the whole view, so the overlapping passes do not show through each other.
    /// </remarks>
    public sealed class CompassSpeedDrawable : IDrawable
    {
        const float FontSizeToRadius = 0.5f;
        const float OutlineToFontSize = 0.07f;
        const float MinOutline = 2;
        const float LineHeightToFontSize = 1.5f;
        const int OutlinePasses = 16;

        public string SpeedText { get; set; } = string.Empty;

        public bool IsDark { get; set; }

        public void Draw(ICanvas canvas, RectF dirtyRect)
        {
            if (string.IsNullOrEmpty(SpeedText))
                return;

            var (cx, cy, radius) = CompassRingDrawable.MapCircle(dirtyRect.Width, dirtyRect.Height);
            if (radius <= 0)
                return;

            // Keep long numbers inside the map circle: each digit is about 0.6 em wide, so this limits the text to
            // 1.2 times the radius, which only matters beyond four digits.
            var fontSize = Math.Min(radius * FontSizeToRadius, radius * 2 / SpeedText.Length);
            var outline = Math.Max(MinOutline, fontSize * OutlineToFontSize);

            var fill = IsDark ? Color.FromArgb("#202020") : Colors.White;
            var outlineColor = IsDark ? Colors.White : Color.FromArgb("#212121");

            canvas.Font = Microsoft.Maui.Graphics.Font.DefaultBold;
            canvas.FontSize = fontSize;

            var width = radius * 2;
            var height = fontSize * LineHeightToFontSize;
            var left = cx - width / 2;
            var top = cy - height / 2;

            canvas.FontColor = outlineColor;
            for (var i = 0; i < OutlinePasses; i++)
            {
                var angle = i * 2 * Math.PI / OutlinePasses;
                var dx = outline * (float)Math.Cos(angle);
                var dy = outline * (float)Math.Sin(angle);
                canvas.DrawString(SpeedText, left + dx, top + dy, width, height, HorizontalAlignment.Center, VerticalAlignment.Center);
            }

            canvas.FontColor = fill;
            canvas.DrawString(SpeedText, left, top, width, height, HorizontalAlignment.Center, VerticalAlignment.Center);
        }
    }
}
