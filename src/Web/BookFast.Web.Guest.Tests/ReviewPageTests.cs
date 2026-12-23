using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace BookFast.Web.Guest.Tests;

public class ReviewPageTests(GuestAppFactory factory) : IClassFixture<GuestAppFactory>
{
    private static string ReviewUrl(Guid id, string checkIn = "2030-03-01", string checkOut = "2030-03-04", int units = 2) =>
        $"/book?accommodation={id}&checkIn={checkIn}&checkOut={checkOut}&units={units}";

    [Fact]
    public async Task A_Guest_gets_the_review_page_with_the_Stay_and_the_estimated_total_already_rendered()
    {
        var id = Guid.NewGuid();
        factory.Search.RespondWithJson(SearchJson.Accommodation(id: id, name: "Sea View Suite", price: "100").ToJsonString());

        var document = await factory.CreateSignedInClient("customer").GetDocumentAsync(ReviewUrl(id));

        Assert.Equal($"http://search.test/api/search/{id}", factory.Search.Requests.Last(r => r.RequestUri!.AbsolutePath.EndsWith(id.ToString())).RequestUri!.ToString());
        Assert.NotNull(document.Heading("Sea View Suite", level: 2));
        var stay = document.Region("Your stay");
        Assert.Equal("2030-03-01", stay.Input("Check-in").GetAttribute("value"));
        Assert.Equal("2030-03-04", stay.Input("Check-out").GetAttribute("value"));
        Assert.Equal("2", stay.Input("Units").GetAttribute("value"));
        Assert.Equal("$600", document.Region("Price summary").DefinitionOf("Estimated total").TextContent.Trim());
    }

    [Fact]
    public async Task The_review_page_is_interactive_and_hands_its_state_to_the_circuit()
    {
        var id = Guid.NewGuid();
        factory.Search.RespondWithJson(SearchJson.Accommodation(id: id).ToJsonString());

        var response = await factory.CreateSignedInClient("customer").GetAsync(ReviewUrl(id), TestContext.Current.CancellationToken);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Contains("<!--Blazor:", html);
        Assert.Contains("Blazor-Server-Component-State", html);
    }

    [Fact]
    public async Task A_stay_that_ends_before_it_starts_is_rejected_in_the_rendered_page()
    {
        var id = Guid.NewGuid();
        factory.Search.RespondWithJson(SearchJson.Accommodation(id: id).ToJsonString());

        var document = await factory.CreateSignedInClient("customer")
            .GetDocumentAsync(ReviewUrl(id, checkIn: "2030-03-04", checkOut: "2030-03-01"));

        Assert.Contains("Check-out must be after check-in", document.Alert().TextContent);
        var summary = document.Region("Price summary");
        Assert.NotNull(summary.DefinitionOf("Nightly price"));
        Assert.Null(summary.QueryDefinitionOf("Estimated total"));
    }

    [Fact]
    public async Task An_accommodation_Search_does_not_know_is_a_404()
    {
        factory.Search.RespondWith(HttpStatusCode.NotFound);

        var response = await factory.CreateSignedInClient("customer").GetAsync(ReviewUrl(Guid.NewGuid()), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("couldn&#x27;t find", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Search_failure_is_a_500_with_a_message()
    {
        factory.Search.RespondWith(HttpStatusCode.InternalServerError);

        var response = await factory.CreateSignedInClient("customer").GetAsync(ReviewUrl(Guid.NewGuid()), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains("temporarily unavailable", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task No_access_or_refresh_token_reaches_the_browser()
    {
        var id = Guid.NewGuid();
        factory.Search.RespondWithJson(SearchJson.Accommodation(id: id).ToJsonString());
        var client = factory.CreateSignedInClient("customer");

        var page = await client.GetAsync(ReviewUrl(id), TestContext.Current.CancellationToken);
        var header = await client.GetAsync("/", TestContext.Current.CancellationToken);

        foreach (var response in new[] { page, header })
        {
            var everything = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)
                + string.Join('\n', response.Headers.Select(h => $"{h.Key}: {string.Join(',', h.Value)}"));
            Assert.DoesNotContain(GuestAppFactory.AccessToken, everything);
            Assert.DoesNotContain(GuestAppFactory.RefreshToken, everything);
        }
    }

    [Fact]
    public async Task Circuits_of_hidden_tabs_are_paused_after_two_minutes()
    {
        var id = Guid.NewGuid();
        factory.Search.RespondWithJson(SearchJson.Accommodation(id: id).ToJsonString());

        var response = await factory.CreateSignedInClient("customer").GetAsync(ReviewUrl(id), TestContext.Current.CancellationToken);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        var configuration = Regex.Match(html, "<!--Blazor-Configuration:(?<base64>[^-]+)--").Groups["base64"].Value;
        var server = JsonDocument.Parse(Convert.FromBase64String(configuration)).RootElement.GetProperty("server");
        Assert.True(server.GetProperty("autoPauseEnabled").GetBoolean());
        Assert.Equal(120_000, server.GetProperty("autoPauseHiddenDelayMilliseconds").GetInt32());
    }
}
