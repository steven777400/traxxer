using Microsoft.Maui.Devices.Sensors;

namespace Traxxer2.Core.Tracking;

/// <summary>
/// Finds the far ends of out-and-back excursions: the places where the track turns back and retraces the path it just
/// walked. Each one can be marked with a U-turn icon. There can be many in one walk, for example small spurs off a loop.
/// Has no platform dependencies and works from the recorded points alone, so it also covers walks saved earlier.
/// </summary>
/// <remarks>
/// <para>
/// The track is first simplified (Douglas-Peucker) so GPS jitter neither inflates distances along the track nor makes a
/// turning point ambiguous. A vertex of the simplified track is then a U-turn when the last
/// <see cref="TrackingOptions.UTurnMinLegMeters"/> before it and the first
/// <see cref="TrackingOptions.UTurnMinLegMeters"/> after it lie on top of each other, every point of either staying
/// within <see cref="TrackingOptions.UTurnRetraceToleranceMeters"/> of the other. A loop, a return along a parallel
/// street, and gentle bends all fail that test. Neighbouring vertices that pass for the same turn are reduced to the
/// one that matches best. A U-turn within <see cref="TrackingOptions.StopRadiusMeters"/> of a stop is left out, since
/// the stop is marked there.
/// </para>
/// <para>
/// Both legs must be complete, so a turnaround is only found once the user has walked back far enough, and one whose
/// way back is still shorter when the walk ends is not found.
/// </para>
/// </remarks>
public static class UTurnDetector
{
    // Length of one degree of latitude on a sphere of radius 6371 km, as Location.CalculateDistance uses.
    const double MetersPerDegree = 111_194.93;

    /// <summary>Candidates this far apart along the track (as a multiple of the tolerance) are different turns.</summary>
    const double SameTurnToleranceFactor = 2;

    /// <summary>
    /// The places where the track turns back on itself, oldest first, as the track points they are at. Empty when there
    /// are none.
    /// </summary>
    /// <param name="points">The track, in time order.</param>
    /// <param name="stops">The stops of the walk; a U-turn at one of them is left out.</param>
    /// <param name="options">Distances to use, or null for the defaults.</param>
    public static IReadOnlyList<Location> Find(
        IReadOnlyList<Location> points,
        IReadOnlyList<WalkStop> stops,
        TrackingOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(points);
        ArgumentNullException.ThrowIfNull(stops);

        options ??= new TrackingOptions();

        if (points.Count < 3)
            return [];

        var leg = options.UTurnMinLegMeters;
        var tolerance = options.UTurnRetraceToleranceMeters;
        var epsilon = tolerance / 3;
        var step = Math.Max(epsilon, 1);

        var plane = Project(points);
        var kept = Simplify(plane, epsilon);
        if (kept.Count < 3)
            return [];

        var path = new TrackLine(kept.Select(index => plane[index]).ToArray());
        if (path.Length < 2 * leg)
            return [];

        var candidates = new List<Candidate>();
        for (var vertex = 1; vertex < kept.Count - 1; vertex++)
        {
            var along = path.Along[vertex];
            if (along < leg || path.Length - along < leg)
                continue;

            var outbound = path.Slice(along - leg, along);
            var back = path.Slice(along, along + leg);

            // A sideways step at the turn (the way back being offset from the way out) shifts the way back along the
            // track by about as much as it is offset, so the far end of one leg is compared with a line that reaches a
            // little further than the other leg does.
            var outboundReach = path.Slice(along - leg - tolerance, along);
            var backReach = path.Slice(along, along + leg + tolerance);
            var deviation = Math.Max(Deviation(back, outboundReach, step), Deviation(outbound, backReach, step));
            if (deviation <= tolerance)
                candidates.Add(new Candidate(vertex, deviation));
        }

        var uTurns = new List<Location>();
        var first = 0;
        while (first < candidates.Count)
        {
            var best = candidates[first];
            var last = best;
            var next = first + 1;
            while (next < candidates.Count
                && path.Along[candidates[next].Vertex] - path.Along[last.Vertex] <= SameTurnToleranceFactor * tolerance)
            {
                last = candidates[next];
                if (last.Deviation < best.Deviation)
                    best = last;

                next++;
            }

            var uTurn = points[kept[best.Vertex]];
            if (!IsAtStop(uTurn, stops, options.StopRadiusMeters))
                uTurns.Add(uTurn);

            first = next;
        }

        return uTurns;
    }

    static bool IsAtStop(Location location, IReadOnlyList<WalkStop> stops, double radiusMeters)
    {
        foreach (var stop in stops)
        {
            if (location.DistanceMetersTo(stop.Location) <= radiusMeters)
                return true;
        }

        return false;
    }

    /// <summary>The track in meters east and north of its first point.</summary>
    static Point[] Project(IReadOnlyList<Location> points)
    {
        var origin = points[0];
        var meanLatitude = points.Average(point => point.Latitude);
        var metersPerDegreeLongitude = MetersPerDegree * Math.Cos(meanLatitude * Math.PI / 180);

        var plane = new Point[points.Count];
        for (var i = 0; i < plane.Length; i++)
        {
            plane[i] = new Point(
                NormalizeLongitude(points[i].Longitude - origin.Longitude) * metersPerDegreeLongitude,
                (points[i].Latitude - origin.Latitude) * MetersPerDegree);
        }

        return plane;
    }

    static double NormalizeLongitude(double degrees) => ((degrees + 540) % 360 + 360) % 360 - 180;

    /// <summary>
    /// Douglas-Peucker: the indexes of the points that remain when every dropped point is within
    /// <paramref name="epsilon"/> of the line that replaces it. The first and last point always remain.
    /// </summary>
    static List<int> Simplify(Point[] points, double epsilon)
    {
        var keep = new bool[points.Length];
        keep[0] = true;
        keep[^1] = true;

        var pending = new Stack<(int First, int Last)>();
        pending.Push((0, points.Length - 1));

        while (pending.Count > 0)
        {
            var (first, last) = pending.Pop();

            var farthest = -1;
            var farthestDistance = 0.0;
            for (var i = first + 1; i < last; i++)
            {
                var distance = DistanceToSegment(points[i], points[first], points[last]);
                if (distance > farthestDistance)
                {
                    farthest = i;
                    farthestDistance = distance;
                }
            }

            if (farthest < 0 || farthestDistance <= epsilon)
                continue;

            keep[farthest] = true;
            pending.Push((first, farthest));
            pending.Push((farthest, last));
        }

        var indexes = new List<int>();
        for (var i = 0; i < keep.Length; i++)
        {
            if (keep[i])
                indexes.Add(i);
        }

        return indexes;
    }

    /// <summary>The largest distance from any point along <paramref name="from"/> to the line <paramref name="onto"/>.</summary>
    static double Deviation(List<Point> from, List<Point> onto, double step)
    {
        var worst = 0.0;
        foreach (var sample in Sample(from, step))
            worst = Math.Max(worst, DistanceToPolyline(sample, onto));

        return worst;
    }

    /// <summary>Every vertex of the line, with points between them so no two are more than <paramref name="step"/> apart.</summary>
    static IEnumerable<Point> Sample(List<Point> line, double step)
    {
        for (var i = 0; i < line.Count - 1; i++)
        {
            var from = line[i];
            var to = line[i + 1];
            var parts = Math.Max(1, (int)Math.Ceiling(from.DistanceTo(to) / step));
            for (var part = 0; part < parts; part++)
                yield return Lerp(from, to, (double)part / parts);
        }

        yield return line[^1];
    }

    static double DistanceToPolyline(Point point, List<Point> line)
    {
        if (line.Count == 1)
            return point.DistanceTo(line[0]);

        var nearest = double.PositiveInfinity;
        for (var i = 0; i < line.Count - 1; i++)
            nearest = Math.Min(nearest, DistanceToSegment(point, line[i], line[i + 1]));

        return nearest;
    }

    static double DistanceToSegment(Point point, Point a, Point b)
    {
        var dx = b.X - a.X;
        var dy = b.Y - a.Y;
        var lengthSquared = dx * dx + dy * dy;
        if (lengthSquared == 0)
            return point.DistanceTo(a);

        var t = Math.Clamp(((point.X - a.X) * dx + (point.Y - a.Y) * dy) / lengthSquared, 0, 1);
        return point.DistanceTo(new Point(a.X + t * dx, a.Y + t * dy));
    }

    static Point Lerp(Point from, Point to, double t) =>
        new(from.X + (to.X - from.X) * t, from.Y + (to.Y - from.Y) * t);

    readonly record struct Candidate(int Vertex, double Deviation);

    readonly record struct Point(double X, double Y)
    {
        public double DistanceTo(Point other)
        {
            var dx = X - other.X;
            var dy = Y - other.Y;
            return Math.Sqrt(dx * dx + dy * dy);
        }
    }

    /// <summary>A line through the vertices, with the distance along it to each one.</summary>
    sealed class TrackLine
    {
        public TrackLine(Point[] vertices)
        {
            Vertices = vertices;
            Along = new double[vertices.Length];
            for (var i = 1; i < vertices.Length; i++)
                Along[i] = Along[i - 1] + vertices[i - 1].DistanceTo(vertices[i]);
        }

        public Point[] Vertices { get; }

        public double[] Along { get; }

        public double Length => Along[^1];

        /// <summary>The point that is <paramref name="distance"/> along the line, clamped to its ends.</summary>
        public Point PointAt(double distance)
        {
            if (distance <= 0)
                return Vertices[0];

            if (distance >= Length)
                return Vertices[^1];

            var index = Array.BinarySearch(Along, distance);
            if (index >= 0)
                return Vertices[index];

            // No vertex is exactly there, so it lies between the one before the insertion point and the one at it.
            var next = ~index;
            var previous = next - 1;
            return Lerp(Vertices[previous], Vertices[next], (distance - Along[previous]) / (Along[next] - Along[previous]));
        }

        /// <summary>The part of the line from <paramref name="from"/> to <paramref name="to"/> along it, as vertices.</summary>
        public List<Point> Slice(double from, double to)
        {
            var slice = new List<Point> { PointAt(from) };
            for (var i = 0; i < Vertices.Length; i++)
            {
                if (Along[i] > from && Along[i] < to)
                    slice.Add(Vertices[i]);
            }

            slice.Add(PointAt(to));
            return slice;
        }
    }
}
