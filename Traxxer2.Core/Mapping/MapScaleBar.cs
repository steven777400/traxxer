using System.Globalization;
using Traxxer2.Core.Formatting;

namespace Traxxer2.Core.Mapping;

/// <summary>
/// A map distance legend (scale bar) computed from the map's true ground scale: <see cref="WidthPixels"/> is the
/// exact bar length for <see cref="DistanceMeters"/> at the current projection and zoom level, and <see cref="Label"/>
/// is its formatted distance (e.g. "200 ft", "0.1 mi", "100 m", "1 km").
/// </summary>
public sealed record MapScaleBar(double WidthPixels, double DistanceMeters, string Label)
{
    public const double DefaultMaxWidthPixels = 120;
    public const double MaxMercatorLatitude = 85.05112878;
    const double MetersPerFoot = 0.3048;

    readonly record struct ScaleStep(double DistanceMeters, double DisplayValue, string Unit);

    // 1-2-5 progressions: adjacent steps differ by 2x or 2.5x (2.64x across the 200 ft -> 0.1 mi boundary), so the bar
    // smoothly grows and shrinks between ~38% and 100% of maxWidthPixels as the user zooms.
    static readonly ScaleStep[] ImperialSteps =
    [
        Foot(1), Foot(2), Foot(5), Foot(10), Foot(20), Foot(50), Foot(100), Foot(200),
        Mile(0.1), Mile(0.2), Mile(0.5),
        Mile(1), Mile(2), Mile(5), Mile(10), Mile(20), Mile(50),
        Mile(100), Mile(200), Mile(500), Mile(1000), Mile(2000), Mile(5000), Mile(10000),
    ];

    static readonly ScaleStep[] MetricSteps =
    [
        Meter(0.1), Meter(0.2), Meter(0.5),
        Meter(1), Meter(2), Meter(5), Meter(10), Meter(20), Meter(50), Meter(100), Meter(200), Meter(500),
        Kilometer(1), Kilometer(2), Kilometer(5), Kilometer(10), Kilometer(20), Kilometer(50),
        Kilometer(100), Kilometer(200), Kilometer(500), Kilometer(1000), Kilometer(2000), Kilometer(5000),
        Kilometer(10000), Kilometer(20000),
    ];

    public static MapScaleBar Empty { get; } = new(0, 0, string.Empty);

    public bool HasData => WidthPixels > 0 && DistanceMeters > 0 && !string.IsNullOrEmpty(Label);

    /// <summary>
    /// Converts a Web Mercator (EPSG:3857) resolution (Mercator meters per pixel) at <paramref name="latitudeDegrees"/>
    /// into true ground meters per pixel, accounting for Mercator latitude distortion (<c>cos(lat)</c>).
    /// </summary>
    public static double GroundMetersPerPixel(double mercatorMetersPerPixel, double latitudeDegrees)
    {
        if (!double.IsFinite(mercatorMetersPerPixel) || mercatorMetersPerPixel <= 0 || !double.IsFinite(latitudeDegrees))
            return 0;

        var clampedLat = Math.Clamp(latitudeDegrees, -MaxMercatorLatitude, MaxMercatorLatitude);
        return mercatorMetersPerPixel * Math.Cos(clampedLat * Math.PI / 180.0);
    }

    /// <summary>
    /// Computes the scale bar for the given true ground resolution (<paramref name="metersPerPixel"/>), choosing the
    /// largest round distance in <paramref name="unit"/> whose exact bar length fits within
    /// <paramref name="maxWidthPixels"/>.
    /// </summary>
    public static MapScaleBar Calculate(
        double metersPerPixel,
        double maxWidthPixels = DefaultMaxWidthPixels,
        DistanceUnit unit = TrackingStatusFormatter.DisplayUnit,
        IFormatProvider? provider = null)
    {
        var steps = unit switch
        {
            DistanceUnit.Miles => ImperialSteps,
            DistanceUnit.Kilometers => MetricSteps,
            _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, null),
        };

        if (!double.IsFinite(metersPerPixel) || metersPerPixel <= 0
            || !double.IsFinite(maxWidthPixels) || maxWidthPixels <= 0)
        {
            return Empty;
        }

        var maxMeters = metersPerPixel * maxWidthPixels;
        if (!double.IsFinite(maxMeters) || maxMeters <= 0)
            return Empty;

        ScaleStep? chosen = null;
        for (var i = steps.Length - 1; i >= 0; i--)
        {
            if (steps[i].DistanceMeters <= maxMeters)
            {
                chosen = steps[i];
                break;
            }
        }

        if (chosen is not { } step)
            return Empty;

        var widthPixels = step.DistanceMeters / metersPerPixel;
        var label = string.Create(provider ?? CultureInfo.CurrentCulture, $"{step.DisplayValue:0.#} {step.Unit}");
        return new MapScaleBar(widthPixels, step.DistanceMeters, label);
    }

    static ScaleStep Foot(double feet) => new(feet * MetersPerFoot, feet, "ft");
    static ScaleStep Mile(double miles) => new(miles * DistanceFormatter.MetersPerMile, miles, "mi");
    static ScaleStep Meter(double meters) => new(meters, meters, "m");
    static ScaleStep Kilometer(double kilometers) => new(kilometers * 1000, kilometers, "km");
}
