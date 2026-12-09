using BookFast.Common.Domain;

namespace BookFast.Search.Indexer
{
    internal interface IAccommodationIndexCommand
    {
        Guid AccommodationId { get; }
    }

    internal record UpsertAccommodation : IAccommodationIndexCommand
    {
        public Guid AccommodationId { get; init; }
        public string TenantId { get; init; }
        public Guid PropertyId { get; init; }
        public string Name { get; init; }
        public string Description { get; init; }
        public int? Bedrooms { get; init; }
        public string[] Images { get; init; }
        public string[] Facilities { get; init; }
        public DateTimeOffset OccurredAt { get; init; }
    }

    internal record ApplyBookableChange : IAccommodationIndexCommand
    {
        public Guid AccommodationId { get; init; }
        public bool Bookable { get; init; }
        public Money Rate { get; init; }
        public DateTimeOffset OccurredAt { get; init; }
    }

    internal record DeleteAccommodation : IAccommodationIndexCommand
    {
        public Guid AccommodationId { get; init; }
        public string TenantId { get; init; }
        public Guid PropertyId { get; init; }
        public DateTimeOffset OccurredAt { get; init; }
    }

    internal record ReindexAccommodation : IAccommodationIndexCommand
    {
        public Guid AccommodationId { get; init; }
    }
}
