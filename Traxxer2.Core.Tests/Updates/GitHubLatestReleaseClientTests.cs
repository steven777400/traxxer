using System.Net;
using Microsoft.Maui.ApplicationModel;
using NSubstitute;
using Traxxer2.Core.Tests.Naming;
using Traxxer2.Core.Updates;

namespace Traxxer2.Core.Tests.Updates;

[TestClass]
public class GitHubLatestReleaseClientTests
{
    readonly AppUpdateOptions _options = new();

    static IAppInfo AppInfoWithVersion(string version)
    {
        var appInfo = Substitute.For<IAppInfo>();
        appInfo.VersionString.Returns(version);
        return appInfo;
    }

    [TestMethod]
    public async Task GetLatestReleaseAsync_Redirect302_SendsHeadWithUserAgentAndParsesRelease()
    {
        HttpRequestMessage? captured = null;
        var handler = new FakeHttpHandler(request =>
        {
            captured = request;
            var response = new HttpResponseMessage(HttpStatusCode.Found);
            response.Headers.Location = new Uri("https://github.com/steven777400/traxxer/releases/tag/v2026.12.12");
            return response;
        });

        using var client = new GitHubLatestReleaseClient(_options, handler, AppInfoWithVersion("2026.12.11"));

        var release = await client.GetLatestReleaseAsync();

        Assert.IsNotNull(captured);
        Assert.AreEqual(HttpMethod.Head, captured.Method);
        Assert.AreEqual(_options.LatestReleaseUri, captured.RequestUri);
        Assert.AreEqual("Traxxer2/2026.12.11", captured.Headers.UserAgent.ToString());

        Assert.IsNotNull(release);
        Assert.AreEqual("v2026.12.12", release.Tag);
        Assert.AreEqual(new Version(2026, 12, 12, 0), release.Version);
        Assert.AreEqual(
            new Uri("https://github.com/steven777400/traxxer/releases/tag/v2026.12.12"),
            release.ReleasePageUri);
    }

    [TestMethod]
    public async Task GetLatestReleaseAsync_RelativeRedirectLocation_ResolvesAgainstLatestUri()
    {
        var handler = new FakeHttpHandler(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.MovedPermanently);
            response.Headers.Location = new Uri("/steven777400/traxxer/releases/tag/v2026.12.15", UriKind.Relative);
            return response;
        });

        using var client = new GitHubLatestReleaseClient(_options, handler);

        var release = await client.GetLatestReleaseAsync();

        Assert.IsNotNull(release);
        Assert.AreEqual("v2026.12.15", release.Tag);
        Assert.AreEqual(
            new Uri("https://github.com/steven777400/traxxer/releases/tag/v2026.12.15"),
            release.ReleasePageUri);
    }

    [TestMethod]
    public async Task GetLatestReleaseAsync_AutoFollowedOkResponse_ParsesFinalRequestUri()
    {
        var handler = new FakeHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            RequestMessage = new HttpRequestMessage(
                HttpMethod.Head,
                "https://github.com/steven777400/traxxer/releases/tag/v2026.12.13"),
        });

        using var client = new GitHubLatestReleaseClient(_options, handler);

        var release = await client.GetLatestReleaseAsync();

        Assert.IsNotNull(release);
        Assert.AreEqual("v2026.12.13", release.Tag);
    }

    [TestMethod]
    public async Task GetLatestReleaseAsync_RedirectToReleasesIndexWithoutTag_ReturnsNull()
    {
        var handler = new FakeHttpHandler(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.Found);
            response.Headers.Location = new Uri("https://github.com/steven777400/traxxer/releases");
            return response;
        });

        using var client = new GitHubLatestReleaseClient(_options, handler);

        Assert.IsNull(await client.GetLatestReleaseAsync());
    }

    [TestMethod]
    public async Task GetLatestReleaseAsync_ServerError_ReturnsNull()
    {
        var handler = new FakeHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        using var client = new GitHubLatestReleaseClient(_options, handler);

        Assert.IsNull(await client.GetLatestReleaseAsync());
    }

    [TestMethod]
    public async Task GetLatestReleaseAsync_NetworkError_ReturnsNull()
    {
        using var client = new GitHubLatestReleaseClient(_options, FakeHttpHandler.Failing());

        Assert.IsNull(await client.GetLatestReleaseAsync());
    }

    [TestMethod]
    public async Task GetLatestReleaseAsync_Timeout_ReturnsNull()
    {
        var handler = new FakeHttpHandler(_ => throw new TaskCanceledException("timed out"));
        using var client = new GitHubLatestReleaseClient(_options, handler);

        Assert.IsNull(await client.GetLatestReleaseAsync());
    }

    [TestMethod]
    public async Task GetLatestReleaseAsync_CallerCancellation_Propagates()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var handler = new FakeHttpHandler(_ => throw new OperationCanceledException(cts.Token));
        using var client = new GitHubLatestReleaseClient(_options, handler);

        await Assert.ThrowsAsync<OperationCanceledException>(() => client.GetLatestReleaseAsync(cts.Token));
    }
}
