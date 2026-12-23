namespace BookFast.Web.Guest.Search;

public sealed class AccommodationLabel
{
    public SearchResultItem? Item { get; init; }

    public bool IsUnavailable { get; init; }

    public string? Photo => Item?.Images.FirstOrDefault(image => !string.IsNullOrWhiteSpace(image));
}

internal sealed class AccommodationNames(SearchClient search)
{
    public async Task<IReadOnlyDictionary<Guid, AccommodationLabel>> FindAsync(IEnumerable<Guid> accommodationIds, CancellationToken cancellationToken = default)
    {
        var ids = accommodationIds.Distinct().ToList();
        var labels = await Task.WhenAll(ids.Select(id => FindAsync(id, cancellationToken)));
        return ids.Zip(labels).ToDictionary(pair => pair.First, pair => pair.Second);
    }

    public async Task<AccommodationLabel> FindAsync(Guid accommodationId, CancellationToken cancellationToken = default)
    {
        var result = await search.GetAsync(accommodationId, cancellationToken);
        return result.IsSuccess ? new AccommodationLabel { Item = result.Value } : new AccommodationLabel { IsUnavailable = true };
    }
}
