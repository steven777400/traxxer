namespace Traxxer2.Core.Formatting;

public static class DurationFormatter
{
    /// <summary>
    /// Formats an elapsed time as "hh:mm:ss". Matches the original app output: the hours component wraps at 24.
    /// </summary>
    public static string Format(TimeSpan elapsed) => elapsed.ToString(@"hh\:mm\:ss");
}
