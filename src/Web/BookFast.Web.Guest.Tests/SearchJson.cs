using System.Text.Json.Nodes;

namespace BookFast.Web.Guest.Tests;

internal static class SearchJson
{
    public static string Page(int pageNumber, params JsonObject[] records) =>
        new JsonObject
        {
            ["pageNumber"] = pageNumber,
            ["records"] = new JsonArray(records.Select(r => (JsonNode)r).ToArray()),
        }.ToJsonString();

    public static string EmptyPage(int pageNumber = 1) => Page(pageNumber);

    public static JsonObject Accommodation(
        string name = "Sea View Suite",
        string description = "Bright suite facing the harbour.",
        string propertyName = "Harbour Hotel",
        string propertyDescription = "A family-run hotel on the old quay.",
        double? latitude = null,
        double? longitude = null,
        string city = "Lisbon",
        string country = "Portugal",
        int? bedrooms = 2,
        string[]? images = null,
        string[]? facilities = null,
        string price = "120.5",
        string currency = "USD",
        Guid? id = null)
    {
        var record = new JsonObject
        {
            ["accommodationId"] = (id ?? Guid.NewGuid()).ToString(),
            ["propertyId"] = Guid.NewGuid().ToString(),
            ["name"] = name,
            ["description"] = description,
            ["propertyName"] = propertyName,
            ["propertyDescription"] = propertyDescription,
            ["city"] = city,
            ["country"] = country,
            ["images"] = new JsonArray((images ?? []).Select(i => (JsonNode)JsonValue.Create(i)!).ToArray()),
            ["facilities"] = new JsonArray((facilities ?? []).Select(f => (JsonNode)JsonValue.Create(f)!).ToArray()),
            ["price"] = new JsonObject { ["amount"] = price, ["currency"] = currency },
        };

        if (latitude is not null && longitude is not null)
        {
            record["latitude"] = latitude;
            record["longitude"] = longitude;
        }

        if (bedrooms is not null)
        {
            record["bedrooms"] = bedrooms;
        }

        return record;
    }
}
