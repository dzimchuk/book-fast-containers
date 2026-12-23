using System.Text.Json;
using Microsoft.AspNetCore.Http.Extensions;
using BookFast.Common.SeedWork;
using BookFast.Web.Common.Http;

namespace BookFast.Web.Guest.Search;

internal sealed class SearchClient(HttpClient httpClient, ILogger<SearchClient> logger)
{
    public const int PageSize = 10;

    public Task<Result<SearchResultPage>> SearchAsync(SearchFilters filters, CancellationToken cancellationToken = default)
    {
        var query = new QueryBuilder();

        if (!string.IsNullOrWhiteSpace(filters.Query))
        {
            query.Add("query", filters.Query);
        }

        if (!string.IsNullOrWhiteSpace(filters.City))
        {
            query.Add("city", filters.City);
        }

        if (!string.IsNullOrWhiteSpace(filters.Country))
        {
            query.Add("country", filters.Country);
        }

        if (filters.Bedrooms is { } bedrooms)
        {
            query.Add("bedrooms", bedrooms.ToString());
        }

        query.Add("facilities", filters.Facilities.Where(f => !string.IsNullOrWhiteSpace(f)));
        query.Add("pageNumber", filters.Page.ToString());
        query.Add("pageSize", PageSize.ToString());

        return GetAsync<SearchResultPage>("search" + query.ToQueryString(), cancellationToken);
    }

    public async Task<Result<SearchResultItem?>> GetAsync(Guid accommodationId, CancellationToken cancellationToken = default)
    {
        var result = await GetAsync<SearchResultItem>($"search/{accommodationId}", cancellationToken);
        if (result.IsFailure)
        {
            return result.Error.StatusCode() == 404 ? Result.Success<SearchResultItem?>(null) : result.Error;
        }

        return Result.Success<SearchResultItem?>(result.Value);
    }

    private async Task<Result<T>> GetAsync<T>(string path, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await httpClient.GetAsync(path, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                if ((int)response.StatusCode >= 500)
                {
                    logger.LogError("Search returned HTTP {StatusCode}.", (int)response.StatusCode);
                }

                return HttpErrors.Upstream((int)response.StatusCode);
            }

            var value = await response.Content.ReadFromJsonAsync<T>(cancellationToken);
            if (value is null)
            {
                logger.LogError("Search returned an empty required response.");
                return HttpErrors.OperationFailed;
            }

            return Result.Success(value);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or JsonException
            || exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogError("Search request failed ({ExceptionType}, HResult {HResult}). {StackTrace}",
                exception.GetType().FullName, exception.HResult, exception.StackTrace);
            return HttpErrors.OperationFailed;
        }
    }
}
