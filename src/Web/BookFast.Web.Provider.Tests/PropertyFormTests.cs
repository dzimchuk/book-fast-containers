using System.Net;
using System.Text;
using System.Text.Json;
using Bunit;

namespace BookFast.Web.Provider.Tests;

public class PropertyFormTests : ProviderComponentTests
{
    private const string ExistingId = "0d9c7a64-5b1e-4c7e-9a52-2f6a4f1f6b10";

    [Fact]
    public async Task Creating_a_property_sends_the_form_to_PropertyManagement_and_shows_it_in_the_list()
    {
        var created = false;
        PropertyManagement.Responder = request => request.Method.Method switch
        {
            "POST" => Respond(HttpStatusCode.Created, $"\"{Guid.NewGuid()}\""),
            _ => Respond(HttpStatusCode.OK, created
                ? PropertyManagementJson.List(PropertyManagementJson.PropertyObject("Harbour Hotel", city: "Porto"))
                : PropertyManagementJson.List()),
        };
        var cut = Render<Components.Pages.Properties>();
        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.Heading("No properties yet")));

        cut.Button("New property").Click();
        cut.Input("Name").Change("Harbour Hotel");
        cut.Input("Description").Change("By the water");
        cut.Input("Street").Change("Rua do Cais 5");
        cut.Input("City").Change("Porto");
        cut.Input("Postal code").Change("4050-000");
        cut.Input("State / region").Change("Norte");
        cut.Input("Country").Change("Portugal");
        cut.Input("Latitude").Change("41.14");
        cut.Input("Longitude").Change("-8.61");
        cut.Input("Pool").Change(true);
        created = true;
        cut.Button("Create property").Click();

        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.GetByText("Harbour Hotel saved", exact: false)));
        var post = PropertyManagement.Requests.Single(r => r.Method == HttpMethod.Post);
        Assert.Equal("http://property-management.test/api/properties", post.RequestUri!.ToString());
        var body = await BodyOf(post);
        Assert.Equal("Harbour Hotel", body.GetProperty("name").GetString());
        Assert.Equal("By the water", body.GetProperty("description").GetString());
        Assert.Equal("Rua do Cais 5", body.GetProperty("address").GetProperty("street").GetString());
        Assert.Equal("Porto", body.GetProperty("address").GetProperty("city").GetString());
        Assert.Equal("4050-000", body.GetProperty("address").GetProperty("zipCode").GetString());
        Assert.Equal("Norte", body.GetProperty("address").GetProperty("state").GetString());
        Assert.Equal("Portugal", body.GetProperty("address").GetProperty("country").GetString());
        Assert.Equal(41.14, body.GetProperty("location").GetProperty("latitude").GetDouble());
        Assert.Equal(-8.61, body.GetProperty("location").GetProperty("longitude").GetDouble());
        Assert.Equal(["Pool"], body.GetProperty("facilities").EnumerateArray().Select(f => f.GetString()));
        Assert.NotNull(cut.Row("Harbour Hotel"));
        Assert.Null(cut.QueryRegion("New property"));
    }

    [Fact]
    public async Task Editing_a_property_starts_from_what_it_has_and_keeps_its_photos()
    {
        var existing = PropertyManagementJson.PropertyObject("Miramar Suites", facilities: ["WiFi"], id: ExistingId);
        var withPhoto = JsonSerializer.Serialize(existing).Replace("\"images\":[]", "\"images\":[\"https://photos.test/miramar/front.jpg\"]");
        PropertyManagement.Responder = request => request.Method == HttpMethod.Put
            ? Respond(HttpStatusCode.NoContent, "")
            : Respond(HttpStatusCode.OK, $$"""{"pageNumber":1,"totalPages":1,"totalRecords":1,"records":[{{withPhoto}}]}""");
        var cut = Render<Components.Pages.Properties>();
        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.Row("Miramar Suites")));

        cut.Button("Edit Miramar Suites").Click();

        Assert.Equal("Miramar Suites", cut.Input("Name").GetAttribute("value"));
        Assert.Equal("Rua Augusta 1", cut.Input("Street").GetAttribute("value"));
        Assert.Equal("1100-053", cut.Input("Postal code").GetAttribute("value"));

        cut.Input("Name").Change("Miramar Grand Suites");
        cut.Button("Save changes").Click();

        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.GetByText("Miramar Grand Suites saved", exact: false)));
        var put = PropertyManagement.Requests.Single(r => r.Method == HttpMethod.Put);
        Assert.Equal($"http://property-management.test/api/properties/{ExistingId}", put.RequestUri!.ToString());
        var body = await BodyOf(put);
        Assert.Equal("Miramar Grand Suites", body.GetProperty("name").GetString());
        Assert.Equal(["WiFi"], body.GetProperty("facilities").EnumerateArray().Select(f => f.GetString()));
        Assert.Equal(["https://photos.test/miramar/front.jpg"], body.GetProperty("images").EnumerateArray().Select(f => f.GetString()));
    }

    [Fact]
    public async Task Validation_problems_from_PropertyManagement_appear_next_to_the_matching_fields()
    {
        PropertyManagement.Responder = request => request.Method == HttpMethod.Post
            ? Respond(HttpStatusCode.BadRequest, PropertyManagementJson.Validation(
                ("LengthValidator", "'Name' must be between 3 and 100 characters. You entered 2 characters."),
                ("NotEmptyValidator", "'Zip Code' must not be empty."),
                ("FacilityNotPropertyScoped", "'Refrigerator' is not a valid facility for a property.")))
            : Respond(HttpStatusCode.OK, PropertyManagementJson.List());
        var cut = Render<Components.Pages.Properties>();
        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.Heading("No properties yet")));
        cut.Button("New property").Click();
        cut.Input("Name").Change("ab");

        cut.Button("Create property").Click();

        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.GetByText("between 3 and 100", exact: false)));
        Assert.Contains("'Name' must be between 3 and 100 characters", cut.FieldOf("Name").TextContent);
        Assert.Contains("'Zip Code' must not be empty.", cut.FieldOf("Postal code").TextContent);
        Assert.Contains("'Refrigerator' is not a valid facility", cut.Region("Facilities").TextContent);
        Assert.Null(cut.QueryByText("saved", exact: false));
        Assert.NotNull(cut.Region("New property"));
        Assert.DoesNotContain("must not be empty", cut.FieldOf("City").TextContent);
    }

    [Fact]
    public async Task A_failure_that_names_no_field_is_shown_at_the_top_of_the_form()
    {
        PropertyManagement.Responder = request => request.Method == HttpMethod.Post
            ? Respond(HttpStatusCode.BadRequest, PropertyManagementJson.Validation(("SomethingElse", "Something odd is wrong.")))
            : Respond(HttpStatusCode.OK, PropertyManagementJson.List());
        var cut = Render<Components.Pages.Properties>();
        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.Heading("No properties yet")));
        cut.Button("New property").Click();

        cut.Button("Create property").Click();

        await cut.WaitForAssertionAsync(() => Assert.Contains("Something odd is wrong.", cut.Region("New property").TextContent));
    }

    [Fact]
    public async Task Cancelling_closes_the_form_without_calling_the_service()
    {
        var cut = RenderPropertiesPage(PropertyManagementJson.List());
        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.Heading("No properties yet")));
        cut.Button("New property").Click();
        var callsBefore = PropertyManagement.Requests.Count;

        cut.Button("Cancel").Click();

        Assert.Null(cut.QueryRegion("New property"));
        Assert.NotNull(cut.Heading("No properties yet"));
        Assert.Equal(callsBefore, PropertyManagement.Requests.Count);
    }

    private static HttpResponseMessage Respond(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static async Task<JsonElement> BodyOf(HttpRequestMessage request) =>
        JsonDocument.Parse(await request.Content!.ReadAsStringAsync(Xunit.TestContext.Current.CancellationToken)).RootElement;
}
