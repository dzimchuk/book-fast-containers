using BookFast.Web.Provider.PropertyManagement;
using BookFast.Common.SeedWork;

namespace BookFast.Web.Provider.Photos;

public sealed class PhotoUploader(PropertyManagementClient propertyManagement, PhotoStorageClient storage)
{
    public async Task<Result<string>> UploadAsync(
        PhotoTarget target,
        string fileName,
        string contentType,
        long length,
        Stream content,
        IProgress<long>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var token = await propertyManagement.GetUploadTokenAsync(target.PropertyId, target.AccommodationId, fileName, cancellationToken);
        if (token.IsFailure)
        {
            return token.Error;
        }

        var sasUrl = token.Value.Url;
        var uploaded = await storage.UploadAsync(sasUrl, content, length, contentType, progress, cancellationToken);
        return uploaded.IsSuccess ? Result.Success(PhotoStorageClient.PublicUrl(sasUrl)) : uploaded.Error;
    }
}
