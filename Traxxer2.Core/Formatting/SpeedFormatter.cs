using System.Globalization;

namespace Traxxer2.Core.Formatting;

public static class SpeedFormatter
{
    /// <summary>Shown in place of a speed when it is unknown, e.g. while standing still.</summary>
    public const string NoSpeedText = "--";

    const double SecondsPerHour = 3600;

    /// <summary>The average speed of a walk in meters per second, or 0 when there is no elapsed time to divide by.</summary>
    public static double AverageMetersPerSecond(double distanceMeters, TimeSpan duration) =>
        duration > TimeSpan.Zero ? distanceMeters / duration.TotalSeconds : 0;

    public static string Abbreviation(DistanceUnit unit) => unit switch
    {
        DistanceUnit.Miles => "mph",
        DistanceUnit.Kilometers => "km/h",
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, null),
    };

    /// <summary>Formats a speed as e.g. "2.8 mph". Uses the current culture unless <paramref name="provider"/> is given.</summary>
    public static string Format(double metersPerSecond, DistanceUnit unit = DistanceUnit.Miles, IFormatProvider? provider = null) =>
        string.Create(
            provider ?? CultureInfo.CurrentCulture,
            $"{DistanceFormatter.Convert(metersPerSecond * SecondsPerHour, unit):0.0} {Abbreviation(unit)}");

    /// <summary>Like <see cref="Format"/>, but returns <see cref="NoSpeedText"/> when the speed is unknown (null).</summary>
    public static string FormatOrPlaceholder(double? metersPerSecond, DistanceUnit unit = DistanceUnit.Miles, IFormatProvider? provider = null) =>
        metersPerSecond is { } speed ? Format(speed, unit, provider) : NoSpeedText;

    /// <summary>
    /// Formats a speed as a whole number without its unit, e.g. "3", rounding to the nearest. Returns an empty string
    /// when the speed is unknown (null) or rounds to zero, so there is nothing to show. Uses the current culture
    /// unless <paramref name="provider"/> is given.
    /// </summary>
    public static string FormatWholeOrEmpty(double? metersPerSecond, DistanceUnit unit = DistanceUnit.Miles, IFormatProvider? provider = null)
    {
        if (metersPerSecond is not { } speed)
            return string.Empty;

        var rounded = Math.Round(DistanceFormatter.Convert(speed * SecondsPerHour, unit), MidpointRounding.AwayFromZero);
        return rounded >= 1
            ? string.Create(provider ?? CultureInfo.CurrentCulture, $"{rounded:0}")
            : string.Empty;
    }
}
