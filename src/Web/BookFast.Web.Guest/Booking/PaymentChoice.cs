namespace BookFast.Web.Guest.Booking;

internal static class PaymentChoice
{
    public static PaymentOutcome Outcome(bool declineRequested, IHostEnvironment environment) =>
        declineRequested && environment.IsDevelopment() ? PaymentOutcome.Decline : PaymentOutcome.Settle;
}
