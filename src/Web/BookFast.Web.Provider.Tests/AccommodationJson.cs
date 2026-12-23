using System.Text.Json;

namespace BookFast.Web.Provider.Tests;

internal static class AccommodationJson
{
    public static object Money(decimal amount, string currency) => new { amount, currency };

    public static object AccommodationObject(
        string name,
        string? id = null,
        string propertyId = "5a0d3c1e-7b24-4d58-9f0e-8c3b2a6d4e11",
        int? bedrooms = 2,
        int quantity = 3,
        object? minPrice = null,
        object? maxPrice = null,
        string[]? facilities = null,
        string[]? images = null) =>
        new
        {
            id = id ?? Guid.NewGuid().ToString(),
            propertyId,
            name,
            description = $"{name} description",
            bedrooms,
            images = images ?? [],
            quantity,
            priceRange = minPrice is null && maxPrice is null ? null : new { minPrice, maxPrice },
            facilities = facilities ?? [],
            isActive = true,
        };

    public static string List(params object[] accommodations) =>
        JsonSerializer.Serialize(new
        {
            pageNumber = 1,
            totalPages = 1,
            totalRecords = accommodations.Length,
            records = accommodations,
        });
}
