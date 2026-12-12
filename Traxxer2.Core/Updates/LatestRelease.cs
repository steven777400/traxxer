namespace Traxxer2.Core.Updates;

/// <summary>A published release discovered from GitHub's <c>/releases/latest</c> redirect.</summary>
public sealed record LatestRelease(string Tag, Version Version, Uri ReleasePageUri);
