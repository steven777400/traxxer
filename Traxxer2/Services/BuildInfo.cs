using System.Globalization;
using System.Reflection;

namespace Traxxer2.Services;

/// <summary>
/// Exposes the time the app was built (stamped into the assembly by the project file) so a tester can tell at a
/// glance whether the installed app is the latest build.
/// </summary>
public static class BuildInfo
{
    const string TimestampKey = "BuildTimestamp";

    /// <summary>The build time in the device's local time zone, or <c>null</c> if it was not stamped into the assembly.</summary>
    public static DateTimeOffset? BuildTime { get; } = ReadBuildTime();

    /// <summary>Short text for display on screen, for example "Build 2025-06-01 14:32".</summary>
    public static string DisplayText { get; } = BuildTime is { } time
        ? $"Build {time.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}"
        : "Build time unknown";

    static DateTimeOffset? ReadBuildTime()
    {
        var value = typeof(BuildInfo).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == TimestampKey)?.Value;

        return DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var utc)
            ? utc.ToLocalTime()
            : null;
    }
}
