using System.Globalization;

namespace Traxxer2.Core.Naming;

/// <summary>Names a walk from when it started, e.g. "Morning walk, Wed 15 Jan". Works offline.</summary>
public static class FallbackWalkNamer
{
    public static string Name(DateTimeOffset startedAt, IFormatProvider? provider = null)
    {
        var partOfDay = startedAt.Hour switch
        {
            < 5 => "Night",
            < 12 => "Morning",
            < 17 => "Afternoon",
            < 21 => "Evening",
            _ => "Night",
        };

        return $"{partOfDay} walk, {startedAt.ToString("ddd d MMM", provider ?? CultureInfo.CurrentCulture)}";
    }
}
