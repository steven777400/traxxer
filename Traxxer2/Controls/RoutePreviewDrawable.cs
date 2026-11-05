using Microsoft.Maui.Graphics;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Controls
{
    /// <summary>
    /// Draws a <see cref="RoutePreview"/> as a single line, north at the top, fitted into the largest centered square of
    /// the view. Set the properties, then invalidate the owning view. Draws nothing when there is no route.
    /// </summary>
    public sealed class RoutePreviewDrawable : IDrawable
    {
        const float LineWidth = 2.5f;
        const float Padding = 4;

        static readonly Color LightLine = Color.FromArgb("#2E7D32");
        static readonly Color DarkLine = Color.FromArgb("#66BB6A");

        /// <summary>The route to draw, or null to draw nothing.</summary>
        public RoutePreview? Route { get; set; }

        /// <summary>Selects the dark or the light line color.</summary>
        public bool IsDark { get; set; }

        public void Draw(ICanvas canvas, RectF dirtyRect)
        {
            if (Route is not { Points.Count: >= 2 } route)
                return;

            var side = Math.Min(dirtyRect.Width, dirtyRect.Height) - 2 * Padding;
            if (side <= 0)
                return;

            var left = dirtyRect.Left + (dirtyRect.Width - side) / 2;
            var top = dirtyRect.Top + (dirtyRect.Height - side) / 2;

            var path = new PathF();
            for (var i = 0; i < route.Points.Count; i++)
            {
                var x = left + route.Points[i].X * side;
                var y = top + route.Points[i].Y * side;

                if (i == 0)
                    path.MoveTo(x, y);
                else
                    path.LineTo(x, y);
            }

            canvas.SaveState();
            canvas.StrokeColor = IsDark ? DarkLine : LightLine;
            canvas.StrokeSize = LineWidth;
            canvas.StrokeLineJoin = LineJoin.Round;
            canvas.StrokeLineCap = LineCap.Round;
            canvas.DrawPath(path);
            canvas.RestoreState();
        }
    }
}
