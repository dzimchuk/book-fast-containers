using System.Globalization;

namespace BookFast.Web.Guest.Search;

internal static class Display
{
    private static readonly Dictionary<string, string> Symbols = new(StringComparer.OrdinalIgnoreCase)
    {
        ["USD"] = "$",
        ["EUR"] = "€",
        ["GBP"] = "£",
    };

    /// <summary>"$120", "$120.50"; currencies without a known symbol are suffixed by their code ("120 CHF").</summary>
    public static string Money(Money money)
    {
        var amount = money.Amount.ToString(money.Amount % 1 == 0 ? "N0" : "N2", CultureInfo.InvariantCulture);
        return Symbols.TryGetValue(money.Currency, out var symbol) ? symbol + amount : $"{amount} {money.Currency}";
    }
}
