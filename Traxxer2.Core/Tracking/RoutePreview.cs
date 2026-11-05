using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Naming;

namespace Traxxer2.Core.Tracking;

/// <summary>One vertex of a <see cref="RoutePreview"/>, in a unit square: X grows toward the east and Y grows toward the south.</summary>
public readonly record struct RoutePreviewPoint(float X, float Y);

/// <summary>
/// A tiny picture of a walk's route, small enough to keep in the history index: at most <see cref="MaxPoints"/> vertices
/// spread along the route, fitted into the unit square with the route's proportions kept and centered in both directions.
/// Y grows toward the south, so the points can be drawn as they are with north at the top.
/// </summary>
/// <remarks>Has value equality (same vertices), so entries holding a preview compare as expected.</remarks>
public sealed class RoutePreview : IEquatable<RoutePreview>
{
    /// <summary>The most vertices a preview keeps.</summary>
    public const int MaxPoints = 40;

    /// <summary>A route covering less than this (its longer side, in meters) is treated as not having gone anywhere.</summary>
    public const double MinExtentMeters = 10;

    const double MetersPerDegree = 111_320;
    const int Decimals = 3;

    RoutePreview(IReadOnlyList<RoutePreviewPoint> points)
    {
        Points = points;
    }

    /// <summary>The vertices in walking order; always at least two.</summary>
    public IReadOnlyList<RoutePreviewPoint> Points { get; }

    /// <summary>
    /// Builds the preview of a track, or returns null when there is nothing worth drawing: fewer than two points, a
    /// route that never went anywhere (see <see cref="MinExtentMeters"/>), or coordinates that are not finite.
    /// </summary>
    public static RoutePreview? From(IReadOnlyList<Location> points)
    {
        ArgumentNullException.ThrowIfNull(points);

        if (points.Count < 2)
            return null;

        var length = 0.0;
        for (var i = 1; i < points.Count; i++)
            length += points[i - 1].DistanceMetersTo(points[i]);

        // The path is never shorter than the area it spans, so a short path can be ruled out without projecting anything.
        if (!double.IsFinite(length) || length < MinExtentMeters)
            return null;

        var samples = RouteSampler.Resample(points, length / (MaxPoints - 1), MaxPoints);

        var originLatitude = samples[0].Latitude;
        var originLongitude = samples[0].Longitude;
        var longitudeScale = Math.Cos(samples.Average(sample => sample.Latitude) * Math.PI / 180) * MetersPerDegree;

        var xs = new double[samples.Count];
        var ys = new double[samples.Count];
        for (var i = 0; i < samples.Count; i++)
        {
            xs[i] = (samples[i].Longitude - originLongitude) * longitudeScale;
            ys[i] = -(samples[i].Latitude - originLatitude) * MetersPerDegree;

            if (!double.IsFinite(xs[i]) || !double.IsFinite(ys[i]))
                return null;
        }

        var minX = xs.Min();
        var minY = ys.Min();
        var width = xs.Max() - minX;
        var height = ys.Max() - minY;
        var extent = Math.Max(width, height);

        if (extent < MinExtentMeters)
            return null;

        // One scale for both axes keeps the shape true; the shorter side is centered.
        var scale = 1 / extent;
        var offsetX = (1 - width * scale) / 2;
        var offsetY = (1 - height * scale) / 2;

        var result = new RoutePreviewPoint[samples.Count];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = new RoutePreviewPoint(
                Round(offsetX + (xs[i] - minX) * scale),
                Round(offsetY + (ys[i] - minY) * scale));
        }

        return new RoutePreview(result);
    }

    /// <summary>
    /// Rebuilds a preview from the flat form made by <see cref="ToCoordinates"/>. Returns null for anything that is not a
    /// valid preview (missing, odd length, too few or too many points, values outside the unit square), so a damaged
    /// cache entry just shows no thumbnail.
    /// </summary>
    public static RoutePreview? FromCoordinates(IReadOnlyList<float>? coordinates)
    {
        if (coordinates is null || coordinates.Count % 2 != 0 || coordinates.Count < 4 || coordinates.Count > MaxPoints * 2)
            return null;

        var points = new RoutePreviewPoint[coordinates.Count / 2];
        for (var i = 0; i < points.Length; i++)
        {
            var x = coordinates[2 * i];
            var y = coordinates[2 * i + 1];

            if (!IsInUnitRange(x) || !IsInUnitRange(y))
                return null;

            points[i] = new RoutePreviewPoint(x, y);
        }

        return new RoutePreview(points);
    }

    /// <summary>The vertices as one flat list, <c>x0, y0, x1, y1, ...</c>, for storing.</summary>
    public float[] ToCoordinates()
    {
        var coordinates = new float[Points.Count * 2];
        for (var i = 0; i < Points.Count; i++)
        {
            coordinates[2 * i] = Points[i].X;
            coordinates[2 * i + 1] = Points[i].Y;
        }

        return coordinates;
    }

    public bool Equals(RoutePreview? other) =>
        other is not null && (ReferenceEquals(this, other) || Points.SequenceEqual(other.Points));

    public override bool Equals(object? obj) => Equals(obj as RoutePreview);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var point in Points)
            hash.Add(point);

        return hash.ToHashCode();
    }

    static bool IsInUnitRange(float value) => float.IsFinite(value) && value is >= 0 and <= 1;

    static float Round(double value) => (float)Math.Clamp(Math.Round(value, Decimals), 0, 1);
}
