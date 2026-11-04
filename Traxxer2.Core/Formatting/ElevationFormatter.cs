using System.Globalization;

namespace Traxxer2.Core.Formatting;

/// <summary>Formats elevations. Elevations are always shown in feet, independent of the distance unit.</summary>
public static class ElevationFormatter
{
    /// <summary>Shown in place of an elevation when it is unknown.</summary>
    public const string NoElevationText = "--";

    public const double FeetPerMeter = 3.28084;

    public static double MetersToFeet(double meters) => meters * FeetPerMeter;

    /// <summary>Formats an elevation as e.g. "312 ft". Uses the current culture unless <paramref name="provider"/> is given.</summary>
    public static string Format(double meters, IFormatProvider? provider = null)
    {
        // Adding zero turns a rounded -0 into 0, so elevations just below sea level never read "-0 ft".
        var feet = Math.Round(MetersToFeet(meters)) + 0.0;

        return string.Create(provider ?? CultureInfo.CurrentCulture, $"{feet:0} ft");
    }

    /// <summary>Like <see cref="Format"/>, but returns <see cref="NoElevationText"/> when the elevation is unknown (null or not finite).</summary>
    public static string FormatOrPlaceholder(double? meters, IFormatProvider? provider = null) =>
        meters is { } value && double.IsFinite(value) ? Format(value, provider) : NoElevationText;
}
