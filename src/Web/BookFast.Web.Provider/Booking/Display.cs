using System.Globalization;

namespace BookFast.Web.Provider.Booking;

internal static class Display
{
    private static readonly Dictionary<string, string> Symbols = new(StringComparer.OrdinalIgnoreCase)
    {
        ["USD"] = "$",
        ["EUR"] = "€",
        ["GBP"] = "£",
    };

    /// <summary>"€480", "€95.50"; currencies without a known symbol are suffixed by their code ("480 CHF").</summary>
    public static string Money(Money money)
    {
        var amount = money.Amount.ToString(money.Amount % 1 == 0 ? "N0" : "N2", CultureInfo.InvariantCulture);
        return Symbols.TryGetValue(money.Currency, out var symbol) ? symbol + amount : $"{amount} {money.Currency}";
    }

    /// <summary>"1 Jul 2026", the same in every culture so the page reads the same for every provider.</summary>
    public static string Date(DateOnly date) => date.ToString("d MMM yyyy", CultureInfo.InvariantCulture);
}
