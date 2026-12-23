using System.Net;
using System.Text;
using Bunit;

namespace BookFast.Web.Provider.Tests;

public class DeletePropertyTests : ProviderComponentTests
{
    private const string Id = "0d9c7a64-5b1e-4c7e-9a52-2f6a4f1f6b10";

    private bool deleted;

    public DeletePropertyTests()
    {
        PropertyManagement.Responder = request =>
        {
            if (request.Method == HttpMethod.Delete)
            {
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            return Json(HttpStatusCode.OK, deleted
                ? PropertyManagementJson.List()
                : PropertyManagementJson.List(PropertyManagementJson.PropertyObject("Miramar Suites", id: Id)));
        };
    }

    [Fact]
    public async Task Delete_asks_for_confirmation_first_and_does_nothing_until_it_is_given()
    {
        var cut = Render<Components.Pages.Properties>();
        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.Row("Miramar Suites")));

        cut.Button("Delete Miramar Suites").Click();

        Assert.Equal("Delete property?", cut.Dialog().AccessibleName());
        Assert.Contains("Miramar Suites", cut.Dialog().VisibleText());
        Assert.DoesNotContain(PropertyManagement.Requests, r => r.Method == HttpMethod.Delete);
    }

    [Fact]
    public async Task Cancelling_the_confirmation_keeps_the_property()
    {
        var cut = Render<Components.Pages.Properties>();
        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.Row("Miramar Suites")));
        cut.Button("Delete Miramar Suites").Click();

        cut.Dialog().Button("Cancel").Click();

        Assert.Null(cut.QueryDialog());
        Assert.DoesNotContain(PropertyManagement.Requests, r => r.Method == HttpMethod.Delete);
        Assert.NotNull(cut.Row("Miramar Suites"));
    }

    [Fact]
    public async Task Confirming_deletes_the_property_and_refreshes_the_list()
    {
        var cut = Render<Components.Pages.Properties>();
        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.Row("Miramar Suites")));
        cut.Button("Delete Miramar Suites").Click();
        deleted = true;

        cut.Dialog().Button("Delete").Click();

        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.GetByText("Miramar Suites deleted.", exact: false)));
        var delete = PropertyManagement.Requests.Single(r => r.Method == HttpMethod.Delete);
        Assert.Equal($"http://property-management.test/api/properties/{Id}", delete.RequestUri!.ToString());
        Assert.Null(cut.QueryDialog());
        Assert.NotNull(cut.Heading("No properties yet"));
    }

    [Fact]
    public async Task A_property_that_still_has_accommodations_explains_why_it_was_not_deleted()
    {
        PropertyManagement.Responder = request => request.Method == HttpMethod.Delete
            ? Json(HttpStatusCode.BadRequest, PropertyManagementJson.Problem("Properties.PropertyNotEmpty", 400, "Property contains accommodations."))
            : Json(HttpStatusCode.OK, PropertyManagementJson.List(PropertyManagementJson.PropertyObject("Miramar Suites", id: Id)));
        var cut = Render<Components.Pages.Properties>();
        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.Row("Miramar Suites")));
        cut.Button("Delete Miramar Suites").Click();

        cut.Dialog().Button("Delete").Click();

        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.GetByText("still has accommodations", exact: false)));
        Assert.NotNull(cut.Row("Miramar Suites"));
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}
