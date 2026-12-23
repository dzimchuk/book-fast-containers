using BookFast.Web.Common.Authentication;
using BookFast.Web.Guest.Booking;
using BookFast.Web.Guest.Components.Pages;
using BookFast.Web.Guest.Search;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace BookFast.Web.Guest.Tests;

public class PausedCircuitTests
{
    private static readonly Guid AccommodationId = Guid.Parse("0f8b5c1e-2a43-4d7e-9a61-6b0d3c2e8f11");

    [Fact]
    public async Task A_paused_review_page_resumes_with_the_Guests_changes_and_without_asking_Search_again()
    {
        var search = new FakeServiceHandler();
        search.RespondWithJson(SearchJson.Accommodation(id: AccommodationId, price: "100").ToJsonString());
        var browser = new BrowserStateStore();

        await using (var circuit = new Circuit(search))
        {
            var page = circuit.Render<Review>();
            page.Input("Check-out").Change("2030-03-06");
            page.Input("Units").Change("3");

            await circuit.PauseAsync(browser);
        }

        var requestsBeforeResume = search.Requests.Count;
        await using var resumed = new Circuit(search);
        await resumed.ResumeAsync(browser);
        var resumedPage = resumed.Render<Review>();

        Assert.Equal("2030-03-06", resumedPage.Input("Check-out").GetAttribute("value"));
        Assert.Equal("3", resumedPage.Input("Units").GetAttribute("value"));
        Assert.Equal("$1,500", resumedPage.Region("Price summary").DefinitionOf("Estimated total").TextContent.Trim());
        Assert.Equal(requestsBeforeResume, search.Requests.Count);
    }

    private sealed class Circuit : BunitContext
    {
        public Circuit(FakeServiceHandler search)
        {
            JSInterop.Mode = JSRuntimeMode.Loose;
            Services.AddComponentSession();
            Services.AddHttpClient<SearchClient>(client => client.BaseAddress = new Uri("http://search.test/api/"))
                .ConfigurePrimaryHttpMessageHandler(() => search);
            Services.AddHttpClient<BookingClient>(client => client.BaseAddress = new Uri("http://booking.test/api/")).AddHttpMessageHandler<AccessTokenHandler>();
            Services.AddSingleton<ComponentStatePersistenceManager>(_ => new ComponentStatePersistenceManager(NullLogger<ComponentStatePersistenceManager>.Instance));
            Services.AddSingleton(provider => provider.GetRequiredService<ComponentStatePersistenceManager>().State);
            Services.AddSupplyValueFromPersistentComponentStateProvider();

            Services.GetRequiredService<NavigationManager>()
                .NavigateTo($"/book?accommodation={AccommodationId}&checkIn=2030-03-01&checkOut=2030-03-04&units=2");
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
