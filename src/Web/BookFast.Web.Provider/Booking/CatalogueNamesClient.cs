using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BookFast.Common.SeedWork;
using BookFast.Web.Common.Authentication;
using BookFast.Web.Common.Http;

namespace BookFast.Web.Provider.Booking;

public sealed class CatalogueNamesClient(HttpClient httpClient, ILogger<CatalogueNamesClient> logger)
{
    public async Task<Result<IReadOnlyDictionary<Guid, AccommodationName>>> ListAccommodationNamesAsync(CancellationToken cancellationToken = default)
    {
        var properties = await ListAsync("properties", cancellationToken);
        if (properties.IsFailure)
        {
            return properties.Error;
        }

        var pages = await Task.WhenAll(properties.Value.Records.Select(async property =>
            (Property: property, Page: await ListAsync($"properties/{property.Id}/accommodations", cancellationToken))));
        var failed = pages.FirstOrDefault(page => page.Page.IsFailure && page.Page.Error.RequiresSignIn());
        if (failed.Page is not null)
        {
            return failed.Page.Error;
        }

        var error = pages.FirstOrDefault(page => page.Page.IsFailure).Page;
        if (error is not null)
        {
            return error.Error;
        }

        return Result.Success<IReadOnlyDictionary<Guid, AccommodationName>>(pages.SelectMany(page => page.Page.Value.Records
            .Select(accommodation => (accommodation.Id, Name: new AccommodationName(accommodation.Name, page.Property.Name))))
            .ToDictionary(pair => pair.Id, pair => pair.Name));
    }

    private async Task<Result<CatalogueList>> ListAsync(string url, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await httpClient.GetAsync(url, cancellationToken);
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                return HttpErrors.AuthenticationRequired;
            }

            if (!response.IsSuccessStatusCode)
            {
                logger.LogError("Catalogue lookup returned HTTP {StatusCode}.", (int)response.StatusCode);
                return HttpErrors.Upstream((int)response.StatusCode);
            }

            var page = await response.Content.ReadFromJsonAsync<CatalogueList>(cancellationToken);
            if (page is null)
            {
                logger.LogError("Catalogue lookup returned an empty required response.");
                return HttpErrors.OperationFailed;
            }

            return page;
        }
        catch (AuthenticationException exception)
        {
            return exception.RequiresSignIn ? HttpErrors.AuthenticationRequired
                : new HttpError(HttpErrors.OperationFailed.Code, HttpErrors.OperationFailed.Description, exception.StatusCode);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or JsonException
            || exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogError("Catalogue lookup failed ({ExceptionType}, HResult {HResult}). {StackTrace}",
                exception.GetType().FullName, exception.HResult, exception.StackTrace);
            return HttpErrors.OperationFailed;
        }
    }

    private sealed class CatalogueList
    {
        public List<CatalogueEntry> Records { get; set; } = [];
    }

    private sealed class CatalogueEntry
    {
        public Guid Id { get; set; }

        public string Name { get; set; } = "";
    }
}

public sealed record AccommodationName(string Accommodation, string Property);
