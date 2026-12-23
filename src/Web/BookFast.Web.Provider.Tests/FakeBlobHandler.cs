using System.Net;

namespace BookFast.Web.Provider.Tests;

public sealed record BlobUpload(Uri Uri, string? BlobType, string? ContentType, long? ContentLength, byte[] Body);

public sealed class FakeBlobHandler : HttpMessageHandler
{
    private readonly List<BlobUpload> uploads = [];

    public IReadOnlyList<BlobUpload> Uploads
    {
        get
        {
            lock (uploads)
            {
                return [.. uploads];
            }
        }
    }

    public HttpStatusCode Status { get; set; } = HttpStatusCode.Created;

    public Task? Gate { get; set; }

    public Action<HttpRequestMessage>? OnRequest { get; set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        OnRequest?.Invoke(request);

        var body = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken);
        var blobType = request.Headers.TryGetValues("x-ms-blob-type", out var values) ? values.Single() : null;
        lock (uploads)
        {
            uploads.Add(new BlobUpload(request.RequestUri!, blobType, request.Content?.Headers.ContentType?.MediaType, request.Content?.Headers.ContentLength, body));
        }

        if (Gate is not null)
        {
            await Gate;
        }

        return new HttpResponseMessage(Status);
    }
}
