using System.Diagnostics.CodeAnalysis;

namespace Traxxer2.Core.Updates;

/// <summary>
/// Parses numeric release versions (such as <c>2026.12.11</c> or <c>v2026.12.11</c>) and extracts release tags from
/// GitHub <c>/releases/latest</c> redirect targets.
/// </summary>
public static class ReleaseTagParser
{
    const string ReleaseTagSegment = "/releases/tag/";

    /// <summary>
    /// Parses a version string or tag (with an optional single leading <c>v</c>/<c>V</c>) into a 4-part normalized
    /// <see cref="Version"/> so <c>2026.12.11</c> compares equal to <c>2026.12.11.0</c> and less than <c>2026.12.11.1</c>.
    /// </summary>
    public static bool TryParseVersion(string? value, [NotNullWhen(true)] out Version? version)
    {
        version = null;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        var span = value.AsSpan().Trim();
        if (span.Length > 0 && (span[0] == 'v' || span[0] == 'V'))
            span = span[1..];

        if (span.IsEmpty)
            return false;

        // Require strictly digits and dots so inputs with signs, whitespace, or prerelease suffixes are rejected.
        foreach (var ch in span)
        {
            if (ch != '.' && !char.IsAsciiDigit(ch))
                return false;
        }

        if (!Version.TryParse(span, out var parsed))
            return false;

        version = new Version(
            parsed.Major,
            parsed.Minor,
            Math.Max(parsed.Build, 0),
            Math.Max(parsed.Revision, 0));
        return true;
    }

    /// <summary>
    /// Extracts the latest release tag, version, and HTTPS release page URL from a GitHub redirect location.
    /// Rejects non-HTTPS targets, unexpected hosts, and paths that do not point directly to <c>/releases/tag/{tag}</c>.
    /// </summary>
    public static bool TryParseRedirect(
        Uri requestUri,
        Uri? location,
        [NotNullWhen(true)] out LatestRelease? release)
    {
        ArgumentNullException.ThrowIfNull(requestUri);

        release = null;
        if (location is null)
            return false;

        Uri resolved;
        try
        {
            resolved = location.IsAbsoluteUri ? location : new Uri(requestUri, location);
        }
        catch (UriFormatException)
        {
            return false;
        }

        if (!string.Equals(resolved.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(resolved.Host, requestUri.Host, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var path = resolved.AbsolutePath;
        var markerIndex = path.IndexOf(ReleaseTagSegment, StringComparison.OrdinalIgnoreCase);
        if (markerIndex < 0)
            return false;

        var rawTag = path[(markerIndex + ReleaseTagSegment.Length)..].TrimEnd('/');
        if (string.IsNullOrEmpty(rawTag) || rawTag.Contains('/'))
            return false;

        var tag = Uri.UnescapeDataString(rawTag);
        if (!TryParseVersion(tag, out var version))
            return false;

        var releasePageUri = new UriBuilder(resolved)
        {
            Query = string.Empty,
            Fragment = string.Empty,
        }.Uri;

        release = new LatestRelease(tag, version, releasePageUri);
        return true;
    }
}
