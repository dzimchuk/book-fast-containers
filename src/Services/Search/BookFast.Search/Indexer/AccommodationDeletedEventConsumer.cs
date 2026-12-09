using BookFast.PropertyManagement.Integration;
using MassTransit;

namespace BookFast.Search.Indexer
{
    internal class AccommodationDeletedEventConsumer : IConsumer<AccommodationDeletedEvent>
    {
        public Task Consume(ConsumeContext<AccommodationDeletedEvent> context)
        {
            var message = context.Message;

            return context.SendIndexCommandAsync(new DeleteAccommodation
            {
                AccommodationId = message.AccommodationId,
                TenantId = message.TenantId,
                PropertyId = message.PropertyId,
                OccurredAt = message.OccurredAt,
            });
        }
    }
}
