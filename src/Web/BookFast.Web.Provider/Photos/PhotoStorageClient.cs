using System.Net.Http.Headers;
using BookFast.Common.SeedWork;
using BookFast.Web.Common.Http;

namespace BookFast.Web.Provider.Photos;

public sealed class PhotoStorageClient(HttpClient httpClient, ILogger<PhotoStorageClient> logger)
{
    public async Task<Result<bool>> UploadAsync(string sasUrl, Stream content, long length, string contentType, IProgress<long>? progress, CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, sasUrl);
        request.Headers.Add("x-ms-blob-type", "BlockBlob");

        request.Content = new StreamContent(new ProgressStream(content, progress));
        request.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        request.Content.Headers.ContentLength = length;

        try
        {
            using var response = await httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogError("Photo storage returned HTTP {StatusCode}.", (int)response.StatusCode);
                return HttpErrors.Upstream((int)response.StatusCode);
            }

            return true;
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException
            || exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogError("Photo upload failed ({ExceptionType}, HResult {HResult}). {StackTrace}",
                exception.GetType().FullName, exception.HResult, exception.StackTrace);
            return HttpErrors.OperationFailed;
        }
    }

    /// <summary>The address a photo is served from: the upload URL without its SAS token.</summary>
    public static string PublicUrl(string sasUrl) => new Uri(sasUrl).GetLeftPart(UriPartial.Path);

    /// <summary>Reports how many bytes of the source have been read.</summary>
    private sealed class ProgressStream(Stream inner, IProgress<long>? progress) : Stream
    {
        private long read;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var count = await inner.ReadAsync(buffer, cancellationToken);
            Report(count);
            return count;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override int Read(byte[] buffer, int offset, int count)
        {
            var bytes = inner.Read(buffer, offset, count);
            Report(bytes);
            return bytes;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        private void Report(int bytes)
        {
            read += bytes;
            progress?.Report(read);
        }
    }
}
