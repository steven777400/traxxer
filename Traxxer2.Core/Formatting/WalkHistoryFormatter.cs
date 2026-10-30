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
}
