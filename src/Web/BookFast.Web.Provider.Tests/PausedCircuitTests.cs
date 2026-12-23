using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace BookFast.Web.Provider.Tests;

public class PausedCircuitTests
{
    [Fact]
    public async Task An_open_form_with_unsaved_input_survives_a_paused_circuit()
    {
        var propertyManagement = new FakeServiceHandler();
        propertyManagement.RespondWithJson(PropertyManagementJson.List());
        var browser = new BrowserStateStore();

        await using (var circuit = new Circuit(propertyManagement))
        {
            var page = circuit.Render<Components.Pages.Properties>();
            await page.WaitForAssertionAsync(() => Assert.NotNull(page.Heading("No properties yet")));
            page.Button("New property").Click();
            page.Input("Name").Change("Half-written hotel");
            page.Input("City").Change("Faro");

            await circuit.PauseAsync(browser);
        }

        var requestsBeforeResume = propertyManagement.Requests.Count;
        await using var resumed = new Circuit(propertyManagement);
        await resumed.ResumeAsync(browser);
        var resumedPage = resumed.Render<Components.Pages.Properties>();

        Assert.Equal("Half-written hotel", resumedPage.Input("Name").GetAttribute("value"));
        Assert.Equal("Faro", resumedPage.Input("City").GetAttribute("value"));
        Assert.Equal(requestsBeforeResume, propertyManagement.Requests.Count);
    }

    [Fact]
    public async Task An_open_accommodation_form_with_unsaved_input_survives_a_paused_circuit()
    {
        const string propertyId = "5a0d3c1e-7b24-4d58-9f0e-8c3b2a6d4e11";
        var propertyManagement = new FakeServiceHandler
        {
            Responder = request => new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(
                    request.RequestUri!.AbsolutePath.EndsWith("/accommodations")
                        ? AccommodationJson.List()
                        : System.Text.Json.JsonSerializer.Serialize(PropertyManagementJson.PropertyObject("Miramar Suites", id: propertyId)),
                    System.Text.Encoding.UTF8,
                    "application/json"),
            },
        };
        var browser = new BrowserStateStore();

        await using (var circuit = new Circuit(propertyManagement))
        {
            var page = circuit.Render<Components.Pages.PropertyAccommodations>(p => p.Add(x => x.PropertyId, Guid.Parse(propertyId)));
            await page.WaitForAssertionAsync(() => Assert.NotNull(page.Heading("No accommodations yet")));
            page.Button("New accommodation").Click();
            page.Input("Name").Change("Half-written suite");
            page.Input("Quantity").Change("7");

            await circuit.PauseAsync(browser);
        }

        var requestsBeforeResume = propertyManagement.Requests.Count;
        await using var resumed = new Circuit(propertyManagement);
        await resumed.ResumeAsync(browser);
        var resumedPage = resumed.Render<Components.Pages.PropertyAccommodations>(p => p.Add(x => x.PropertyId, Guid.Parse(propertyId)));

        Assert.Equal("Half-written suite", resumedPage.Input("Name").GetAttribute("value"));
        Assert.Equal("7", resumedPage.Input("Quantity").GetAttribute("value"));
        Assert.Equal(requestsBeforeResume, propertyManagement.Requests.Count);
    }

    private sealed class Circuit : BunitContext
    {
        public Circuit(FakeServiceHandler propertyManagement)
        {
            ProviderComponentTests.Configure(this, propertyManagement);
            Services.AddSingleton<ComponentStatePersistenceManager>(_ => new ComponentStatePersistenceManager(NullLogger<ComponentStatePersistenceManager>.Instance));
            Services.AddSingleton(provider => provider.GetRequiredService<ComponentStatePersistenceManager>().State);
            Services.AddSupplyValueFromPersistentComponentStateProvider();
        }

        public Task PauseAsync(IPersistentComponentStateStore store) =>
            Services.GetRequiredService<ComponentStatePersistenceManager>().PersistStateAsync(store, Renderer);

        public Task ResumeAsync(IPersistentComponentStateStore store) =>
            Services.GetRequiredService<ComponentStatePersistenceManager>().RestoreStateAsync(store, RestoreContext.InitialValue);
    }

    private sealed class BrowserStateStore : IPersistentComponentStateStore
    {
        private IDictionary<string, byte[]> state = new Dictionary<string, byte[]>();

        public Task<IDictionary<string, byte[]>> GetPersistedStateAsync() => Task.FromResult(state);

        public Task PersistStateAsync(IReadOnlyDictionary<string, byte[]> state)
        {
            this.state = state.ToDictionary(pair => pair.Key, pair => pair.Value);
            return Task.CompletedTask;
        }

        public bool SupportsRenderMode(IComponentRenderMode? renderMode) => true;
    }
}
