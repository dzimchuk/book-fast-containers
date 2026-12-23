using Microsoft.AspNetCore.Http.Extensions;

namespace BookFast.Web.Guest.Search;

internal sealed record SearchFilters(
    string? Query = null,
    string? City = null,
    string? Country = null,
    int? Bedrooms = null,
    IReadOnlyList<string>? Facilities = null,
    int Page = 1)
{
    public IReadOnlyList<string> Facilities { get; init; } = Facilities ?? [];

    public string ToUrl(int? page = null)
    {
        var query = new QueryBuilder();
        Add(query, "q", Query);
        Add(query, "city", City);
        Add(query, "country", Country);
        if (Bedrooms is { } bedrooms)
        {
            query.Add("bedrooms", bedrooms.ToString());
        }

        query.Add("facilities", Facilities);

        var target = page ?? Page;
        if (target > 1)
        {
            query.Add("page", target.ToString());
        }

        return GuestRoutes.Search + query.ToQueryString();
    }

    private static void Add(QueryBuilder query, string key, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            query.Add(key, value);
        }
    }
}
