using BookFast.Search.Store;
using MassTransit;

namespace BookFast.Search.Indexer
{
    /// <summary>Fans out a property change into a series of accommodation reindex commands.</summary>
    internal class ReindexPropertyAccommodationsConsumer(AccommodationIndex index) : IConsumer<ReindexPropertyAccommodations>
    {
        public async Task Consume(ConsumeContext<ReindexPropertyAccommodations> context)
        {
            var accommodationIds = await index.GetAccommodationIdsAsync(context.Message.PropertyId, context.CancellationToken);

            foreach (var accommodationId in accommodationIds)
            {
                await context.SendIndexCommandAsync(new ReindexAccommodation { AccommodationId = accommodationId });
            }
        }
    }
}
