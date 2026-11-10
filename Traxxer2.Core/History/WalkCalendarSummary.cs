namespace Traxxer2.Core.History;

/// <summary>
/// The distance walked in one month and the number of days of it that have happened. A day with no walks still counts
/// as a day, so <see cref="AverageMetersPerDay"/> is the total spread over every elapsed day, not just the walking days.
/// </summary>
public sealed record WalkCalendarSummary(double TotalMeters, int ElapsedDays)
{
    /// <summary>False for a month that has not started yet, where there is nothing to total or average.</summary>
    public bool HasElapsedDays => ElapsedDays > 0;

    public double AverageMetersPerDay => HasElapsedDays ? TotalMeters / ElapsedDays : 0;

    /// <summary>
    /// Summarizes the days of <paramref name="year"/>/<paramref name="month"/> in <paramref name="days"/>, ignoring the
    /// padding days of neighbouring months. The elapsed days are all of them for a past month, up to and including
    /// <paramref name="today"/> for the current month, and none for a future month.
    /// </summary>
    public static WalkCalendarSummary Create(IEnumerable<WalkCalendarDay> days, int year, int month, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(days);

        var total = days
            .Where(day => day.Date.Year == year && day.Date.Month == month)
            .Sum(day => day.TotalMeters);

        return new WalkCalendarSummary(total, CountElapsedDays(year, month, today));
    }

    static int CountElapsedDays(int year, int month, DateOnly today)
    {
        var first = new DateOnly(year, month, 1);
        if (first > today)
            return 0;

        return today.Year == year && today.Month == month ? today.Day : DateTime.DaysInMonth(year, month);
    }
}
