namespace Traxxer2.Core.Updates;

/// <summary>Fetches metadata about the latest published release.</summary>
public interface ILatestReleaseClient
{
    /// <summary>
    /// Returns the latest published release, or <c>null</c> when the release could not be reached or parsed.
    /// </summary>
    Task<LatestRelease?> GetLatestReleaseAsync(CancellationToken cancellationToken = default);
}
