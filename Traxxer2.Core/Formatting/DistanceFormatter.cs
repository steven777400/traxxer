using System.Globalization;

namespace Traxxer2.Core.Formatting;

public static class DistanceFormatter
{
    public const double MetersPerMile = 1609.344;

    public static double Convert(double meters, DistanceUnit unit) => unit switch
    {
        DistanceUnit.Miles => meters / MetersPerMile,
        DistanceUnit.Kilometers => meters / 1000,
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, null),
    };

    public static string Abbreviation(DistanceUnit unit) => unit switch
    {
        DistanceUnit.Miles => "mi",
        DistanceUnit.Kilometers => "km",
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, null),
    };

    /// <summary>Formats a distance as e.g. "1.25 mi". Uses the current culture unless <paramref name="provider"/> is given.</summary>
    public static string Format(double meters, DistanceUnit unit = DistanceUnit.Miles, IFormatProvider? provider = null) =>
        string.Create(provider ?? CultureInfo.CurrentCulture, $"{Convert(meters, unit):0.00} {Abbreviation(unit)}");
}
