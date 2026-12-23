using System.Net;
using System.Text.Json;
using BookFast.Common.SeedWork;
using BookFast.Web.Common.Authentication;
using BookFast.Web.Common.Http;

namespace BookFast.Web.Guest.Booking;

internal sealed class BookingClient(HttpClient httpClient, ILogger<BookingClient> logger)
{
    /// <summary>Creates a Pending Reservation.</summary>
    public Task<Result<GuestReservation>> ReserveAsync(Guid accommodationId, DateOnly checkIn, DateOnly checkOut, int units, CancellationToken cancellationToken = default) =>
        SendAsync<GuestReservation>(new HttpRequestMessage(HttpMethod.Post, "reservations")
        {
            Content = JsonContent.Create(new { accommodationId, checkIn, checkOut, units }),
        }, cancellationToken);

    public async Task<Result<GuestReservation?>> GetReservationAsync(Guid reservationId, CancellationToken cancellationToken = default)
    {
        var result = await SendAsync<GuestReservation>(new HttpRequestMessage(HttpMethod.Get, $"reservations/{reservationId}"), cancellationToken);
        if (result.IsFailure)
        {
            return result.Error.StatusCode() == 404 ? Result.Success<GuestReservation?>(null) : result.Error;
        }

        return Result.Success<GuestReservation?>(result.Value);
    }

    public Task<Result<List<GuestReservation>>> ListReservationsAsync(CancellationToken cancellationToken = default) =>
        SendAsync<List<GuestReservation>>(new HttpRequestMessage(HttpMethod.Get, "reservations"), cancellationToken);

    /// <summary>
    /// Cancels a Confirmed Reservation whose Stay hasn't ended.
    /// </summary>
    public Task<Result<GuestReservation>> CancelAsync(Guid reservationId, CancellationToken cancellationToken = default) =>
        SendAsync<GuestReservation>(new HttpRequestMessage(HttpMethod.Post, $"reservations/{reservationId}/cancel"), cancellationToken);

    /// <summary>
    /// Submits a payment. Success (202) only acknowledges it: a <see cref="PaymentOutcome.Settle"/> confirms the Reservation a moment later,
    /// a <see cref="PaymentOutcome.Decline"/> leaves it Pending.
    /// </summary>
    public Task<Result<GuestReservation>> PayAsync(Guid reservationId, PaymentOutcome outcome, CancellationToken cancellationToken = default) =>
        SendAsync<GuestReservation>(new HttpRequestMessage(HttpMethod.Post, $"reservations/{reservationId}/pay?outcome={outcome}"), cancellationToken);

    private async Task<Result<T>> SendAsync<T>(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using (request)
        {
            try
            {
                using var response = await httpClient.SendAsync(request, cancellationToken);
                if (response.StatusCode == HttpStatusCode.Unauthorized)
                {
                    return HttpErrors.AuthenticationRequired;
                }

                if (!response.IsSuccessStatusCode)
                {
                    if ((int)response.StatusCode >= 500)
                    {
                        logger.LogError("Booking returned HTTP {StatusCode}.", (int)response.StatusCode);
                        return HttpErrors.Upstream((int)response.StatusCode);
                    }

                    return await BookingProblem.ReadAsync(response, cancellationToken);
                }

                var value = await response.Content.ReadFromJsonAsync<T>(cancellationToken);
                if (value is null)
                {
                    logger.LogError("Booking returned an empty required response.");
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
                logger.LogError("Booking request failed ({ExceptionType}, HResult {HResult}). {StackTrace}",
                    exception.GetType().FullName, exception.HResult, exception.StackTrace);
                return HttpErrors.OperationFailed;
            }
        }
    }
}
