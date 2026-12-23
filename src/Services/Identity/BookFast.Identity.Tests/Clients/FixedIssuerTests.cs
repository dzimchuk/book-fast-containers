using Microsoft.Extensions.Configuration;
using System.Text.Json;

namespace BookFast.Identity.Tests.Clients
{
    // docker-compose reaches Identity under two names (https://localhost:5001/ for browsers, http://identity:8080/ for the apps'
    // backends); an authorization code issued on one is refused on the other unless the issuer is the same on both.
    public class FixedIssuerTests(IdentityApiFixture fixture)
    {
        private const string Issuer = "http://identity:8080/";

        [Fact]
        public async Task ConfiguredIssuer_IsAdvertisedWhateverAddressTheRequestComesInOn()
        {
            using var factory = fixture.GetWebApplicationFactory().WithWebHostBuilder(builder =>
                builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection([new("AuthServer:Issuer", Issuer)])));
            using var client = factory.CreateClient();

            var response = await client.GetAsync("/.well-known/openid-configuration", TestContext.Current.CancellationToken);
            response.EnsureSuccessStatusCode();

            using var discovery = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

            Assert.Equal(Issuer, discovery.RootElement.GetProperty("issuer").GetString());
        }
    }
}
