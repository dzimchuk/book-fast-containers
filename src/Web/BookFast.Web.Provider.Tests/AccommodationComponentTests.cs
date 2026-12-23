using System.Net;
using System.Text;
using System.Text.Json;
using BookFast.Web.Provider.Components.Pages;
using Bunit;

namespace BookFast.Web.Provider.Tests;

public abstract class AccommodationComponentTests : ProviderComponentTests
{
    protected const string PropertyId = "5a0d3c1e-7b24-4d58-9f0e-8c3b2a6d4e11";
    protected const string AccommodationsUrl = $"http://property-management.test/api/properties/{PropertyId}/accommodations";

    protected string AccommodationList { get; set; } = AccommodationJson.List();

    protected Func<HttpRequestMessage, HttpResponseMessage>? CommandResponder { get; set; }

    protected AccommodationComponentTests()
    {
        PropertyManagement.Responder = request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (request.Method == HttpMethod.Get && path == $"/api/properties/{PropertyId}")
            {
                return Respond(HttpStatusCode.OK, JsonSerializer.Serialize(PropertyManagementJson.PropertyObject("Miramar Suites", id: PropertyId)));
            }

            if (request.Method == HttpMethod.Get && path == $"/api/properties/{PropertyId}/accommodations")
            {
                return Respond(HttpStatusCode.OK, AccommodationList);
            }

            return CommandResponder?.Invoke(request) ?? request.Method.Method switch
            {
                "POST" => Respond(HttpStatusCode.Created, $"\"{Guid.NewGuid()}\""),
                _ => new HttpResponseMessage(HttpStatusCode.NoContent),
            };
        };
    }

    protected IRenderedComponent<PropertyAccommodations> RenderPropertyPage() =>
        Render<PropertyAccommodations>(parameters => parameters.Add(page => page.PropertyId, Guid.Parse(PropertyId)));

    protected static HttpResponseMessage Respond(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    protected static async Task<JsonElement> BodyOf(HttpRequestMessage request) =>
        JsonDocument.Parse(await request.Content!.ReadAsStringAsync(Xunit.TestContext.Current.CancellationToken)).RootElement;
}
