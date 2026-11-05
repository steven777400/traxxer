using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Formatting;

/// <summary>Formats a saved walk for the history list.</summary>
public static class WalkHistoryFormatter
{
    /// <summary>
    /// Formats when the walk started as e.g. "Wed, Jan 15, 2025 · 8:30 AM". The time is the wall-clock time where the
    /// walk was recorded (the stored offset), not converted to the device's current time zone. Uses the current
    /// culture unless <paramref name="provider"/> is given.
    /// </summary>
    public static string FormatDate(DateTimeOffset startedAt, IFormatProvider? provider = null) =>
        $"{startedAt.ToString("ddd, MMM d, yyyy", provider)} · {startedAt.ToString("t", provider)}";

    /// <summary>
    /// A spoken-style description of the whole row, e.g. "Wednesday, January 15, 2025, 8:30 AM, 00:12:34, 1.25 mi",
    /// for screen readers.
    /// </summary>
    public static string Describe(WalkListEntry walk, IFormatProvider? provider = null)
    {
        ArgumentNullException.ThrowIfNull(walk);

        return $"{walk.StartedAt.ToString("D", provider)}, {walk.StartedAt.ToString("t", provider)}, " +
               $"{DurationFormatter.Format(walk.Duration)}, " +
               $"{DistanceFormatter.Format(walk.DistanceMeters, TrackingStatusFormatter.DisplayUnit, provider)}";
    }

    /// <summary>A year section heading, e.g. "2025".</summary>
    public static string FormatYear(int year, IFormatProvider? provider = null) => year.ToString(provider);

    /// <summary>A month section heading, e.g. "March".</summary>
    public static string FormatMonth(int year, int month, IFormatProvider? provider = null) =>
        new DateTime(year, month, 1).ToString("MMMM", provider);

    /// <summary>A day section heading, e.g. "Sat, Mar 1".</summary>
    public static string FormatDay(int year, int month, int day, IFormatProvider? provider = null) =>
        new DateTime(year, month, day).ToString("ddd, MMM d", provider);

    /// <summary>A section's summary, e.g. "3 walks · 5.20 mi".</summary>
    public static string FormatGroupSummary(int walkCount, double totalMeters, IFormatProvider? provider = null) =>
        $"{walkCount.ToString(provider)} {(walkCount == 1 ? "walk" : "walks")} · " +
        DistanceFormatter.Format(totalMeters, TrackingStatusFormatter.DisplayUnit, provider);

    /// <summary>How far a place is from the map center, e.g. "0.40 mi away", or "Here" when the map center is on it.</summary>
    public static string FormatDistanceAway(double meters, IFormatProvider? provider = null) =>
        meters <= 0 ? "Here" : $"{DistanceFormatter.Format(meters, TrackingStatusFormatter.DisplayUnit, provider)} away";
}
