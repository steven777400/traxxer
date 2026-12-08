using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Formatting;

/// <summary>Formats the live walk status shown outside the app, e.g. in the background-tracking notification.</summary>
public static class TrackingStatusFormatter
{
    /// <summary>The distance unit shown to the user, shared by the tracking page and the notification.</summary>
    public const DistanceUnit DisplayUnit = DistanceUnit.Miles;

    /// <summary>
    /// Formats elapsed time and distance as e.g. "Time 00:12:34 · Distance 1.25 mi". Uses the current culture
    /// for the distance unless <paramref name="provider"/> is given.
    /// </summary>
    public static string Format(
        TimeSpan elapsed,
        double meters,
        DistanceUnit unit = DisplayUnit,
        IFormatProvider? provider = null) =>
        $"Time {DurationFormatter.Format(elapsed)} · Distance {DistanceFormatter.Format(meters, unit, provider)}";

    /// <summary>
    /// Formats elapsed time, distance, and (when <paramref name="returnEstimate"/> is provided) a second line with the
    /// estimated return duration and clock arrival time, e.g. "Time 00:12:34 · Distance 1.25 mi\nReturn 17 min (9:42 AM)".
    /// </summary>
    public static string Format(
        TimeSpan elapsed,
        double meters,
        ReturnEstimate? returnEstimate,
        DistanceUnit unit = DisplayUnit,
        IFormatProvider? provider = null)
    {
        var status = Format(elapsed, meters, unit, provider);
        return returnEstimate is { } estimate
            ? $"{status}\n{FormatReturn(estimate, provider)}"
            : status;
    }

    /// <summary>
    /// Formats a single-line status for a collapsed notification. When <paramref name="returnEstimate"/> is provided,
    /// omits the "Time" and "Distance" labels so the return estimate fits on narrow screens, e.g.
    /// "00:12:34 · 1.25 mi · Return 17 min (9:42 AM)". Otherwise returns the standard
    /// <see cref="Format(TimeSpan, double, DistanceUnit, IFormatProvider?)"/> text.
    /// </summary>
    public static string FormatCompact(
        TimeSpan elapsed,
        double meters,
        ReturnEstimate? returnEstimate,
        DistanceUnit unit = DisplayUnit,
        IFormatProvider? provider = null)
    {
        if (returnEstimate is not { } estimate)
            return Format(elapsed, meters, unit, provider);

        return $"{DurationFormatter.Format(elapsed)} · {DistanceFormatter.Format(meters, unit, provider)} · {FormatReturn(estimate, provider)}";
    }

    /// <summary>
    /// Formats the estimated return duration and arrival clock time as e.g. "Return 17 min (9:42 AM)".
    /// </summary>
    public static string FormatReturn(ReturnEstimate returnEstimate, IFormatProvider? provider = null)
    {
        ArgumentNullException.ThrowIfNull(returnEstimate);

        var duration = DurationFormatter.FormatApproximate(returnEstimate.Duration);
        var arrival = DurationFormatter.FormatArrivalTime(returnEstimate.Arrival, provider);
        return $"Return {duration} ({arrival})";
    }
}
