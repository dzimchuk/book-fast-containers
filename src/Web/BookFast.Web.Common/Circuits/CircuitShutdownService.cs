using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace BookFast.Web.Common.Circuits
{
    internal sealed class CircuitShutdownService(CircuitRegistry circuitRegistry, IHostApplicationLifetime lifetime, ILogger<CircuitShutdownService> logger) : IHostedService
    {
        private static readonly TimeSpan PauseTimeout = TimeSpan.FromSeconds(10);

        public Task StartAsync(CancellationToken cancellationToken)
        {
            lifetime.ApplicationStopping.Register(PauseCircuits);
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        private void PauseCircuits()
        {
            logger.LogInformation("Pausing {Count} open circuit(s) before shutdown.", circuitRegistry.Count);
            try
            {
                circuitRegistry.PauseAllAsync().WaitAsync(PauseTimeout).GetAwaiter().GetResult();
            }
            catch (Exception exception) when (exception is TimeoutException or InvalidOperationException)
            {
                logger.LogWarning(exception, "Not every circuit could be paused before shutdown.");
            }
        }
    }
}
