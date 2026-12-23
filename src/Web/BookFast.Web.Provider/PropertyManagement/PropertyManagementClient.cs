using System.Net;
using System.Text.Json;
using BookFast.Common.SeedWork;
using BookFast.Web.Common.Authentication;
using BookFast.Web.Common.Http;

namespace BookFast.Web.Provider.PropertyManagement;

public sealed class PropertyManagementClient(HttpClient httpClient, ILogger<PropertyManagementClient> logger)
{
    public const int PageSize = 20;

    public Task<Result<PropertyPage>> ListPropertiesAsync(int page, CancellationToken cancellationToken = default) =>
        SendAsync<PropertyPage>(HttpMethod.Get, $"properties?orderBy=name&orderDirection=asc&pageNumber={page}&pageSize={PageSize}", cancellationToken);

    public Task<Result<Guid>> CreatePropertyAsync(PropertyInput input, CancellationToken cancellationToken = default) =>
        SendAsync<Guid>(HttpMethod.Post, "properties", cancellationToken, JsonContent.Create(input));

    public Task<Result<bool>> UpdatePropertyAsync(Guid id, PropertyInput input, CancellationToken cancellationToken = default) =>
        SendEmptyAsync(HttpMethod.Put, $"properties/{id}", cancellationToken, JsonContent.Create(input));

    public Task<Result<bool>> DeletePropertyAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendEmptyAsync(HttpMethod.Delete, $"properties/{id}", cancellationToken);

    public Task<Result<Property>> GetPropertyAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendAsync<Property>(HttpMethod.Get, $"properties/{id}", cancellationToken);

    public Task<Result<AccommodationPage>> ListAccommodationsAsync(Guid propertyId, int page, CancellationToken cancellationToken = default) =>
        SendAsync<AccommodationPage>(HttpMethod.Get,
            $"properties/{propertyId}/accommodations?orderBy=name&orderDirection=asc&pageNumber={page}&pageSize={PageSize}", cancellationToken);

    public Task<Result<Guid>> CreateAccommodationAsync(Guid propertyId, AccommodationInput input, CancellationToken cancellationToken = default) =>
        SendAsync<Guid>(HttpMethod.Post, $"properties/{propertyId}/accommodations", cancellationToken, JsonContent.Create(input));

    public Task<Result<bool>> UpdateAccommodationAsync(Guid propertyId, Guid id, AccommodationInput input, CancellationToken cancellationToken = default) =>
        SendEmptyAsync(HttpMethod.Put, $"properties/{propertyId}/accommodations/{id}", cancellationToken, JsonContent.Create(input));

    public Task<Result<bool>> DeleteAccommodationAsync(Guid propertyId, Guid id, CancellationToken cancellationToken = default) =>
        SendEmptyAsync(HttpMethod.Delete, $"properties/{propertyId}/accommodations/{id}", cancellationToken);

    public async Task<Result<UploadToken>> GetUploadTokenAsync(Guid propertyId, Guid? accommodationId, string originalFileName, CancellationToken cancellationToken = default)
    {
        var path = accommodationId is { } id ? $"properties/{propertyId}/accommodations/{id}/upload-token" : $"properties/{propertyId}/upload-token";
        var result = await SendAsync<UploadToken>(HttpMethod.Get, $"{path}?originalFileName={Uri.EscapeDataString(originalFileName)}", cancellationToken);
        if (result.IsSuccess && (!Uri.TryCreate(result.Value.Url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")))
        {
            logger.LogError("PropertyManagement returned an upload token without a valid HTTP URL.");
            return HttpErrors.OperationFailed;
        }

        return result;
    }

    private async Task<Result<T>> SendAsync<T>(HttpMethod method, string path, CancellationToken cancellationToken, HttpContent? content = null)
    {
        using var request = new HttpRequestMessage(method, path) { Content = content };
        try
        {
            using var response = await httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return await ReadProblemAsync(response, cancellationToken);
            }

            var value = await response.Content.ReadFromJsonAsync<T>(cancellationToken);
            if (value is null)
            {
                logger.LogError("PropertyManagement returned an empty required response.");
                return HttpErrors.OperationFailed;
            }

            return Result.Success(value);
        }
        catch (AuthenticationException exception)
        {
            return exception.RequiresSignIn ? HttpErrors.AuthenticationRequired
                : new HttpError(HttpErrors.OperationFailed.Code, HttpErrors.OperationFailed.Description, exception.StatusCode);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or JsonException
            || exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogError("PropertyManagement request failed ({ExceptionType}, HResult {HResult}). {StackTrace}",
                exception.GetType().FullName, exception.HResult, exception.StackTrace);
            return HttpErrors.OperationFailed;
        }
    }

    private async Task<Result<bool>> SendEmptyAsync(HttpMethod method, string path, CancellationToken cancellationToken, HttpContent? content = null)
    {
        using var request = new HttpRequestMessage(method, path) { Content = content };
        try
        {
            using var response = await httpClient.SendAsync(request, cancellationToken);
            return response.IsSuccessStatusCode ? Result.Success(true)
                : Result.Failure<bool>(await ReadProblemAsync(response, cancellationToken));
        }
        catch (AuthenticationException exception)
        {
            return exception.RequiresSignIn ? HttpErrors.AuthenticationRequired
                : new HttpError(HttpErrors.OperationFailed.Code, HttpErrors.OperationFailed.Description, exception.StatusCode);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or JsonException
            || exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogError("PropertyManagement request failed ({ExceptionType}, HResult {HResult}). {StackTrace}",
                exception.GetType().FullName, exception.HResult, exception.StackTrace);
            return HttpErrors.OperationFailed;
        }
    }

    private async Task<Error> ReadProblemAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            return HttpErrors.AuthenticationRequired;
        }

        if ((int)response.StatusCode >= 500)
        {
            logger.LogError("PropertyManagement returned HTTP {StatusCode}.", (int)response.StatusCode);
            return HttpErrors.Upstream((int)response.StatusCode);
        }

        return await ServiceProblem.ReadAsync(response, cancellationToken);
    }
}
