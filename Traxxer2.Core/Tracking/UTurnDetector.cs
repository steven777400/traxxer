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
    /// <summary>Candidates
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

        var plane = new LocalPlane(points).Project(points);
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

    /// <summary>
    /// Douglas-Peucker
    /// <paramref name="epsilon"/> of the line that replaces it. The first and last point always remain.
    /// </summary>
    static List<int> Simplify(PlanePoint[] points, double epsilon)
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
                var distance = PlanePoint.DistanceToSegment(points[i], points[first], points[last]);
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
    static double Deviation(List<PlanePoint> from, List<PlanePoint> onto, double step)
    {
        var worst = 0.0;
        foreach (var sample in Sample(from, step))
            worst = Math.Max(worst, DistanceToPolyline(sample, onto));

        return worst;
    }

    /// <summary>Every vertex of the line, with points between them so no two are more than <paramref name="step"/> apart.</summary>
    static IEnumerable<PlanePoint> Sample(List<PlanePoint> line, double step)
    {
        for (var i = 0; i < line.Count - 1; i++)
        {
            var from = line[i];
            var to = line[i + 1];
            var parts = Math.Max(1, (int)Math.Ceiling(from.DistanceTo(to) / step));
            for (var part = 0; part < parts; part++)
                yield return PlanePoint.Lerp(from, to, (double)part / parts);
        }

        yield return line[^1];
    }

    static double DistanceToPolyline(PlanePoint point, List<PlanePoint> line)
    {
        if (line.Count == 1)
            return point.DistanceTo(line[0]);

        var nearest = double.PositiveInfinity;
        for (var i = 0; i < line.Count - 1; i++)
            nearest = Math.Min(nearest, PlanePoint.DistanceToSegment(point, line[i], line[i + 1]));

        return nearest;
    }

    readonly record struct Candidate(int Vertex, double Deviation);

    /// <summary>A line through the vertices, with the distance along it to each one.</summary>
    sealed class TrackLine
    {
        public TrackLine(PlanePoint[] vertices)
        {
            Vertices = vertices;
            Along = new double[vertices.Length];
            for (var i = 1; i < vertices.Length; i++)
                Along[i] = Along[i - 1] + vertices[i - 1].DistanceTo(vertices[i]);
        }

        public PlanePoint[] Vertices { get; }

        public double[] Along { get; }

        public double Length => Along[^1];

        /// <summary>The point that is <paramref name="distance"/> along the line, clamped to its ends.</summary>
        public PlanePoint PointAt(double distance)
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
            return PlanePoint.Lerp(Vertices[previous], Vertices[next], (distance - Along[previous]) / (Along[next] - Along[previous]));
        }

        /// <summary>The part of the line from <paramref name="from"/> to <paramref name="to"/> along it, as vertices.</summary>
        public List<PlanePoint> Slice(double from, double to)
        {
            var slice = new List<PlanePoint> { PointAt(from) };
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
