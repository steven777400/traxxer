namespace Traxxer2.Core.Formatting;

public static class DurationFormatter
{
    /// <summary>
    /// Formats an elapsed time as "hh:mm:ss". Matches the original app output: the hours component wraps at 24.
    /// </summary>
    public static string Format(TimeSpan elapsed) => elapsed.ToString(@"hh\:mm\:ss");

    /// <summary>
    /// Formats an estimated time to the nearest minute, as e.g. "17 min" or "1 h 05 min"; "&lt; 1 min" when it is under
    /// a minute.
    /// </summary>
    public static string FormatApproximate(TimeSpan duration)
    {
        if (duration < TimeSpan.FromMinutes(1))
            return "< 1 min";

        var minutes = (int)Math.Round(duration.TotalMinutes, MidpointRounding.AwayFromZero);
        return minutes < 60 ? $"{minutes} min" : $"{minutes / 60} h {minutes % 60:00} min";
    }

    /// <summary>
    /// Formats an estimated clock time of arrival to the nearest minute using the short time pattern of
    /// <paramref name="provider"/> (or the current culture), e.g. "9:42 AM" or "09:42".
    /// </summary>
    public static string FormatArrivalTime(DateTimeOffset arrival, IFormatProvider? provider = null) =>
        arrival.AddSeconds(30).ToString("t", provider);
}
