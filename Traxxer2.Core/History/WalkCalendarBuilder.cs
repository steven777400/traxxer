using Traxxer2.Core.ViewModels;

namespace Traxxer2.Core.History;

/// <summary>
/// One day in a monthly calendar grid. <see cref="ShadeLevel"/> is 0 when nothing was walked, otherwise 1 to
/// <see cref="WalkCalendarBuilder.MaxShadeLevel"/>, relative to the busiest day of the month.
/// </summary>
public sealed record WalkCalendarDay(DateOnly Date, bool IsInMonth, double TotalMeters, int WalkCount, int ShadeLevel);

/// <summary>
/// Builds a monthly calendar of saved walks: whole weeks starting on a given day, covering the month, with the total
/// distance for each day. A walk's date is the wall-clock date where it was recorded, as in <see cref="WalkDateGrouper"/>.
/// </summary>
public static class WalkCalendarBuilder
{
    public const int MaxShadeLevel = 4;

    public static IReadOnlyList<WalkCalendarDay> Build(
        IEnumerable<WalkHistoryRow> walks, int year, int month, DayOfWeek firstDayOfWeek)
    {
        ArgumentNullException.ThrowIfNull(walks);

        var first = new DateOnly(year, month, 1);
        var last = first.AddMonths(1).AddDays(-1);
        var start = first.AddDays(-(((int)first.DayOfWeek - (int)firstDayOfWeek + 7) % 7));
        var end = last.AddDays((((int)firstDayOfWeek + 6 - (int)last.DayOfWeek) % 7 + 7) % 7);

        var totals = walks
            .Select(row => (Date: DateOnly.FromDateTime(row.StartedAt.DateTime), row.DistanceMeters))
            .Where(walk => walk.Date >= start && walk.Date <= end)
            .GroupBy(walk => walk.Date)
            .ToDictionary(day => day.Key, day => (Meters: day.Sum(walk => walk.DistanceMeters), Count: day.Count()));

        var max = totals.Where(pair => pair.Key.Month == month && pair.Key.Year == year)
            .Select(pair => pair.Value.Meters)
            .DefaultIfEmpty(0)
            .Max();

        var days = new List<WalkCalendarDay>();
        for (var date = start; date <= end; date = date.AddDays(1))
        {
            totals.TryGetValue(date, out var total);
            days.Add(new WalkCalendarDay(
                date,
                date.Month == month && date.Year == year,
                total.Meters,
                total.Count,
                Shade(total.Meters, max)));
        }

        return days;
    }

    /// <summary>The years that have walks, plus <paramref name="currentYear"/>, newest first.</summary>
    public static IReadOnlyList<int> AvailableYears(IEnumerable<WalkHistoryRow> walks, int currentYear)
    {
        ArgumentNullException.ThrowIfNull(walks);

        return walks.Select(row => row.StartedAt.Year)
            .Append(currentYear)
            .Distinct()
            .OrderDescending()
            .ToArray();
    }

    static int Shade(double meters, double max)
    {
        if (meters <= 0 || max <= 0)
            return 0;

        return Math.Clamp((int)Math.Ceiling(meters / max * MaxShadeLevel), 1, MaxShadeLevel);
    }
}
