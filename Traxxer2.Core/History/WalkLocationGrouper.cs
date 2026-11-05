using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.ViewModels;

namespace Traxxer2.Core.History;

/// <summary>Walks that happened in the same place: they share a name or their areas overlap.</summary>
/// <param name="Key">Identifies the group across rebuilds: the id of its oldest walk.</param>
/// <param name="Title">The most common name among the walks, or the newest walk's heading when none is named.</param>
/// <param name="Walks">The walks, newest first.</param>
/// <param name="DistanceMeters">How far the nearest walk is from the reference point, or null when unknown.</param>
public sealed record WalkLocationGroup(string Key, string Title, IReadOnlyList<WalkHistoryRow> Walks, double? DistanceMeters);

/// <summary>
/// Groups saved walks by where they happened. Two walks are in the same group when they have the same (non-placeholder)
/// name, ignoring case, or when their <see cref="Tracking.WalkArea"/>s overlap; this is transitive, so a chain of
/// overlapping walks forms one group.
/// </summary>
public static class WalkLocationGrouper
{
    /// <summary>
    /// Returns the groups nearest <paramref name="reference"/> first; groups without a known distance come last.
    /// Without a reference the groups are ordered by their newest walk.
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
            if (rows[i].Area is not { } area)
                continue;

            for (var j = i + 1; j < rows.Length; j++)
            {
                if (rows[j].Area is { } other && Find(i) != Find(j) && area.Overlaps(other))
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
}
