using System.Text.Json;
using System.Text.RegularExpressions;

namespace BookFast.Web.Provider.Tests;

internal static class ReservationsJson
{
    public static object Reservation(
        Guid accommodationId,
        string checkIn,
        string checkOut,
        int units = 1,
        string price = "240.00",
        string status = "Confirmed") =>
        new
        {
            id = Guid.NewGuid(),
            accommodationId,
            checkIn,
            checkOut,
            units,
            rate = new { amount = "120.00", currency = "EUR" },
            price = new { amount = price, currency = "EUR" },
            status,
            expiresAt = "2026-07-01T10:15:00+00:00",
        };

    public static string List(params object[] reservations) => JsonSerializer.Serialize(reservations);

    public static void ServeCatalogue(this FakeServiceHandler propertyManagement, params CataloguedProperty[] properties) =>
        propertyManagement.Responder = request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path == "/api/properties")
            {
                return Ok(PropertyManagementJson.List(properties.Select(p => PropertyManagementJson.PropertyObject(p.Name, id: p.Id.ToString())).ToArray()));
            }

            var match = Regex.Match(path, "^/api/properties/(?<id>[^/]+)/accommodations$");
            if (match.Success && properties.FirstOrDefault(p => p.Id.ToString() == match.Groups["id"].Value) is { } property)
            {
                return Ok(PropertyManagementJson.List(property.Accommodations
                    .Select(a => (object)new { id = a.Id, propertyId = property.Id, name = a.Name, quantity = 3, isActive = true })
                    .ToArray()));
            }

            return new HttpResponseMessage(System.Net.HttpStatusCode.NotFound);
        };

    private static HttpResponseMessage Ok(string json) =>
        new(System.Net.HttpStatusCode.OK) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };
}

internal sealed record CataloguedProperty(Guid Id, string Name, params CataloguedAccommodation[] Accommodations);

internal sealed record CataloguedAccommodation(Guid Id, string Name);
