namespace BookFast.Web.Guest.Tests;

public class HomeTests(GuestAppFactory factory) : IClassFixture<GuestAppFactory>
{
    [Fact]
    public async Task Home_offers_a_search_form_that_submits_a_plain_GET_to_the_results_page()
    {
        var document = await factory.CreateClient().GetDocumentAsync("/");

        var form = document.GetByRole("main").GetByRole("search");
        Assert.Equal("/search", form.GetAttribute("action"));
        Assert.Equal("get", form.GetAttribute("method"), ignoreCase: true);
        foreach (var (label, name) in new[] { ("What are you looking for?", "q"), ("City", "city"), ("Country", "country"), ("Bedrooms", "bedrooms") })
        {
            Assert.Equal(name, form.Input(label).GetAttribute("name"));
        }
        Assert.Equal("submit", Assert.Single(form.QueryAllByRole("button")).GetAttribute("type"));
    }

    [Fact]
    public async Task Home_is_complete_HTML_with_no_interactive_circuit()
    {
        var html = await factory.CreateClient().GetStringAsync("/", TestContext.Current.CancellationToken);

        Assert.Contains("Find your next stay", html);
        Assert.DoesNotContain("<!--Blazor:", html);
    }
}
