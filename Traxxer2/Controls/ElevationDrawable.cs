using Microsoft.Maui.Graphics;
using Traxxer2.Core.Tracking;
using Font = Microsoft.Maui.Graphics.Font;

namespace Traxxer2.Controls
{
    /// <summary>
    /// Draws an <see cref="ElevationProfile"/>: a gradient-filled area under the elevation line, dashed guides at the
    /// lowest and highest elevation with their labels, and a dot on the last point (where the walk is now or ended).
    /// Left is the start of the walk, right is the end. Set the properties, then invalidate the owning view.
    /// </summary>
    public sealed class ElevationDrawable : IDrawable
    {
        const float PlotPaddingTop = 14;
        const float PlotPaddingBottom = 14;
        const float PlotPaddingRight = 6;
        const float LineWidth = 2.5f;
        const float EndDotRadius = 4.5f;
        const float EndDotRingWidth = 1.5f;
        const float GuideWidth = 1;
        const float LabelFontSize = 12;
        const float LabelPaddingX = 8;
        const float LabelPaddingY = 2;
        const float LabelMargin = 4;
        const float PlaceholderFontSize = 14;

        // A walk that is nearly flat is drawn nearly flat, rather than stretching GPS noise to fill the graph height.
        const double MinVisibleRangeMeters = 3;

        static readonly float[] GuideDashPattern = [4, 4];

        /// <summary>The elevation to plot. Nothing but the placeholder is drawn unless it <see cref="ElevationProfile.HasData"/>.</summary>
        public ElevationProfile Profile { get; set; } = ElevationProfile.Empty;

        /// <summary>Label for the highest elevation, e.g. "Max 412 ft".</summary>
        public string MaxLabel { get; set; } = string.Empty;

        /// <summary>Label for the lowest elevation, e.g. "Min 305 ft".</summary>
        public string MinLabel { get; set; } = string.Empty;

        /// <summary>Label for the elevation right now, e.g. "Now 380 ft". Not drawn when null or empty.</summary>
        public string? CurrentLabel { get; set; }

        /// <summary>Shown in the middle of the graph while <see cref="Profile"/> has no data.</summary>
        public string PlaceholderText { get; set; } = string.Empty;

        /// <summary>Selects the dark or the light colors.</summary>
        public bool IsDark { get; set; }

        public void Draw(ICanvas canvas, RectF dirtyRect)
        {
            var width = dirtyRect.Width;
            var height = dirtyRect.Height;
            if (width <= 0 || height <= 0)
                return;

            var palette = IsDark ? Palette.Dark : Palette.Light;

            if (!Profile.HasData)
            {
                DrawPlaceholder(canvas, palette, width, height);
                return;
            }

            var plot = new RectF(0, PlotPaddingTop, width - PlotPaddingRight, height - PlotPaddingTop - PlotPaddingBottom);
            var points = ToPoints(plot);

            DrawArea(canvas, palette, points, plot);
            DrawGuides(canvas, palette, plot, width);
            DrawLine(canvas, palette, points);
            DrawEndDot(canvas, palette, points[^1]);
            DrawLabels(canvas, palette, width, height);
        }

        /// <summary>Maps every sample to a position in <paramref name="plot"/>: distance to x, elevation to y (higher is up).</summary>
        PointF[] ToPoints(RectF plot)
        {
            var samples = Profile.Samples;
            var points = new PointF[samples.Count];

            for (var i = 0; i < samples.Count; i++)
            {
                var fraction = Profile.TotalDistanceMeters > 0
                    ? samples[i].DistanceMeters / Profile.TotalDistanceMeters
                    : i / (double)(samples.Count - 1);

                points[i] = new PointF(
                    plot.Left + (float)(fraction * plot.Width),
                    ElevationToY(samples[i].ElevationMeters, plot));
            }

            return points;
        }

        float ElevationToY(double elevationMeters, RectF plot)
        {
            var middle = (Profile.MinMeters + Profile.MaxMeters) / 2;
            var range = Math.Max(Profile.MaxMeters - Profile.MinMeters, MinVisibleRangeMeters);
            var level = (elevationMeters - middle) / range + 0.5;

            return plot.Bottom - (float)(level * plot.Height);
        }

        static void DrawArea(ICanvas canvas, Palette palette, PointF[] points, RectF plot)
        {
            var area = new PathF();
            area.MoveTo(points[0].X, plot.Bottom);

            foreach (var point in points)
                area.LineTo(point);

            area.LineTo(points[^1].X, plot.Bottom);
            area.Close();

            var gradient = new LinearGradientPaint
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(0, 1),
                GradientStops = [new PaintGradientStop(0, palette.FillTop), new PaintGradientStop(1, palette.FillBottom)],
            };

            canvas.SaveState();
            canvas.SetFillPaint(gradient, plot);
            canvas.FillPath(area);
            canvas.RestoreState();
        }

        void DrawGuides(ICanvas canvas, Palette palette, RectF plot, float width)
        {
            var maxY = ElevationToY(Profile.MaxMeters, plot);
            var minY = ElevationToY(Profile.MinMeters, plot);

            canvas.SaveState();
            canvas.StrokeColor = palette.Guide;
            canvas.StrokeSize = GuideWidth;
            canvas.StrokeDashPattern = GuideDashPattern;
            canvas.DrawLine(0, maxY, width, maxY);
            canvas.DrawLine(0, minY, width, minY);
            canvas.RestoreState();
        }

        static void DrawLine(ICanvas canvas, Palette palette, PointF[] points)
        {
            var line = new PathF();
            line.MoveTo(points[0]);

            for (var i = 1; i < points.Length; i++)
                line.LineTo(points[i]);

            canvas.SaveState();
            canvas.StrokeColor = palette.Line;
            canvas.StrokeSize = LineWidth;
            canvas.StrokeLineJoin = LineJoin.Round;
            canvas.StrokeLineCap = LineCap.Round;
            canvas.DrawPath(line);
            canvas.RestoreState();
        }

        static void DrawEndDot(ICanvas canvas, Palette palette, PointF end)
        {
            canvas.SaveState();
            canvas.FillColor = palette.Ring;
            canvas.FillCircle(end.X, end.Y, EndDotRadius + EndDotRingWidth);
            canvas.FillColor = palette.Line;
            canvas.FillCircle(end.X, end.Y, EndDotRadius);
            canvas.RestoreState();
        }

        void DrawLabels(ICanvas canvas, Palette palette, float width, float height)
        {
            if (!string.IsNullOrEmpty(MaxLabel))
                DrawLabel(canvas, MaxLabel, LabelMargin, LabelMargin, alignRight: false, bold: false, palette.Text, palette);

            if (!string.IsNullOrEmpty(MinLabel))
                DrawLabel(canvas, MinLabel, LabelMargin, height - LabelMargin, alignRight: false, bold: false, palette.Text, palette, anchorBottom: true);

            if (!string.IsNullOrEmpty(CurrentLabel))
                DrawLabel(canvas, CurrentLabel, width - LabelMargin, LabelMargin, alignRight: true, bold: true, palette.Line, palette);
        }

        /// <summary>Draws text on a rounded, mostly opaque pill so it stays readable over the line and the gradient.</summary>
        static void DrawLabel(
            ICanvas canvas,
            string text,
            float x,
            float y,
            bool alignRight,
            bool bold,
            Color textColor,
            Palette palette,
            bool anchorBottom = false)
        {
            var font = bold ? Font.DefaultBold : Font.Default;
            var textSize = canvas.GetStringSize(text, font, LabelFontSize);

            var pillWidth = textSize.Width + 2 * LabelPaddingX;
            var pillHeight = textSize.Height + 2 * LabelPaddingY;
            var left = alignRight ? x - pillWidth : x;
            var top = anchorBottom ? y - pillHeight : y;

            canvas.SaveState();
            canvas.FillColor = palette.LabelBackground;
            canvas.FillRoundedRectangle(left, top, pillWidth, pillHeight, pillHeight / 2);

            canvas.Font = font;
            canvas.FontSize = LabelFontSize;
            canvas.FontColor = textColor;
            canvas.DrawString(text, left, top, pillWidth, pillHeight, HorizontalAlignment.Center, VerticalAlignment.Center);
            canvas.RestoreState();
        }

        void DrawPlaceholder(ICanvas canvas, Palette palette, float width, float height)
        {
            canvas.SaveState();

            canvas.StrokeColor = palette.Guide;
            canvas.StrokeSize = GuideWidth;
            canvas.StrokeDashPattern = GuideDashPattern;
            canvas.DrawLine(0, height / 2, width, height / 2);

            if (!string.IsNullOrEmpty(PlaceholderText))
            {
                canvas.Font = Font.Default;
                canvas.FontSize = PlaceholderFontSize;
                canvas.FontColor = palette.Muted;
                canvas.DrawString(PlaceholderText, 0, 0, width, height, HorizontalAlignment.Center, VerticalAlignment.Center);
            }

            canvas.RestoreState();
        }

        sealed record Palette(
            Color Line,
            Color FillTop,
            Color FillBottom,
            Color Guide,
            Color Text,
            Color Muted,
            Color LabelBackground,
            Color Ring)
        {
            public static readonly Palette Light = new(
                Line: Color.FromArgb("#2E7D32"),
                FillTop: Color.FromArgb("#2E7D32").WithAlpha(0.45f),
                FillBottom: Color.FromArgb("#2E7D32").WithAlpha(0.04f),
                Guide: Color.FromArgb("#9E9E9E").WithAlpha(0.7f),
                Text: Color.FromArgb("#212121"),
                Muted: Color.FromArgb("#757575"),
                LabelBackground: Colors.White.WithAlpha(0.8f),
                Ring: Colors.White);

            public static readonly Palette Dark = new(
                Line: Color.FromArgb("#66BB6A"),
                FillTop: Color.FromArgb("#66BB6A").WithAlpha(0.5f),
                FillBottom: Color.FromArgb("#66BB6A").WithAlpha(0.04f),
                Guide: Color.FromArgb("#8A8A8A").WithAlpha(0.7f),
                Text: Color.FromArgb("#F0F0F0"),
                Muted: Color.FromArgb("#A0A0A0"),
                LabelBackground: Color.FromArgb("#202020").WithAlpha(0.8f),
                Ring: Color.FromArgb("#202020"));
        }
    }
}
