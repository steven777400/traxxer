using Microsoft.Maui.Devices.Sensors;

namespace Traxxer2.Core.Tracking;

/// <summary>
/// Works out the shortest way from where a walk is now back to its start that only follows ground the user has
/// already walked. Has no platform dependencies.
/// </summary>
/// <remarks>
/// <para>
/// The track is treated as a network of paths. Two parts of it are joined where their segments cross, touch or run
/// along the same line, and also where they pass within <see cref="TrackingOptions.ReturnRouteJoinMeters"/> of each
/// other: GPS jitter means the traces of two laps of the same path rarely meet exactly, so parts that close count as
/// the same spot. A join between parts that do not quite meet costs the straight-line gap between them. So after a
/// loop walked several times, the way back goes round the loop the short way, and where the track crossed itself the
/// route may turn onto a stretch in a direction the user never took. Parts only a short walk apart are not joined
/// unless they really meet, so a walk that never revisits a place is followed exactly, corners included. The route
/// never crosses open ground wider than the join distance that the user did not walk.
/// </para>
/// <para>
/// Parts of the track that stay further apart than that (the traces of two different streets, say) are not joined, so
/// the route follows the walked order there; it is always valid, but can be longer than the best way back. A route
/// begins at the latest track point, not at the user's exact position.
/// </para>
/// </remarks>
public static class ReturnRouteFinder
{
    /// <summary>Segments (or a point and a segment) this close count as touching.</summary>
    const double TouchToleranceMeters = 1e-6;

    /// <summary>Route points this close are the same spot, so only one is kept.</summary>
    const double SameSpotMeters = 1e-4;

    /// <summary>Added around each segment's box so segments that touch on a cell edge still share a cell.</summary>
    const double GridMarginMeters = 0.01;

    /// <summary>
    /// Two segments that pass within the join distance are within half of it of a spot that lies in both their boxes,
    /// so growing each box by half the join distance is enough for them to share a cell.
    /// </summary>
    const double JoinMarginFactor = 0.5;

    /// <summary>Segments whose directions differ by less than this (the sine of the angle) are parallel.</summary>
    const double ParallelSine = 1e-9;

    /// <summary>A segment covering more grid cells than this (a long jump in the track) is compared with every other segment instead.</summary>
    const long MaxCellsPerSegment = 1024;

    /// <summary>
    /// The way back from the last of <paramref name="points"/> to the first, along the track. The route's points run
    /// from the last track point to the first; a route of 0 m (the walk is back where it began, at a place the track
    /// passes through) is that one point. Returns <see cref="ReturnRoute.Empty"/> when there are fewer than two points.
    /// </summary>
    /// <param name="points">The track, in time order.</param>
    /// <param name="options">Distances to use, or null for the defaults.</param>
    public static ReturnRoute Find(IReadOnlyList<Location> points, TrackingOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(points);

        if (points.Count < 2)
            return ReturnRoute.Empty;

        options ??= new TrackingOptions();

        var plane = new LocalPlane(points);
        var network = new Network(plane.Project(points), Math.Max(options.ReturnRouteJoinMeters, 0));

        JoinCrossings(network, Math.Max(options.ReturnRouteGridCellMeters, 1));
        network.LinkSegments();

        var path = network.ShortestPath(points.Count - 1, 0, out var meters);
        if (path is null)
            return ReturnRoute.Empty;

        var route = new List<Location>(path.Count);
        var previous = default(PlanePoint);
        foreach (var node in path)
        {
            var position = network.Position(node);
            if (route.Count > 0 && position.DistanceTo(previous) <= SameSpotMeters)
                continue;

            route.Add(node < points.Count ? points[node] : plane.ToLocation(position));
            previous = position;
        }

        // However the search reached the start (possibly through a junction at the same spot), the route ends on it.
        if (route.Count > 1)
            route[^1] = points[0];

        return new ReturnRoute(route, meters);
    }

    /// <summary>
    /// Finds every place where two segments of the track cross, touch, overlap or pass close to each other and joins
    /// them there. Only segments that share a cell of a coarse grid are compared, so the work stays small for a long walk.
    /// </summary>
    static void JoinCrossings(Network network, double cellMeters)
    {
        var segmentCount = network.SegmentCount;
        var margin = GridMarginMeters + network.JoinMeters * JoinMarginFactor;
        var cells = new Dictionary<(int X, int Y), List<int>>();
        var oversized = new List<int>();

        for (var segment = 0; segment < segmentCount; segment++)
        {
            if (network.Length(segment) <= TouchToleranceMeters)
                continue;

            var from = network.Vertex(segment);
            var to = network.Vertex(segment + 1);
            var firstX = (int)Math.Floor((Math.Min(from.X, to.X) - margin) / cellMeters);
            var lastX = (int)Math.Floor((Math.Max(from.X, to.X) + margin) / cellMeters);
            var firstY = (int)Math.Floor((Math.Min(from.Y, to.Y) - margin) / cellMeters);
            var lastY = (int)Math.Floor((Math.Max(from.Y, to.Y) + margin) / cellMeters);

            if ((long)(lastX - firstX + 1) * (lastY - firstY + 1) > MaxCellsPerSegment)
            {
                oversized.Add(segment);
                continue;
            }

            for (var x = firstX; x <= lastX; x++)
            {
                for (var y = firstY; y <= lastY; y++)
                {
                    if (!cells.TryGetValue((x, y), out var inCell))
                        cells[(x, y)] = inCell = [];

                    inCell.Add(segment);
                }
            }
        }

        // Two segments can share several cells, but each pair only needs comparing once.
        var compared = new HashSet<long>();

        foreach (var inCell in cells.Values)
        {
            for (var first = 0; first < inCell.Count; first++)
            {
                for (var second = first + 1; second < inCell.Count; second++)
                    Compare(network, compared, inCell[first], inCell[second]);
            }
        }

        foreach (var big in oversized)
        {
            for (var other = 0; other < segmentCount; other++)
            {
                if (other != big && network.Length(other) > TouchToleranceMeters)
                    Compare(network, compared, Math.Min(big, other), Math.Max(big, other));
            }
        }
    }

    static void Compare(Network network, HashSet<long> compared, int first, int second)
    {
        if (compared.Add((long)first * network.SegmentCount + second))
            network.Cross(first, second);
    }

    readonly record struct Edge(int To, double Meters);

    /// <summary>
    /// The track as a graph. The first nodes are the track points; the rest are places in the middle of a segment where
    /// it meets (or passes close to) another one. Every edge can be walked either way.
    /// </summary>
    sealed class Network
    {
        readonly PlanePoint[] _vertices;
        readonly double[] _lengths;
        readonly double[] _walked;
        readonly List<PlanePoint> _positions;
        readonly List<List<Edge>> _edges;
        readonly List<(double Param, int Node)>?[] _junctions;
        readonly HashSet<long> _nearJoined = [];

        /// <param name="vertices">The track points, in order; at least two.</param>
        /// <param name="joinMeters">Parts of the track passing this close are joined even when they do not touch.</param>
        public Network(PlanePoint[] vertices, double joinMeters)
        {
            _vertices = vertices;
            JoinMeters = joinMeters;

            _lengths = new double[vertices.Length - 1];
            _walked = new double[vertices.Length];
            for (var i = 0; i < _lengths.Length; i++)
            {
                _lengths[i] = vertices[i].DistanceTo(vertices[i + 1]);
                _walked[i + 1] = _walked[i] + _lengths[i];
            }

            _positions = [.. vertices];
            _edges = new List<List<Edge>>(vertices.Length);
            for (var i = 0; i < vertices.Length; i++)
                _edges.Add([]);

            _junctions = new List<(double, int)>?[_lengths.Length];
        }

        /// <summary>Parts of the track passing this close (in meters) are joined even when they do not touch.</summary>
        public double JoinMeters { get; }

        /// <summary>The segment from track point <c>i</c> to <c>i + 1</c> is numbered <c>i</c>.</summary>
        public int SegmentCount => _lengths.Length;

        public double Length(int segment) => _lengths[segment];

        public PlanePoint Vertex(int index) => _vertices[index];

        public PlanePoint Position(int node) => _positions[node];

        /// <summary>
        /// Joins segments <paramref name="first"/> and <paramref name="second"/> (first &lt; second) wherever they meet or
        /// pass close to each other.
        /// </summary>
        public void Cross(int first, int second)
        {
            JoinWhereTheyMeet(first, second);

            // The closest the segments get without meeting is always between an end of one and the other segment.
            if (JoinMeters > 0)
            {
                JoinNear(first, second);
                JoinNear(first + 1, second);
                JoinNear(second, first);
                JoinNear(second + 1, first);
            }
        }

        /// <summary>
        /// Joins the segments (first &lt; second) at no cost wherever they actually meet: at the single point where they
        /// cross or touch, or at both ends of the stretch where they run along the same line.
        /// </summary>
        void JoinWhereTheyMeet(int first, int second)
        {
            var a = _vertices[first];
            var b = _vertices[first + 1];
            var c = _vertices[second];
            var d = _vertices[second + 1];
            var lengthFirst = _lengths[first];
            var lengthSecond = _lengths[second];

            var (rx, ry) = (b.X - a.X, b.Y - a.Y);
            var (sx, sy) = (d.X - c.X, d.Y - c.Y);
            var (qx, qy) = (c.X - a.X, c.Y - a.Y);
            var directions = rx * sy - ry * sx;

            if (Math.Abs(directions) > ParallelSine * lengthFirst * lengthSecond)
            {
                var t = (qx * sy - qy * sx) / directions;
                var u = (qx * ry - qy * rx) / directions;
                var tTolerance = TouchToleranceMeters / lengthFirst;
                var uTolerance = TouchToleranceMeters / lengthSecond;
                if (t < -tTolerance || t > 1 + tTolerance || u < -uTolerance || u > 1 + uTolerance)
                    return;

                Join(first, Math.Clamp(t, 0, 1), second, Math.Clamp(u, 0, 1));
                return;
            }

            // Parallel: they only meet if they are on the same line, and then along the stretch they share.
            if (Math.Abs(qx * ry - qy * rx) / lengthFirst > TouchToleranceMeters)
                return;

            var lengthSquared = lengthFirst * lengthFirst;
            var tC = (qx * rx + qy * ry) / lengthSquared;
            var tD = ((d.X - a.X) * rx + (d.Y - a.Y) * ry) / lengthSquared;
            var start = Math.Max(0, Math.Min(tC, tD));
            var end = Math.Min(1, Math.Max(tC, tD));
            var tolerance = TouchToleranceMeters / lengthFirst;
            if (start > end + tolerance)
                return;

            start = Math.Min(start, end);
            JoinAlongFirst(first, start, second);
            if (end - start > tolerance)
                JoinAlongFirst(first, end, second);
        }

        /// <summary>Joins the point <paramref name="t"/> of the way along <paramref name="first"/>, which also lies on <paramref name="second"/>.</summary>
        void JoinAlongFirst(int first, double t, int second)
        {
            var point = PlanePoint.Lerp(_vertices[first], _vertices[first + 1], t);
            var c = _vertices[second];
            var d = _vertices[second + 1];
            var (sx, sy) = (d.X - c.X, d.Y - c.Y);
            var u = ((point.X - c.X) * sx + (point.Y - c.Y) * sy) / (_lengths[second] * _lengths[second]);

            Join(first, t, second, Math.Clamp(u, 0, 1));
        }

        void Join(int first, double t, int second, double u) =>
            Connect(NodeOn(first, t), NodeOn(second, u), 0);

        /// <summary>
        /// Joins track point <paramref name="vertex"/> to the nearest place on <paramref name="segment"/> when they pass
        /// within the join distance without touching. The two count as the same spot, and going from one to the other costs
        /// the gap between them. Spots only a short walk apart along the track are not joined: that is the shape of the
        /// line walked (a corner, say), not a second visit, and joining them would only cut corners.
        /// </summary>
        void JoinNear(int vertex, int segment)
        {
            // A track point is the end of two segments, so it meets every other segment twice.
            if (!_nearJoined.Add((long)vertex * _lengths.Length + segment))
                return;

            var point = _vertices[vertex];
            var c = _vertices[segment];
            var d = _vertices[segment + 1];
            var (sx, sy) = (d.X - c.X, d.Y - c.Y);
            var length = _lengths[segment];
            var param = Math.Clamp(((point.X - c.X) * sx + (point.Y - c.Y) * sy) / (length * length), 0, 1);

            var gap = point.DistanceTo(PlanePoint.Lerp(c, d, param));
            if (gap <= TouchToleranceMeters || gap > JoinMeters)
                return;

            var walked = Math.Abs(_walked[segment] + param * length - _walked[vertex]);
            if (walked <= gap + JoinMeters)
                return;

            Connect(vertex, NodeOn(segment, param), gap);
        }

        /// <summary>The track point that <paramref name="param"/> (0 to 1) of the way along the segment is at, or null in the middle of it.</summary>
        int? EndPoint(int segment, double param)
        {
            var length = _lengths[segment];
            if (param * length <= TouchToleranceMeters)
                return segment;

            if ((1 - param) * length <= TouchToleranceMeters)
                return segment + 1;

            return null;
        }

        /// <summary>The node <paramref name="param"/> (0 to 1) of the way along the segment: a track point when it is at an end.</summary>
        int NodeOn(int segment, double param)
        {
            if (EndPoint(segment, param) is { } end)
                return end;

            var node = _positions.Count;
            _positions.Add(PlanePoint.Lerp(_vertices[segment], _vertices[segment + 1], param));
            _edges.Add([]);
            (_junctions[segment] ??= []).Add((param, node));
            return node;
        }

        void Connect(int a, int b, double meters)
        {
            if (a == b)
                return;

            _edges[a].Add(new Edge(b, meters));
            _edges[b].Add(new Edge(a, meters));
        }

        /// <summary>Links the track points and junctions of every segment, in order along it, with edges as long as the stretch between them.</summary>
        public void LinkSegments()
        {
            for (var segment = 0; segment < _lengths.Length; segment++)
            {
                var length = _lengths[segment];
                var previousNode = segment;
                var previousParam = 0.0;

                if (_junctions[segment] is { } junctions)
                {
                    junctions.Sort((x, y) => x.Param.CompareTo(y.Param));
                    foreach (var (param, node) in junctions)
                    {
                        Connect(previousNode, node, (param - previousParam) * length);
                        previousNode = node;
                        previousParam = param;
                    }
                }

                Connect(previousNode, segment + 1, (1 - previousParam) * length);
            }
        }

        /// <summary>
        /// Dijkstra's algorithm: the nodes of the shortest way from <paramref name="from"/> to <paramref name="to"/>, in
        /// order, and its length; null when there is no way.
        /// </summary>
        public List<int>? ShortestPath(int from, int to, out double meters)
        {
            var distance = new double[_edges.Count];
            Array.Fill(distance, double.PositiveInfinity);
            var previous = new int[_edges.Count];
            Array.Fill(previous, -1);

            var queue = new PriorityQueue<int, double>();
            distance[from] = 0;
            queue.Enqueue(from, 0);

            while (queue.TryDequeue(out var node, out var reached))
            {
                if (reached > distance[node])
                    continue;

                if (node == to)
                    break;

                foreach (var edge in _edges[node])
                {
                    var via = reached + edge.Meters;
                    if (via < distance[edge.To])
                    {
                        distance[edge.To] = via;
                        previous[edge.To] = node;
                        queue.Enqueue(edge.To, via);
                    }
                }
            }

            meters = distance[to];
            if (double.IsPositiveInfinity(meters))
                return null;

            var path = new List<int>();
            for (var node = to; node != -1; node = previous[node])
                path.Add(node);

            path.Reverse();
            return path;
        }
    }
}
