using BookFast.Common.Infrastructure;
using MassTransit;
using MassTransit.Middleware;

namespace BookFast.Search.Indexer
{
    internal static class ServiceCollectionExtensions
    {
        public static void AddSearchIndexer(this IServiceCollection services, IConfiguration configuration)
        {
            services.AddMassTransit(configuration, ConfigureMassTransit);
        }

        private static void ConfigureMassTransit(IBusRegistrationConfigurator config)
        {
            var endpointNameFormatter = new KebabCaseEndpointNameFormatter(prefix: "search", includeNamespace: false);
            config.SetEndpointNameFormatter(endpointNameFormatter);

            config.AddConsumer<AccommodationCreatedEventConsumer>();
            config.AddConsumer<AccommodationUpdatedEventConsumer>();
            config.AddConsumer<AccommodationDeletedEventConsumer>();
            config.AddConsumer<PropertyCreatedEventConsumer>();
            config.AddConsumer<PropertyUpdatedEventConsumer>();
            config.AddConsumer<PropertyDeactivatedEventConsumer>();

            config.AddConsumer<AccommodationBookableChangedEventConsumer>();

            config.AddConsumer<ReindexPropertyAccommodationsConsumer>();
            config.AddConsumer<AccommodationIndexWriter>();

            var reindexEndpointName = endpointNameFormatter.Consumer<ReindexPropertyAccommodationsConsumer>();
            EndpointConvention.Map<ReindexPropertyAccommodations>(new Uri($"queue:{reindexEndpointName}"));

            var writerEndpointName = endpointNameFormatter.Consumer<AccommodationIndexWriter>();
            var writerEndpointAddress = new Uri($"queue:{writerEndpointName}");

            EndpointConvention.Map<UpsertAccommodation>(writerEndpointAddress);
            EndpointConvention.Map<ApplyBookableChange>(writerEndpointAddress);
            EndpointConvention.Map<DeleteAccommodation>(writerEndpointAddress);
            EndpointConvention.Map<ReindexAccommodation>(writerEndpointAddress);

            config.AddConfigureEndpointsCallback((name, endpointConfig) =>
            {
                endpointConfig.UseMessageRetry(r => r.Intervals(500, 1000));

                if (name.Equals(reindexEndpointName, StringComparison.OrdinalIgnoreCase))
                {
                    endpointConfig.ConfigureMessageTopology<ReindexPropertyAccommodations>(false); 
                }

                if (name.Equals(writerEndpointName, StringComparison.OrdinalIgnoreCase))
                {
                    ConfigureWriterEndpoint(endpointConfig);
                }
            });
        }

        // Index writes are sent to this queue, and must run one at a time per accommodation.
        // Azure Service Bus (the cloud transport, multiple Search instances): the queue is session-enabled and the sender sets
        // the accommodation id as the session id, so one session owner at a time exists across all instances.
        // Other transports (local RabbitMQ, a single instance) have no sessions: partition in-process by accommodation id instead.
        private static void ConfigureWriterEndpoint(IReceiveEndpointConfigurator endpointConfig)
        {
            endpointConfig.ConfigureMessageTopology<UpsertAccommodation>(false);
            endpointConfig.ConfigureMessageTopology<ApplyBookableChange>(false);
            endpointConfig.ConfigureMessageTopology<DeleteAccommodation>(false);
            endpointConfig.ConfigureMessageTopology<ReindexAccommodation>(false);

            if (endpointConfig is IServiceBusEndpointConfigurator serviceBusEndpoint)
            {
                serviceBusEndpoint.RequiresSession = true;
                serviceBusEndpoint.MaxConcurrentCallsPerSession = 1;

                return;
            }

            var partitioner = new Partitioner(32, new Murmur3UnsafeHashGenerator());

            endpointConfig.UsePartitioner<UpsertAccommodation>(partitioner, c => c.Message.AccommodationId);
            endpointConfig.UsePartitioner<ApplyBookableChange>(partitioner, c => c.Message.AccommodationId);
            endpointConfig.UsePartitioner<DeleteAccommodation>(partitioner, c => c.Message.AccommodationId);
            endpointConfig.UsePartitioner<ReindexAccommodation>(partitioner, c => c.Message.AccommodationId);
        }
    }
}
