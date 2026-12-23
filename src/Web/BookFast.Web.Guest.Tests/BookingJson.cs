using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace BookFast.Web.Guest.Tests;

internal static class BookingJson
{
    public static JsonObject Reservation(
        Guid? id = null,
        Guid? accommodationId = null,
        string checkIn = "2030-03-01",
        string checkOut = "2030-03-04",
        int units = 2,
        string rate = "100.00",
        string price = "600.00",
        string currency = "USD",
        string status = "Pending",
        DateTimeOffset? expiresAt = null) =>
        new()
        {
            ["id"] = (id ?? Guid.NewGuid()).ToString(),
            ["accommodationId"] = (accommodationId ?? Guid.NewGuid()).ToString(),
            ["checkIn"] = checkIn,
            ["checkOut"] = checkOut,
            ["units"] = units,
            ["rate"] = new JsonObject { ["amount"] = rate, ["currency"] = currency },
            ["price"] = new JsonObject { ["amount"] = price, ["currency"] = currency },
            ["status"] = status,
            ["expiresAt"] = (expiresAt ?? DateTimeOffset.Parse("2030-01-01T10:15:00+00:00")).ToString("O"),
        };

    public static HttpResponseMessage Problem(HttpStatusCode status, string code, string? detail = null) =>
        new(status)
        {
            Content = new StringContent(
                new JsonObject { ["type"] = "problem", ["title"] = code, ["status"] = (int)status, ["detail"] = detail }.ToJsonString(),
                Encoding.UTF8,
                "application/problem+json"),
        };

    public static HttpResponseMessage Json(HttpStatusCode status, JsonObject body) =>
        new(status) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };

    public static HttpResponseMessage List(params JsonObject[] reservations) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(new JsonArray(reservations.Select(r => (JsonNode)r.DeepClone()).ToArray()).ToJsonString(), Encoding.UTF8, "application/json"),
        };
}
