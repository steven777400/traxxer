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

    /// <summary>Formats a signed elevation difference as e.g. "+45 ft", "-50 ft", or "0 ft".</summary>
    public static string FormatSigned(double meters, IFormatProvider? provider = null)
    {
        var culture = provider ?? CultureInfo.CurrentCulture;
        var feet = Math.Round(MetersToFeet(meters)) + 0.0;
        if (feet > 0)
        {
            var plus = NumberFormatInfo.GetInstance(culture).PositiveSign;
            return string.Create(culture, $"{plus}{feet:0} ft");
        }

        return string.Create(culture, $"{feet:0} ft");
    }

    /// <summary>Formats vertical elevation range (max minus min), total climb and total descent as e.g. "↕ 107 ft · ↑ 120 ft · ↓ 170 ft".</summary>
    public static string FormatSummary(double rangeMeters, double gainMeters, double lossMeters, IFormatProvider? provider = null) =>
        $"↕ {Format(rangeMeters, provider)} · ↑ {Format(gainMeters, provider)} · ↓ {Format(lossMeters, provider)}";

    /// <summary>A spoken-style summary of vertical elevation range, total climb and total descent, for screen readers.</summary>
    public static string DescribeSummary(double rangeMeters, double gainMeters, double lossMeters, IFormatProvider? provider = null) =>
        $"Elevation range {Format(rangeMeters, provider)}, up {Format(gainMeters, provider)}, down {Format(lossMeters, provider)}.";

    /// <summary>Like <see cref="Format"/>, but returns <see cref="NoElevationText"/> when the elevation is unknown (null or not finite).</summary>
    public static string FormatOrPlaceholder(double? meters, IFormatProvider? provider = null) =>
        meters is { } value && double.IsFinite(value) ? Format(value, provider) : NoElevationText;
}
