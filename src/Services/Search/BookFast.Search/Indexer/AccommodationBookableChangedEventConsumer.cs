using BookFast.Booking.Integration;
using MassTransit;

namespace BookFast.Search.Indexer
{
    internal class AccommodationBookableChangedEventConsumer : IConsumer<AccommodationBookableChanged>
    {
        public Task Consume(ConsumeContext<AccommodationBookableChanged> context)
        {
            var message = context.Message;

            return context.SendIndexCommandAsync(new ApplyBookableChange
            {
                AccommodationId = message.AccommodationId,
                Bookable = message.Bookable,
                Rate = message.Rate,
                OccurredAt = message.OccurredAt,
            });
        }
    }
}
