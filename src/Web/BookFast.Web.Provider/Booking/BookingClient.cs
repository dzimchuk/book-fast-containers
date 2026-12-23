using System.Net;
using System.Text.Json;
using BookFast.Common.SeedWork;
using BookFast.Web.Common.Authentication;
using BookFast.Web.Common.Http;

namespace BookFast.Web.Provider.Booking;

public sealed class BookingClient(HttpClient httpClient, ILogger<BookingClient> logger)
{
    /// <summary>The tenant's Reservations, latest check-in first. Booking does not page this list.</summary>
    public async Task<Result<List<ProviderReservation>>> ListReservationsAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await httpClient.GetAsync("reservations/provider", cancellationToken);
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                return HttpErrors.AuthenticationRequired;
            }

            if (!response.IsSuccessStatusCode)
            {
                logger.LogError("Booking returned HTTP {StatusCode}.", (int)response.StatusCode);
                return HttpErrors.Upstream((int)response.StatusCode);
            }

            var reservations = await response.Content.ReadFromJsonAsync<List<ProviderReservation>>(cancellationToken);
            if (reservations is null)
            {
                logger.LogError("Booking returned an empty required response.");
                return HttpErrors.OperationFailed;
            }

            return reservations;
        }
        catch (AuthenticationException exception)
        {
            return exception.RequiresSignIn ? HttpErrors.AuthenticationRequired
                : new HttpError(HttpErrors.OperationFailed.Code, HttpErrors.OperationFailed.Description, exception.StatusCode);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or JsonException
            || exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogError("Booking request failed ({ExceptionType}, HResult {HResult}). {StackTrace}",
                exception.GetType().FullName, exception.HResult, exception.StackTrace);
            return HttpErrors.OperationFailed;
        }
    }
}
