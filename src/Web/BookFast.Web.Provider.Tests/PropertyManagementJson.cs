using System.Text.Json;

namespace BookFast.Web.Provider.Tests;

internal static class PropertyManagementJson
{
    public static string Property(
        string name,
        string city = "Lisbon",
        string country = "Portugal",
        string[]? facilities = null,
        string? id = null) =>
        JsonSerializer.Serialize(PropertyObject(name, city, country, facilities, id));

    public static string List(params object[] properties) =>
        JsonSerializer.Serialize(new
        {
            pageNumber = 1,
            totalPages = 1,
            totalRecords = properties.Length,
            records = properties,
        });

    public static object PropertyObject(
        string name,
        string city = "Lisbon",
        string country = "Portugal",
        string[]? facilities = null,
        string? id = null,
        string[]? images = null) =>
        new
        {
            id = id ?? Guid.NewGuid().ToString(),
            name,
            description = $"{name} description",
            address = new { country, state = "Lisboa", city, street = "Rua Augusta 1", zipCode = "1100-053" },
            location = new { longitude = -9.13, latitude = 38.71 },
            images = images ?? [],
            facilities = facilities ?? [],
            isActive = true,
        };

    public static string Validation(params (string Code, string Message)[] failures)
    {
        var body = new Dictionary<string, object>
        {
            ["type"] = "https://tools.ietf.org/html/rfc7231#section-6.5.1",
            ["title"] = "General.Validation",
            ["status"] = 400,
            ["detail"] = "One or more validation errors occurred",
        };
        foreach (var (code, message) in failures)
        {
            body[code] = message;
        }

        return JsonSerializer.Serialize(body);
    }

    public static string Problem(string code, int status, string detail) =>
        JsonSerializer.Serialize(new { type = "https://tools.ietf.org/html/rfc7231#section-6.5.1", title = code, status, detail });
}
