using System.Net;
using Microsoft.Maui.ApplicationModel;

namespace Traxxer2.Core.Updates;

/// <summary>
/// Discovers the newest published GitHub release by sending a non-redirecting <c>HEAD</c> request to
/// <c>/releases/latest</c> and reading the <c>Location</c> header. Avoids the GitHub REST API rate limit and skips
/// drafts and prereleases automatically.
/// </summary>
public sealed class GitHubLatestReleaseClient : ILatestReleaseClient, IDisposable
{
    readonly AppUpdateOptions _options;
    readonly HttpClient _http;

    /// <summary>Creates a client that sends non-redirecting requests to GitHub Releases.</summary>
    public GitHubLatestReleaseClient(AppUpdateOptions options, IAppInfo appInfo)
        : this(options, new HttpClientHandler { AllowAutoRedirect = false }, appInfo, disposeHandler: true)
    {
    }

    /// <summary>Creates a client backed by a caller-supplied <see cref="HttpMessageHandler"/> (for testing).</summary>
    public GitHubLatestReleaseClient(AppUpdateOptions options, HttpMessageHandler handler, IAppInfo? appInfo = null)
        : this(options, handler, appInfo, disposeHandler: false)
    {
    }

    GitHubLatestReleaseClient(AppUpdateOptions options, HttpMessageHandler handler, IAppInfo? appInfo, bool disposeHandler)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(handler);

        _options = options;
        _http = new HttpClient(handler, disposeHandler)
        {
            Timeout = options.RequestTimeout,
        };

        var version = appInfo?.VersionString;
        var userAgent = string.IsNullOrWhiteSpace(version) ? "Traxxer2" : $"Traxxer2/{version}";
        _http.DefaultRequestHeaders.UserAgent.TryParseAdd(userAgent);
    }

    public async Task<LatestRelease?> GetLatestReleaseAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Head, _options.LatestReleaseUri);
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

            var target = IsRedirect(response.StatusCode)
                ? response.Headers.Location
                : response.IsSuccessStatusCode ? response.RequestMessage?.RequestUri : null;

            return ReleaseTagParser.TryParseRedirect(_options.LatestReleaseUri, target, out var release)
                ? release
                : null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or UriFormatException)
        {
            return null;
        }
    }

    static bool IsRedirect(HttpStatusCode statusCode) => statusCode is
        HttpStatusCode.MovedPermanently or
        HttpStatusCode.Found or
        HttpStatusCode.SeeOther or
        HttpStatusCode.TemporaryRedirect or
        HttpStatusCode.PermanentRedirect;

    public void Dispose() => _http.Dispose();
}
