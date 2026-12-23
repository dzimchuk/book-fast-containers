using Microsoft.Extensions.DependencyInjection;

namespace BookFast.Web.Common.Circuits
{
    public static class ServiceCollectionExtensions
    {
        /// <summary>
        /// Gracefully pause client circuits on app shutdown.
        /// </summary>
        public static IServiceCollection AddCircuitsPauseOnShutdown(this IServiceCollection services)
        {
            services.AddSingleton<CircuitRegistry>();
            services.AddSingleton<CircuitTrackingHandler>();
            services.AddHostedService<CircuitShutdownService>();
            return services;
        }
    }
}
