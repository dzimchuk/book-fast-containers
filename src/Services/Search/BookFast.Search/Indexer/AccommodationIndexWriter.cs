using BookFast.Search.Store;
using MassTransit;

namespace BookFast.Search.Indexer
{
    internal class AccommodationIndexWriter(AccommodationIndex index) :
        IConsumer<UpsertAccommodation>,
        IConsumer<ApplyBookableChange>,
        IConsumer<DeleteAccommodation>,
        IConsumer<ReindexAccommodation>
    {
        public Task Consume(ConsumeContext<UpsertAccommodation> context)
        {
            var message = context.Message;

            return index.UpsertAsync(new AccommodationIndexRecord
            {
                AccommodationId = message.AccommodationId,
                TenantId = message.TenantId,
                PropertyId = message.PropertyId.ToString(),
                Name = message.Name,
                Description = message.Description,
                Bedrooms = message.Bedrooms,
                OwnImages = message.Images ?? [],
                OwnFacilities = message.Facilities ?? [],
                AccommodationOccurredAt = message.OccurredAt,
            }, context.CancellationToken);
        }

        public Task Consume(ConsumeContext<ApplyBookableChange> context)
        {
            var message = context.Message;

            return index.ApplyBookableChangedAsync(message.AccommodationId, message.Bookable, message.Rate, message.OccurredAt, context.CancellationToken);
        }

        public Task Consume(ConsumeContext<DeleteAccommodation> context)
        {
            var message = context.Message;

            return index.DeleteAsync(message.AccommodationId, message.TenantId, message.PropertyId, message.OccurredAt, context.CancellationToken);
        }

        public Task Consume(ConsumeContext<ReindexAccommodation> context) =>
            index.ReindexAccommodationAsync(context.Message.AccommodationId, context.CancellationToken);
    }
}
