using System.Net;
using System.Text;

namespace BookFast.Web.Guest.Tests;

public sealed class FakeServiceHandler : HttpMessageHandler
{
    private readonly List<HttpRequestMessage> requests = [];

    public Func<HttpRequestMessage, HttpResponseMessage> Responder { get; set; } = _ => new HttpResponseMessage(HttpStatusCode.NotFound);

    public IReadOnlyList<HttpRequestMessage> Requests => requests;

    public HttpRequestMessage LastRequest => requests[^1];

    public string? LastBody { get; private set; }

    public void RespondWithJson(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        Responder = _ => new HttpResponseMessage(status)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };

    public void RespondWith(HttpStatusCode status) => Responder = _ => new HttpResponseMessage(status);

    public Task? Pause { get; set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        var snapshot = new HttpRequestMessage(request.Method, request.RequestUri);
        foreach (var header in request.Headers)
        {
            snapshot.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        if (request.Content is not null)
        {
            snapshot.Content = new ByteArrayContent(await request.Content.ReadAsByteArrayAsync(cancellationToken));
            foreach (var header in request.Content.Headers)
            {
                snapshot.Content.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
        }

        lock (requests)
        {
            requests.Add(snapshot);
            LastBody = body;
        }

        if (Pause is { } pause)
        {
            await pause;
        }

        return Responder(request);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            foreach (var request in requests)
            {
                request.Dispose();
            }
        }

        base.Dispose(disposing);
    }
}
