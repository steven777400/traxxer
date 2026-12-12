using Traxxer2.Core.Messaging;

namespace Traxxer2.Core.Updates;

/// <summary>Settings controlling how and how often Traxxer checks GitHub Releases for a newer version.</summary>
public sealed record AppUpdateOptions
{
    /// <summary>The GitHub <c>/releases/latest</c> URL whose redirect target identifies the newest published release.</summary>
    public Uri LatestReleaseUri { get; init; } = new($"{AboutMessages.GitHubUrl}/releases/latest");

    /// <summary>Minimum time between successful release checks.</summary>
    public TimeSpan CheckInterval { get; init; } = TimeSpan.FromHours(24);

    /// <summary>Maximum time to wait for GitHub to answer the redirect request before giving up silently.</summary>
    public TimeSpan RequestTimeout { get; init; } = TimeSpan.FromSeconds(10);
}
