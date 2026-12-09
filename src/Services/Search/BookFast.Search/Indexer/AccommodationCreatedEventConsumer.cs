using BookFast.PropertyManagement.Integration;
using MassTransit;

namespace BookFast.Search.Indexer
{
    internal class AccommodationCreatedEventConsumer : IConsumer<AccommodationCreatedEvent>
    {
        public Task Consume(ConsumeContext<AccommodationCreatedEvent> context)
        {
            var message = context.Message;

            return context.SendIndexCommandAsync(new UpsertAccommodation
            {
                AccommodationId = message.AccommodationId,
                TenantId = message.TenantId,
                PropertyId = message.PropertyId,
                Name = message.Name,
                Description = message.Description,
                Bedrooms = message.Bedrooms,
                Images = message.Images,
                Facilities = message.Facilities,
                OccurredAt = message.OccurredAt,
            });
        }
    }
}
