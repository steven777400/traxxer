using Microsoft.Maui.Devices.Sensors;

namespace Traxxer2.Core.Tracking;

/// <summary>
/// A track cut at the places where the walk was resumed: the stretches the user walked, and the gaps between them that
/// were only crossed while the walk was not recording and count for no distance or time.
/// </summary>
public sealed class TrackSections
{
    TrackSections(IReadOnlyList<IReadOnlyList<Location>> walked, IReadOnlyList<IReadOnlyList<Location>> gaps)
    {
        Walked = walked;
        Gaps = gaps;
    }

    /// <summary>The stretches that were walked, in order. A stretch can be a single point, which has no line to draw.</summary>
    public IReadOnlyList<IReadOnlyList<Location>> Walked { get; }

    /// <summary>
    /// The gaps, in order, each as the two points it joins: the last point before the walk was resumed and the first
    /// point after.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<Location>> Gaps { get; }

    /// <summary>
    /// Cuts <paramref name="points"/> before each of <paramref name="resumeIndexes"/> (see
    /// <see cref="WalkSummary.ResumeIndexes"/>); indexes that do not fall between two points are ignored.
    /// </summary>
    public static TrackSections Split(IReadOnlyList<Location> points, IReadOnlyList<int>? resumeIndexes)
    {
        ArgumentNullException.ThrowIfNull(points);

        var valid = ValidIndexes(points.Count, resumeIndexes);
        if (valid.Count == 0)
            return new TrackSections([points], []);

        var walked = new List<IReadOnlyList<Location>>(valid.Count + 1);
        var gaps = new List<IReadOnlyList<Location>>(valid.Count);
        var start = 0;
        foreach (var index in valid)
        {
            walked.Add(Slice(points, start, index));
            gaps.Add([points[index - 1], points[index]]);
            start = index;
        }

        walked.Add(Slice(points, start, points.Count));
        return new TrackSections(walked, gaps);
    }

    /// <summary>
    /// The indexes that can mark a resume in a track of <paramref name="pointCount"/> points (there has to be a point
    /// before them), without duplicates and oldest first.
    /// </summary>
    public static IReadOnlyList<int> ValidIndexes(int pointCount, IReadOnlyList<int>? resumeIndexes)
    {
        if (resumeIndexes is null || resumeIndexes.Count == 0)
            return [];

        return resumeIndexes
            .Where(index => index > 0 && index < pointCount)
            .Distinct()
            .Order()
            .ToArray();
    }

    static Location[] Slice(IReadOnlyList<Location> points, int start, int end)
    {
        var slice = new Location[end - start];
        for (var i = 0; i < slice.Length; i++)
            slice[i] = points[start + i];

        return slice;
    }
}
