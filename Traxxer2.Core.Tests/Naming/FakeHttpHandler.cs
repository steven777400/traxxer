using System.Net;
using System.Text;

namespace Traxxer2.Core.Tests.Naming;

/// <summary>Answers every request with a fixed reply (or throws), and records what was asked.</summary>
sealed class FakeHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    public List<string> RequestBodies { get; } = [];

    public static FakeHttpHandler Json(string json) =>
        new(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        });

    public static FakeHttpHandler Failing() => new(_ => throw new HttpRequestException("offline"));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.Content is not null)
            RequestBodies.Add(await request.Content.ReadAsStringAsync(cancellationToken));

        return respond(request);
    }
}
