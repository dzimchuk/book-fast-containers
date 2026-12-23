using System.Net;
using System.Text.Json;
using Bunit;
using Microsoft.AspNetCore.Components.Forms;

namespace BookFast.Web.Provider.Tests;

public class PropertyPhotoTests : ProviderComponentTests
{
    private const string PropertyId = "0d9c7a64-5b1e-4c7e-9a52-2f6a4f1f6b10";
    private const string BlobUrl = $"https://blob.test/images/{PropertyId}/k3x9q2.png";
    private static readonly string[] ExistingImages = [$"https://blob.test/images/{PropertyId}/old1.jpg", $"https://blob.test/images/{PropertyId}/old2.jpg"];

    private readonly List<string> calls = [];

    public PropertyPhotoTests()
    {
        BlobStorage.OnRequest = request => Record($"blob {request.Method} {request.RequestUri!.GetLeftPart(UriPartial.Path)}");
        PropertyManagement.Responder = request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (request.Method == HttpMethod.Get && path.EndsWith("/upload-token"))
            {
                Record($"token {path} {Uri.UnescapeDataString(request.RequestUri.Query)}");
                return Respond(HttpStatusCode.OK, JsonSerializer.Serialize(new { accessPermission = "Write", url = $"{BlobUrl}?sv=2024-11-04&sig=SECRET" }));
            }

            if (request.Method == HttpMethod.Put)
            {
                Record($"update {path}");
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            return Respond(HttpStatusCode.OK, PropertyManagementJson.List(PropertyManagementJson.PropertyObject("Harbour Hotel", id: PropertyId, images: ExistingImages)));
        };
    }

    [Fact]
    public async Task A_photo_is_uploaded_through_the_server_and_added_to_the_propertys_saved_image_list()
    {
        var cut = await OpenEditFormAsync();
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 1, 2];

        await Task.Run(() => cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromBinary(png, "lobby.png", contentType: "image/png")), Xunit.TestContext.Current.CancellationToken);

        await cut.WaitForAssertionAsync(() => Assert.Equal(3, cut.Region("Photos").Images().Count));
        Assert.Equal(
            [
                $"token /api/properties/{PropertyId}/upload-token ?originalFileName=lobby.png",
                $"blob PUT {BlobUrl}",
                $"update /api/properties/{PropertyId}",
            ],
            calls);
        Assert.Equal(png, Assert.Single(BlobStorage.Uploads).Body);
        var body = await BodyOf(PropertyManagement.Requests.Single(r => r.Method == HttpMethod.Put));
        Assert.Equal([.. ExistingImages, BlobUrl], body.GetProperty("images").EnumerateArray().Select(image => image.GetString()));
        Assert.Equal("Harbour Hotel", body.GetProperty("name").GetString());
        Assert.Equal(BlobUrl, cut.Image("Photo 3").GetAttribute("src"));
    }

    [Fact]
    public async Task A_file_of_the_wrong_type_is_rejected_and_nothing_is_uploaded()
    {
        var cut = await OpenEditFormAsync();
        var requestsBefore = PropertyManagement.Requests.Count;

        await Task.Run(() => cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromBinary([1], "plan.pdf", contentType: "application/pdf")), Xunit.TestContext.Current.CancellationToken);

        await cut.WaitForAssertionAsync(() => Assert.Contains("plan.pdf isn't a JPEG, PNG or WebP image.", cut.Region("Photos").Alert().TextContent));
        Assert.Equal(requestsBefore, PropertyManagement.Requests.Count);
        Assert.Empty(BlobStorage.Uploads);
    }

    [Fact]
    public async Task Removing_a_photo_saves_the_image_list_without_it()
    {
        var cut = await OpenEditFormAsync();

        cut.Button("Remove photo 2").Click();

        await cut.WaitForAssertionAsync(() => Assert.Single(cut.Region("Photos").Images()));
        Assert.Equal(ExistingImages[0], cut.Image("Photo 1").GetAttribute("src"));
        var body = await BodyOf(PropertyManagement.Requests.Single(r => r.Method == HttpMethod.Put));
        Assert.Equal([ExistingImages[0]], body.GetProperty("images").EnumerateArray().Select(image => image.GetString()));
        Assert.Empty(BlobStorage.Uploads);
    }

    [Fact]
    public async Task A_new_property_cannot_take_photos_until_it_is_created()
    {
        var cut = RenderPropertiesPage(PropertyManagementJson.List());
        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.Heading("No properties yet")));

        cut.Button("New property").Click();

        Assert.Empty(cut.FindComponents<InputFile>());
        Assert.NotNull(cut.GetByText("Create the property first", exact: false));
    }

    private async Task<IRenderedComponent<Components.Pages.Properties>> OpenEditFormAsync()
    {
        var cut = Render<Components.Pages.Properties>();
        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.Row("Harbour Hotel")));
        cut.Button("Edit Harbour Hotel").Click();
        return cut;
    }

    private void Record(string call)
    {
        lock (calls)
        {
            calls.Add(call);
        }
    }

    private static HttpResponseMessage Respond(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };

    private static async Task<JsonElement> BodyOf(HttpRequestMessage request) =>
        JsonDocument.Parse(await request.Content!.ReadAsStringAsync(Xunit.TestContext.Current.CancellationToken)).RootElement;
}
