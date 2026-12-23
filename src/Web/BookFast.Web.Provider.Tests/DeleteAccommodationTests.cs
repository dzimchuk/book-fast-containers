using System.Net;
using Bunit;

namespace BookFast.Web.Provider.Tests;

public class DeleteAccommodationTests : AccommodationComponentTests
{
    private const string Id = "0d9c7a64-5b1e-4c7e-9a52-2f6a4f1f6b10";

    public DeleteAccommodationTests()
    {
        AccommodationList = AccommodationJson.List(AccommodationJson.AccommodationObject("Sea View Suite", id: Id));
    }

    [Fact]
    public async Task Delete_asks_for_confirmation_first_and_does_nothing_until_it_is_given()
    {
        var cut = RenderPropertyPage();
        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.Row("Sea View Suite")));

        cut.Button("Delete Sea View Suite").Click();

        Assert.Equal("Delete accommodation?", cut.Dialog().AccessibleName());
        Assert.Contains("Sea View Suite", cut.Dialog().VisibleText());
        Assert.DoesNotContain(PropertyManagement.Requests, r => r.Method == HttpMethod.Delete);
    }

    [Fact]
    public async Task Cancelling_the_confirmation_keeps_the_accommodation()
    {
        var cut = RenderPropertyPage();
        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.Row("Sea View Suite")));
        cut.Button("Delete Sea View Suite").Click();

        cut.Dialog().Button("Cancel").Click();

        Assert.Null(cut.QueryDialog());
        Assert.DoesNotContain(PropertyManagement.Requests, r => r.Method == HttpMethod.Delete);
        Assert.NotNull(cut.Row("Sea View Suite"));
    }

    [Fact]
    public async Task Confirming_deletes_the_accommodation_and_refreshes_the_list()
    {
        var cut = RenderPropertyPage();
        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.Row("Sea View Suite")));
        cut.Button("Delete Sea View Suite").Click();
        AccommodationList = AccommodationJson.List();

        cut.Dialog().Button("Delete").Click();

        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.GetByText("Sea View Suite deleted", exact: false)));
        var delete = PropertyManagement.Requests.Single(r => r.Method == HttpMethod.Delete);
        Assert.Equal($"{AccommodationsUrl}/{Id}", delete.RequestUri!.ToString());
        Assert.NotNull(cut.Heading("No accommodations yet"));
        Assert.Null(cut.QueryDialog());
    }

    [Fact]
    public async Task An_accommodation_that_is_already_gone_is_reported_and_the_list_reloaded()
    {
        var cut = RenderPropertyPage();
        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.Row("Sea View Suite")));
        cut.Button("Delete Sea View Suite").Click();
        CommandResponder = _ => Respond(HttpStatusCode.NotFound, PropertyManagementJson.Problem("Properties.AccommodationNotFound", 404, "Accommodation not found."));
        AccommodationList = AccommodationJson.List();

        cut.Dialog().Button("Delete").Click();

        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.GetByText("Accommodation not found.", exact: false)));
        Assert.NotNull(cut.Heading("No accommodations yet"));
    }
}
