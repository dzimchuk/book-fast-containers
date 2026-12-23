using System.Web;

namespace BookFast.Web.Guest.Tests;

public class SearchRequestTests(GuestAppFactory factory) : IClassFixture<GuestAppFactory>
{
    [Fact]
    public async Task Every_filter_and_the_page_number_are_passed_to_Search_as_given()
    {
        factory.Search.RespondWithJson(SearchJson.EmptyPage(2));

        await factory.CreateClient().GetDocumentAsync(
            "/search?q=sea%20view&city=Lisbon&country=Portugal&bedrooms=2&facilities=WiFi&facilities=Pool&page=2");

        var request = factory.Search.LastRequest;
        Assert.Equal("/api/search", request.RequestUri!.AbsolutePath);
        var query = HttpUtility.ParseQueryString(request.RequestUri.Query);
        Assert.Equal("sea view", query["query"]);
        Assert.Equal("Lisbon", query["city"]);
        Assert.Equal("Portugal", query["country"]);
        Assert.Equal("2", query["bedrooms"]);
        Assert.Equal(["WiFi", "Pool"], query.GetValues("facilities")!);
        Assert.Equal("2", query["pageNumber"]);
    }

    [Fact]
    public async Task Filters_that_were_not_given_are_left_out_and_the_first_page_is_requested()
    {
        factory.Search.RespondWithJson(SearchJson.EmptyPage());

        await factory.CreateClient().GetDocumentAsync("/search?q=&city=&bedrooms=");

        var query = HttpUtility.ParseQueryString(factory.Search.LastRequest.RequestUri!.Query);
        Assert.Equal(["pageNumber", "pageSize"], query.AllKeys.Order());
        Assert.Equal("1", query["pageNumber"]);
    }
}
