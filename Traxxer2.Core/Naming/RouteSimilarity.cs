using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Tracking;
using Traxxer2.Core.ViewModels;

namespace Traxxer2.Core.Naming;

/// <summary>Walks that belong to the same route/location group: they share a name or followed a similar route.</summary>
/// <param name="Key">Identifies the group across rebuilds: the id of its oldest walk.</param>
/// <param name="Title">The most common name among the walks, or the newest walk's heading when none is named.</param>
/// <param name="Walks">The walks, newest first.</param>
/// <param name="DistanceMeters">How far the nearest walk is from the reference point, or null when unknown.</param>
public sealed record WalkLocationGroup(string Key, string Title, IReadOnlyList<WalkHistoryRow> Walks, double? DistanceMeters);

/// <summary>
/// How closely two recorded routes follow the same path.
/// </summary>
/// <param name="IsMatch">True when the two routes are close enough to be treated as the same walk.</param>
/// <param name="Coverage">
/// The smaller of the two directional corridor coverages (0 to 1): the share of each walk's distance that lies within
/// tolerance of the other route.
/// </param>
/// <param name="MeanDistanceMeters">
/// The larger of the two directional mean distances (in meters) from evenly spaced samples along one route to the
/// other route's walked path.
/// </param>
public readonly record struct RouteSimilarityResult(bool IsMatch, double Coverage, double MeanDistanceMeters)
{
    public static readonly RouteSimilarityResult None = new(false, 0, double.PositiveInfinity);
}

/// <summary>
/// Decides whether two saved walks followed the same route, for reusing a user-chosen name on repeat walks.
/// Compares the actual walked geometry symmetrically (so walking a loop in reverse still matches) while ignoring
/// unwalked resume gaps.
/// </summary>
public static class RouteSimilarity
{
    /// <summary>The longer walk may be at most this multiple of the shorter walk.</summary>
    public const double MaxDistanceRatio = 1.25;

    /// <summary>Maximum distance (meters) from one route to the other that still counts as following the same path.</summary>
    public const double MaxCorridorToleranceMeters = 50;

    /// <summary>Floor on the corridor tolerance (meters) for very short walks, so normal GPS drift is still tolerated.</summary>
    public const double MinCorridorToleranceMeters = 15;

    /// <summary>For short walks, corridor tolerance scales to this fraction of the shorter walked length before clamping.</summary>
    public const double CorridorLengthFraction = 0.25;

    /// <summary>Each walk must have at least this share of its walked distance inside the other walk's corridor.</summary>
    public const double MinCoverage = 0.85;

    /// <summary>
    /// Each walk's mean distance to the other route may be at most this fraction of the active corridor tolerance
    /// (30 m for normal walks), rejecting routes that mostly match except for a far-away section.
    /// </summary>
    public const double MaxMeanDistanceRatio = 0.6;

    /// <summary>How many evenly spaced samples (by walked distance) are checked along each route.</summary>
    public const int SampleCount = 200;

    const double SimplificationToleranceMeters = 2.0;

    readonly record struct Segment(PlanePoint Start, PlanePoint End);

    /// <summary>True when two walk distances are finite, non-negative and within <see cref="MaxDistanceRatio"/> of each other.</summary>
    public static bool HasSimilarDistance(double first, double second)
    {
        if (!double.IsFinite(first) || !double.IsFinite(second) || first < 0 || second < 0)
            return false;

        if (first == 0 || second == 0)
            return first == second;

        var shorter = Math.Min(first, second);
        var longer = Math.Max(first, second);
        return longer <= shorter * MaxDistanceRatio;
    }

    /// <summary>
    /// Fast bounding-box pre-filter: true when the two boxes come within <see cref="MaxCorridorToleranceMeters"/> of
    /// each other, so their routes could possibly share a corridor. Never rejects a pair that would match
    /// <see cref="Compare"/>.
    /// </summary>
    public static bool AreasWithinTolerance(WalkArea first, WalkArea second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);

        var referenceLatitude = (first.MinLatitude + first.MaxLatitude + second.MinLatitude + second.MaxLatitude) / 4;
        var longitudeScale = Math.Max(Math.Cos(referenceLatitude * Math.PI / 180), 1e-6) * LocalPlane.MetersPerDegree;

        var latGapDegrees = Math.Max(0, Math.Max(first.MinLatitude - second.MaxLatitude, second.MinLatitude - first.MaxLatitude));
        var lonGapDegrees = Math.Max(0, Math.Max(first.MinLongitude - second.MaxLongitude, second.MinLongitude - first.MaxLongitude));

        var dy = latGapDegrees * LocalPlane.MetersPerDegree;
        var dx = lonGapDegrees * longitudeScale;

        return dx * dx + dy * dy <= MaxCorridorToleranceMeters * MaxCorridorToleranceMeters;
    }

    /// <summary>Compares the distance and walked geometry of two walks symmetrically.</summary>
    public static RouteSimilarityResult Compare(WalkSummary first, WalkSummary second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);

        if (!HasSimilarDistance(first.DistanceMeters, second.DistanceMeters))
            return RouteSimilarityResult.None;

        if (first.Points.Count < 2 || second.Points.Count < 2)
            return RouteSimilarityResult.None;

        var areaA = WalkArea.From(first.Points);
        var areaB = WalkArea.From(second.Points);
        if (areaA is null || areaB is null || !AreasWithinTolerance(areaA, areaB))
            return RouteSimilarityResult.None;

        var plane = SharedPlane(areaA, areaB);
        var sectionsA = ProjectWalkedSections(first, plane, out var lengthA);
        var sectionsB = ProjectWalkedSections(second, plane, out var lengthB);

        return CompareProjected(sectionsA, lengthA, sectionsB, lengthB);
    }

    /// <summary>
    /// Compares two history rows symmetrically using their cached <see cref="WalkArea"/>, <see cref="RoutePreview"/>
    /// and distance, so walks can be compared and grouped without loading full track files.
    /// </summary>
    public static RouteSimilarityResult Compare(WalkHistoryRow first, WalkHistoryRow second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);

        return Compare(
            first.Area, first.Route, first.DistanceMeters,
            second.Area, second.Route, second.DistanceMeters);
    }

    /// <summary>
    /// Compares two routes symmetrically from their cached <see cref="WalkArea"/>, <see cref="RoutePreview"/> and
    /// distance without loading full track files.
    /// </summary>
    public static RouteSimilarityResult Compare(
        WalkArea? firstArea, RoutePreview? firstRoute, double firstDistanceMeters,
        WalkArea? secondArea, RoutePreview? secondRoute, double secondDistanceMeters)
    {
        if (!HasSimilarDistance(firstDistanceMeters, secondDistanceMeters))
            return RouteSimilarityResult.None;

        if (firstArea is null || secondArea is null || firstRoute is null || secondRoute is null)
            return RouteSimilarityResult.None;

        if (!AreasWithinTolerance(firstArea, secondArea))
            return RouteSimilarityResult.None;

        var plane = SharedPlane(firstArea, secondArea);
        var sectionA = ReconstructOnPlane(firstArea, firstRoute, plane, out var lengthA);
        var sectionB = ReconstructOnPlane(secondArea, secondRoute, plane, out var lengthB);

        return CompareProjected([sectionA], lengthA, [sectionB], lengthB);
    }

    /// <summary>
    /// Groups saved walks by route/location. Two walks are placed in the same group when they share a (non-pending)
    /// name, ignoring case, or when <see cref="Compare(WalkHistoryRow, WalkHistoryRow)"/> matches their routes.
    /// Returns groups nearest <paramref name="reference"/> first (unknown last), or newest first without a reference.
    /// </summary>
    public static IReadOnlyList<WalkLocationGroup> Group(IEnumerable<WalkHistoryRow> walks, Location? reference)
    {
        ArgumentNullException.ThrowIfNull(walks);

        var rows = walks.ToArray();
        var parent = Enumerable.Range(0, rows.Length).ToArray();

        int Find(int i)
        {
            while (parent[i] != i)
                i = parent[i] = parent[parent[i]];
            return i;
        }

        void Union(int a, int b)
        {
            var rootA = Find(a);
            var rootB = Find(b);
            if (rootA != rootB)
                parent[rootB] = rootA;
        }

        var byName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < rows.Length; i++)
        {
            if (UsableName(rows[i]) is not { } name)
                continue;

            if (byName.TryGetValue(name, out var first))
                Union(first, i);
            else
                byName.Add(name, i);
        }

        for (var i = 0; i < rows.Length; i++)
        {
            if (rows[i].Area is null || rows[i].Route is null)
                continue;

            for (var j = i + 1; j < rows.Length; j++)
            {
                if (Find(i) == Find(j))
                    continue;

                if (Compare(rows[i], rows[j]).IsMatch)
                    Union(i, j);
            }
        }

        return Enumerable.Range(0, rows.Length)
            .GroupBy(Find)
            .Select(members => CreateGroup(members.Select(i => rows[i]).ToArray(), reference))
            .OrderBy(group => group.DistanceMeters is null ? 1 : 0)
            .ThenBy(group => group.DistanceMeters ?? 0)
            .ThenByDescending(group => group.Walks[0].StartedAt)
            .ThenBy(group => group.Key, StringComparer.Ordinal)
            .ToArray();
    }

    // Symmetric plane origin so Compare(a, b) == Compare(b, a).
    static LocalPlane SharedPlane(WalkArea areaA, WalkArea areaB)
    {
        var originLatitude = ((areaA.MinLatitude + areaA.MaxLatitude) + (areaB.MinLatitude + areaB.MaxLatitude)) / 4;
        var originLongitude = ((areaA.MinLongitude + areaA.MaxLongitude) + (areaB.MinLongitude + areaB.MaxLongitude)) / 4;
        return new LocalPlane([new Location(originLatitude, originLongitude)]);
    }

    static RouteSimilarityResult CompareProjected(
        List<PlanePoint[]> sectionsA, double lengthA,
        List<PlanePoint[]> sectionsB, double lengthB)
    {
        if (lengthA <= 0 || lengthB <= 0 || !double.IsFinite(lengthA) || !double.IsFinite(lengthB))
            return RouteSimilarityResult.None;

        var tolerance = Math.Clamp(
            Math.Min(lengthA, lengthB) * CorridorLengthFraction,
            MinCorridorToleranceMeters,
            MaxCorridorToleranceMeters);
        var maxMeanDistance = tolerance * MaxMeanDistanceRatio;

        var samplesA = SampleEvenly(sectionsA, lengthA, SampleCount);
        var samplesB = SampleEvenly(sectionsB, lengthB, SampleCount);
        var segmentsA = BuildSegments(sectionsA);
        var segmentsB = BuildSegments(sectionsB);

        if (samplesA.Length == 0 || samplesB.Length == 0 || segmentsA.Count == 0 || segmentsB.Count == 0)
            return RouteSimilarityResult.None;

        var (coverageAtoB, meanAtoB) = MeasureDirection(samplesA, segmentsB, tolerance);
        var (coverageBtoA, meanBtoA) = MeasureDirection(samplesB, segmentsA, tolerance);

        var coverage = Math.Min(coverageAtoB, coverageBtoA);
        var meanDistance = Math.Max(meanAtoB, meanBtoA);
        var isMatch = coverage >= MinCoverage && meanDistance <= maxMeanDistance;

        return new RouteSimilarityResult(isMatch, coverage, meanDistance);
    }

    static PlanePoint[] ReconstructOnPlane(WalkArea area, RoutePreview route, LocalPlane plane, out double totalLength)
    {
        var points = route.Points;
        var minX = points[0].X;
        var maxX = points[0].X;
        var minY = points[0].Y;
        var maxY = points[0].Y;

        for (var i = 1; i < points.Count; i++)
        {
            minX = Math.Min(minX, points[i].X);
            maxX = Math.Max(maxX, points[i].X);
            minY = Math.Min(minY, points[i].Y);
            maxY = Math.Max(maxY, points[i].Y);
        }

        var spanX = maxX - minX;
        var spanY = maxY - minY;
        var midLon = (area.MinLongitude + area.MaxLongitude) / 2;
        var midLat = (area.MinLatitude + area.MaxLatitude) / 2;
        var lonSpan = area.MaxLongitude - area.MinLongitude;
        var latSpan = area.MaxLatitude - area.MinLatitude;

        var projected = new PlanePoint[points.Count];
        totalLength = 0;

        for (var i = 0; i < points.Count; i++)
        {
            var lon = spanX > 0
                ? area.MinLongitude + (points[i].X - minX) / spanX * lonSpan
                : midLon;
            // RoutePreview Y grows toward the south: minY is north (MaxLatitude), maxY is south (MinLatitude).
            var lat = spanY > 0
                ? area.MaxLatitude - (points[i].Y - minY) / spanY * latSpan
                : midLat;

            projected[i] = plane.ToPlane(new Location(lat, lon));
            if (i > 0)
                totalLength += projected[i - 1].DistanceTo(projected[i]);
        }

        return projected;
    }

    static WalkLocationGroup CreateGroup(WalkHistoryRow[] members, Location? reference)
    {
        var newestFirst = members
            .OrderByDescending(row => row.StartedAt)
            .ThenBy(row => row.Id)
            .ToArray();

        var oldest = newestFirst[^1];

        // Ties go to the name of the newest walk, which comes first in newestFirst.
        var title = newestFirst
            .Select((row, index) => (Name: UsableName(row), index))
            .Where(item => item.Name is not null)
            .GroupBy(item => item.Name!, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(group => group.Count())
            .ThenBy(group => group.Min(item => item.index))
            .Select(group => newestFirst[group.Min(item => item.index)].Name!.Trim())
            .FirstOrDefault() ?? newestFirst[0].TitleText;

        double? distance = null;
        if (reference is not null)
        {
            foreach (var row in members)
            {
                if (row.Area is { } area)
                {
                    var meters = area.DistanceMetersTo(reference);
                    distance = distance is null ? meters : Math.Min(distance.Value, meters);
                }
            }
        }

        return new WalkLocationGroup(oldest.Id.ToString("N"), title, newestFirst, distance);
    }

    static string? UsableName(WalkHistoryRow row) =>
        row.NamePending || string.IsNullOrWhiteSpace(row.Name) ? null : row.Name.Trim();

    static List<PlanePoint[]> ProjectWalkedSections(WalkSummary walk, LocalPlane plane, out double totalLength)
    {
        var walked = TrackSections.Split(walk.Points, walk.ResumeIndexes).Walked;
        var projected = new List<PlanePoint[]>(walked.Count);
        totalLength = 0;

        foreach (var section in walked)
        {
            if (section.Count < 2)
                continue;

            var points = plane.Project(section);
            for (var i = 1; i < points.Length; i++)
                totalLength += points[i - 1].DistanceTo(points[i]);

            projected.Add(points);
        }

        return projected;
    }

    static PlanePoint[] SampleEvenly(List<PlanePoint[]> sections, double totalLength, int count)
    {
        var samples = new PlanePoint[count];
        var step = totalLength / count;
        var sampleIndex = 0;
        var nextTarget = step * 0.5;
        var accumulated = 0.0;

        foreach (var section in sections)
        {
            for (var i = 1; i < section.Length && sampleIndex < count; i++)
            {
                var start = section[i - 1];
                var end = section[i];
                var segmentLength = start.DistanceTo(end);
                if (segmentLength <= 0)
                    continue;

                while (sampleIndex < count && accumulated + segmentLength >= nextTarget)
                {
                    var t = Math.Clamp((nextTarget - accumulated) / segmentLength, 0, 1);
                    samples[sampleIndex++] = PlanePoint.Lerp(start, end, t);
                    nextTarget = step * (sampleIndex + 0.5);
                }

                accumulated += segmentLength;
            }
        }

        // Floating-point rounding can leave the final sample just past totalLength.
        if (sampleIndex < count && sections.Count > 0)
        {
            var lastPoint = sections[^1][^1];
            while (sampleIndex < count)
                samples[sampleIndex++] = lastPoint;
        }

        return samples;
    }

    static List<Segment> BuildSegments(List<PlanePoint[]> sections)
    {
        var segments = new List<Segment>();
        foreach (var section in sections)
        {
            var simplified = Simplify(section, SimplificationToleranceMeters);
            for (var i = 1; i < simplified.Count; i++)
                segments.Add(new Segment(simplified[i - 1], simplified[i]));
        }

        return segments;
    }

    /// <summary>Iterative Ramer-Douglas-Peucker simplification that preserves turns within <paramref name="epsilon"/> meters.</summary>
    static List<PlanePoint> Simplify(PlanePoint[] points, double epsilon)
    {
        if (points.Length <= 2)
            return [.. points];

        var keep = new bool[points.Length];
        keep[0] = true;
        keep[^1] = true;

        var stack = new Stack<(int Start, int End)>();
        stack.Push((0, points.Length - 1));

        while (stack.Count > 0)
        {
            var (start, end) = stack.Pop();
            var maxDistance = -1.0;
            var farthest = -1;

            for (var i = start + 1; i < end; i++)
            {
                var distance = PlanePoint.DistanceToSegment(points[i], points[start], points[end]);
                if (distance > maxDistance)
                {
                    maxDistance = distance;
                    farthest = i;
                }
            }

            if (maxDistance > epsilon && farthest != -1)
            {
                keep[farthest] = true;
                stack.Push((start, farthest));
                stack.Push((farthest, end));
            }
        }

        var result = new List<PlanePoint>();
        for (var i = 0; i < points.Length; i++)
        {
            if (keep[i])
                result.Add(points[i]);
        }

        return result;
    }

    static (double Coverage, double MeanDistance) MeasureDirection(
        PlanePoint[] samples, List<Segment> targetSegments, double tolerance)
    {
        var withinTolerance = 0;
        var sumDistance = 0.0;

        foreach (var sample in samples)
        {
            var best = double.PositiveInfinity;
            foreach (var segment in targetSegments)
            {
                var distance = PlanePoint.DistanceToSegment(sample, segment.Start, segment.End);
                if (distance < best)
                {
                    best = distance;
                    if (best == 0)
                        break;
                }
            }

            sumDistance += best;
            if (best <= tolerance)
                withinTolerance++;
        }

        return (withinTolerance / (double)samples.Length, sumDistance / samples.Length);
    }
}
