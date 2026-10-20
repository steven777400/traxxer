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
}
