using MassTransit;

namespace BookFast.Search.Indexer
{
    internal static class AccommodationIndexCommandExtensions
    {
        /// <summary>
        /// Sends the command to the index writer queue.
        /// </summary>
        public static async Task SendIndexCommandAsync<TCommand>(this ConsumeContext context, TCommand command)
            where TCommand : class, IAccommodationIndexCommand
        {
            if (!EndpointConvention.TryGetDestinationAddress<TCommand>(out var address))
            {
                throw new InvalidOperationException($"No destination is mapped for {typeof(TCommand).Name}.");
            }

            var endpoint = await context.GetSendEndpoint(address);

            await endpoint.Send(command, sendContext =>
            {
                if (sendContext is ServiceBusSendContext serviceBusContext || sendContext.TryGetPayload(out serviceBusContext))
                {
                    serviceBusContext.SessionId = command.AccommodationId.ToString();
                }
            }, context.CancellationToken);
        }
    }
}
