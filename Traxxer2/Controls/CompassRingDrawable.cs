namespace Traxxer2.Controls
{
    /// <summary>
    /// Draws the track-up compass: everything outside the map circle is filled, then a ring with ticks and the eight
    /// compass points is drawn around the circle, turned so <see cref="Bearing"/> is at the top. A fixed marker at
    /// 12 o'clock shows the direction of travel.
    /// </summary>
    public sealed class CompassRingDrawable : IDrawable
    {
        const float RingWidth = 36;
        const float Margin = 20;
        const float CardinalPointLength = 16;
        const float CardinalPointHalfWidth = 9;
        const float IntercardinalPointLength = 9;
        const float IntercardinalPointHalfWidth = 6;

        static readonly string[] PointLabels = ["N", "NE", "E", "SE", "S", "SW", "W", "NW"];

        public double Bearing { get; set; }

        public bool IsDark { get; set; }

        /// <summary>The circle in which the map shows, for a control of the given size.</summary>
        public static (float CenterX, float CenterY, float Radius) MapCircle(double width, double height)
        {
            var outer = (float)Math.Min(width, height) / 2 - Margin;
            return ((float)width / 2, (float)height / 2, Math.Max(0, outer - RingWidth));
        }

        public void Draw(ICanvas canvas, RectF dirtyRect)
        {
            var (cx, cy, inner) = MapCircle(dirtyRect.Width, dirtyRect.Height);
            if (inner <= 0)
                return;

            var outer = inner + RingWidth;
            var background = IsDark ? Color.FromArgb("#202020") : Colors.White;
            var ring = IsDark ? Color.FromArgb("#303030") : Color.FromArgb("#ECEFF1");
            var ink = IsDark ? Colors.White : Color.FromArgb("#212121");
            var accent = Color.FromArgb("#D32F2F");

            // Mask: one thick stroke from the map circle out past the farthest corner, so the map shows only inside
            // the circle. Strokes avoid relying on even-odd path filling, which is not honoured on every platform.
            var farthest = (float)Math.Sqrt(cx * cx + cy * cy) + 2;
            DrawAnnulus(canvas, cx, cy, inner, farthest, background);

            // Ring band.
            DrawAnnulus(canvas, cx, cy, inner, outer, ring);

            canvas.StrokeColor = ink;
            canvas.StrokeSize = 2;
            canvas.DrawCircle(cx, cy, inner);
            canvas.DrawCircle(cx, cy, outer);

            // Compass rose points sticking out of the ring: large at the cardinals, small in between.
            for (var i = 0; i < PointLabels.Length; i++)
            {
                var isCardinal = i % 2 == 0;
                var length = isCardinal ? CardinalPointLength : IntercardinalPointLength;
                var halfWidth = isCardinal ? CardinalPointHalfWidth : IntercardinalPointHalfWidth;
                var halfAngle = halfWidth / outer * 180 / Math.PI;
                var (tx, ty) = Polar(cx, cy, outer + length, i * 45);
                var (lx, ly) = Polar(cx, cy, outer - 1, i * 45 - halfAngle);
                var (rx, ry) = Polar(cx, cy, outer - 1, i * 45 + halfAngle);

                var point = new PathF();
                point.MoveTo(tx, ty);
                point.LineTo(lx, ly);
                point.LineTo(rx, ry);
                point.Close();
                canvas.FillColor = i == 0 ? accent : ink;
                canvas.FillPath(point);
            }

            // Ticks every 5 degrees, longer every 45.
            for (var degrees = 0; degrees < 360; degrees += 5)
            {
                var major = degrees % 45 == 0;
                var length = major ? 10f : degrees % 15 == 0 ? 6f : 3f;
                var (sx, sy) = Polar(cx, cy, inner, degrees);
                var (ex, ey) = Polar(cx, cy, inner + length, degrees);
                canvas.StrokeSize = major ? 2 : 1;
                canvas.StrokeColor = degrees == 0 ? accent : ink;
                canvas.DrawLine(sx, sy, ex, ey);
            }

            // Compass point labels, upright, centred in the outer part of the band.
            var labelRadius = inner + RingWidth * 0.62f;
            for (var i = 0; i < PointLabels.Length; i++)
            {
                var isCardinal = i % 2 == 0;
                var (lx, ly) = Polar(cx, cy, labelRadius, i * 45);
                canvas.FontColor = i == 0 ? accent : ink;
                canvas.Font = isCardinal ? Microsoft.Maui.Graphics.Font.DefaultBold : Microsoft.Maui.Graphics.Font.Default;
                canvas.FontSize = isCardinal ? 15 : 11;
                canvas.DrawString(PointLabels[i], lx - 20, ly - 10, 40, 20, HorizontalAlignment.Center, VerticalAlignment.Center);
            }

            // Fixed direction-of-travel marker at 12 o'clock, pointing into the map.
            var marker = new PathF();
            marker.MoveTo(cx, cy - inner + 12);
            marker.LineTo(cx - 9, cy - outer - 2);
            marker.LineTo(cx + 9, cy - outer - 2);
            marker.Close();
            canvas.FillColor = Color.FromArgb("#2196F3");
            canvas.FillPath(marker);
            canvas.StrokeColor = background;
            canvas.StrokeSize = 1.5f;
            canvas.DrawPath(marker);

            // The compass mask covers Mapsui's attribution, so redraw it over the masked area where it remains visible.
            const float attributionWidth = 190;
            const float attributionHeight = 24;
            var attribution = new RectF(4, dirtyRect.Height - attributionHeight - 4, attributionWidth, attributionHeight);
            canvas.FillColor = IsDark ? Color.FromArgb("#CC202020") : Color.FromArgb("#CCFFFFFF");
            canvas.FillRectangle(attribution);
            canvas.FontColor = ink;
            canvas.Font = Microsoft.Maui.Graphics.Font.Default;
            canvas.FontSize = 12;
            canvas.DrawString("© OpenStreetMap contributors", attribution, HorizontalAlignment.Center, VerticalAlignment.Center);
        }

        /// <summary>Fills the area between two circles by stroking their mid circle with a pen as wide as the gap.</summary>
        static void DrawAnnulus(ICanvas canvas, float cx, float cy, float innerRadius, float outerRadius, Color color)
        {
            var width = outerRadius - innerRadius;
            if (width <= 0)
                return;

            canvas.StrokeColor = color;
            canvas.StrokeSize = width;
            canvas.DrawCircle(cx, cy, innerRadius + width / 2);
        }

        /// <summary>Returns the point at the specified radius and bearing relative to the compass center.</summary>
        (float X, float Y) Polar(float cx, float cy, float radius, double degrees)
        {
            var radians = (degrees - Bearing) * Math.PI / 180;
            return (cx + radius * (float)Math.Sin(radians), cy - radius * (float)Math.Cos(radians));
        }
    }
}
