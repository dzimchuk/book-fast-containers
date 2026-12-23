using Microsoft.AspNetCore.Components.Server.Circuits;

namespace BookFast.Web.Common.Circuits
{
    internal sealed class CircuitTrackingHandler(CircuitRegistry circuitRegistry) : CircuitHandler
    {
        public override Task OnCircuitOpenedAsync(Circuit circuit, CancellationToken cancellationToken)
        {
            circuitRegistry.Add(circuit);
            return Task.CompletedTask;
        }

        public override Task OnCircuitClosedAsync(Circuit circuit, CancellationToken cancellationToken)
        {
            circuitRegistry.Remove(circuit);
            return Task.CompletedTask;
        }
    }
}
