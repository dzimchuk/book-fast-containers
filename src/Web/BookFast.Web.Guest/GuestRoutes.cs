namespace BookFast.Web.Guest;

internal static class GuestRoutes
{
    public const string Home = "/";

    public const string Search = "/search";

    public const string Review = "/book";

    /// <summary>Where a signed-in user who is not a Guest (e.g. a provider account) is sent when they open a page that needs the Customer role.</summary>
    public const string UseAGuestAccount = "/use-a-guest-account";

    public static string AccommodationDetail(Guid accommodationId) => $"/accommodations/{accommodationId}";

    public const string MyReservations = "/reservations";

    public static string Reservation(Guid reservationId) => $"/reservations/{reservationId}";

    public static string SignIn(string returnUrl) => $"/authentication/login?returnUrl={Uri.EscapeDataString(returnUrl)}";

    public static string SignUp(string returnUrl) => $"/authentication/register?returnUrl={Uri.EscapeDataString(returnUrl)}";

    public const string SignOut = "/authentication/logout";
}
