using Traxxer2.Core.ViewModels;

namespace Traxxer2.Core.History;

/// <summary>The walks of one day, newest first.</summary>
public sealed record WalkDayGroup(int Year, int Month, int Day, IReadOnlyList<WalkHistoryRow> Walks);

/// <summary>The days of one month that have walks, newest first.</summary>
public sealed record WalkMonthGroup(int Year, int Month, IReadOnlyList<WalkDayGroup> Days)
{
    public IEnumerable<WalkHistoryRow> Walks => Days.SelectMany(day => day.Walks);
}

/// <summary>The months of one year that have walks, newest first.</summary>
public sealed record WalkYearGroup(int Year, IReadOnlyList<WalkMonthGroup> Months)
{
    public IEnumerable<WalkHistoryRow> Walks => Months.SelectMany(month => month.Walks);
}

/// <summary>
/// Groups saved walks by year, month and day, newest first at every level. A walk's date is the wall-clock date where it
/// was recorded (its stored offset), matching how the list shows it.
/// </summary>
public static class WalkDateGrouper
{
    public static IReadOnlyList<WalkYearGroup> Group(IEnumerable<WalkHistoryRow> walks)
    {
        ArgumentNullException.ThrowIfNull(walks);

        return walks
            .OrderByDescending(row => row.StartedAt)
            .ThenBy(row => row.Id)
            .GroupBy(row => row.StartedAt.Year)
            .OrderByDescending(year => year.Key)
            .Select(year => new WalkYearGroup(
                year.Key,
                year.GroupBy(row => row.StartedAt.Month)
                    .OrderByDescending(month => month.Key)
                    .Select(month => new WalkMonthGroup(
                        year.Key,
                        month.Key,
                        month.GroupBy(row => row.StartedAt.Day)
                            .OrderByDescending(day => day.Key)
                            .Select(day => new WalkDayGroup(year.Key, month.Key, day.Key, day.ToArray()))
                            .ToArray()))
                    .ToArray()))
            .ToArray();
    }
}
