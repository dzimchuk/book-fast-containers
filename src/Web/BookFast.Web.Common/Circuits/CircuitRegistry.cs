using Microsoft.AspNetCore.Components.Server.Circuits;
using System.Collections.Concurrent;

namespace BookFast.Web.Common.Circuits
{
    internal sealed class CircuitRegistry
    {
        private readonly ConcurrentDictionary<string, Circuit> circuits = new();

        public int Count => circuits.Count;

        public void Add(Circuit circuit) => circuits[circuit.Id] = circuit;

        public void Remove(Circuit circuit) => circuits.TryRemove(circuit.Id, out _);

        public Task PauseAllAsync() => Task.WhenAll(circuits.Values.Select(circuit => circuit.RequestCircuitPauseAsync()));
    }
}
