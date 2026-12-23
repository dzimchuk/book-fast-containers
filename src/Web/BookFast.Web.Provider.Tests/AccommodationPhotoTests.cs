using System.Net;
using System.Text.Json;
using BookFast.Web.Provider.Photos;
using Bunit;
using Microsoft.AspNetCore.Components.Forms;

namespace BookFast.Web.Provider.Tests;

public class AccommodationPhotoTests : AccommodationComponentTests
{
    private const string AccommodationId = "0d9c7a64-5b1e-4c7e-9a52-2f6a4f1f6b10";
    private const string BlobUrl = $"https://blob.test/images/{PropertyId}/{AccommodationId}/k3x9q2.jpg";
    private const string Sas = "sv=2024-11-04&sp=cw&sig=SECRET";
    private static readonly string[] ExistingImages = [$"https://blob.test/images/{PropertyId}/{AccommodationId}/old1.png"];

    private readonly List<string> calls = [];

    public AccommodationPhotoTests()
    {
        BlobStorage.OnRequest = request =>
        {
            Assert.Null(request.Headers.Authorization);
            Record($"blob {request.Method} {request.RequestUri!.GetLeftPart(UriPartial.Path)}");
        };
        CommandResponder = request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (request.Method == HttpMethod.Get && path.EndsWith("/upload-token"))
            {
                Record($"token {Uri.UnescapeDataString(request.RequestUri.Query)}");
                return Respond(HttpStatusCode.OK, JsonSerializer.Serialize(new { accessPermission = "Write", url = $"{BlobUrl}?{Sas}" }));
            }

            if (request.Method == HttpMethod.Put)
            {
                Record($"update {path}");
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            return Respond(HttpStatusCode.Created, $"\"{Guid.NewGuid()}\"");
        };
        AccommodationList = AccommodationJson.List(AccommodationJson.AccommodationObject("Sea View Suite", id: AccommodationId, images: ExistingImages));
    }

    [Fact]
    public async Task A_photo_is_uploaded_through_the_server_and_added_to_the_saved_image_list()
    {
        var cut = await OpenEditFormAsync();
        var jpeg = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4 };

        await AddPhotosAsync(cut, InputFileContent.CreateFromBinary(jpeg, "front.jpg", contentType: "image/jpeg"));

        await cut.WaitForAssertionAsync(() => Assert.Equal(2, cut.Region("Photos").Images().Count));
        Assert.Equal(
            [
                "token ?originalFileName=front.jpg",
                $"blob PUT {BlobUrl}",
                $"update /api/properties/{PropertyId}/accommodations/{AccommodationId}",
            ],
            calls);

        var upload = Assert.Single(BlobStorage.Uploads);
        Assert.Equal($"{BlobUrl}?{Sas}", upload.Uri.ToString());
        Assert.Equal("BlockBlob", upload.BlobType);
        Assert.Equal("image/jpeg", upload.ContentType);
        Assert.Equal(jpeg.Length, upload.ContentLength);
        Assert.Equal(jpeg, upload.Body);

        var body = await BodyOf(PropertyManagement.Requests.Single(r => r.Method == HttpMethod.Put));
        Assert.Equal(
            [.. ExistingImages, BlobUrl],
            body.GetProperty("images").EnumerateArray().Select(image => image.GetString()));
        Assert.Equal("Sea View Suite", body.GetProperty("name").GetString());
        Assert.Contains(cut.Region("Photos").Images(), image => image.GetAttribute("src") == BlobUrl);
    }

    [Fact]
    public async Task Progress_is_shown_while_the_photo_is_on_its_way_to_storage()
    {
        var release = new TaskCompletionSource();
        BlobStorage.Gate = release.Task;
        var cut = await OpenEditFormAsync();
        var png = new byte[2048];

        var upload = AddPhotosAsync(cut, InputFileContent.CreateFromBinary(png, "lobby.png", contentType: "image/png"));

        try
        {
            await cut.WaitForAssertionAsync(() =>
            {
                var progress = cut.GetByRole("progressbar", "Uploading lobby.png");
                Assert.Equal("2048", progress.GetAttribute("value"));
                Assert.Equal("2048", progress.GetAttribute("max"));
                Assert.Contains("Uploading lobby.png", cut.Region("Photos").Status().TextContent);
            });
            Assert.DoesNotContain(PropertyManagement.Requests, r => r.Method == HttpMethod.Put);
        }
        finally
        {
            release.SetResult();
        }

        await upload;
        await cut.WaitForAssertionAsync(() =>
        {
            Assert.Empty(cut.Region("Photos").Statuses());
            Assert.Equal(2, cut.Region("Photos").Images().Count);
        });
    }

    [Theory]
    [InlineData("notes.txt", "text/plain")]
    [InlineData("party.gif", "image/gif")]
    [InlineData("scan.pdf", "application/pdf")]
    [InlineData("mystery", "")]
    public async Task A_file_that_is_not_a_jpeg_png_or_webp_is_rejected_and_nothing_is_uploaded(string fileName, string contentType)
    {
        var cut = await OpenEditFormAsync();

        await AddPhotosAsync(cut, InputFileContent.CreateFromBinary([1, 2, 3], fileName, contentType: contentType));

        await cut.WaitForAssertionAsync(() => Assert.Contains($"{fileName} isn't a JPEG, PNG or WebP image.", cut.Region("Photos").Alert().TextContent));
        AssertNothingWasUploaded(cut);
    }

    [Fact]
    public async Task A_photo_over_10_MB_is_rejected_and_nothing_is_uploaded()
    {
        var cut = await OpenEditFormAsync();

        await AddPhotosAsync(cut, InputFileContent.CreateFromBinary(new byte[PhotoRules.MaxBytes + 1], "huge.jpg", contentType: "image/jpeg"));

        await cut.WaitForAssertionAsync(() => Assert.Contains("huge.jpg is larger than 10 MB.", cut.Region("Photos").Alert().TextContent));
        AssertNothingWasUploaded(cut);
    }

    [Fact]
    public async Task A_photo_of_exactly_10_MB_is_accepted()
    {
        var cut = await OpenEditFormAsync();

        await AddPhotosAsync(cut, InputFileContent.CreateFromBinary(new byte[PhotoRules.MaxBytes], "big.webp", contentType: "image/webp"));

        await cut.WaitForAssertionAsync(() => Assert.Equal(2, cut.Region("Photos").Images().Count));
        Assert.Equal(PhotoRules.MaxBytes, Assert.Single(BlobStorage.Uploads).Body.Length);
    }

    [Fact]
    public async Task A_valid_photo_is_still_uploaded_when_another_one_chosen_with_it_is_rejected()
    {
        var cut = await OpenEditFormAsync();

        await AddPhotosAsync(
            cut,
            InputFileContent.CreateFromBinary([1, 2, 3], "notes.txt", contentType: "text/plain"),
            InputFileContent.CreateFromBinary([1, 2, 3], "front.jpg", contentType: "image/jpeg"));

        await cut.WaitForAssertionAsync(() => Assert.Equal(2, cut.Region("Photos").Images().Count));
        Assert.Contains("notes.txt isn't a JPEG", cut.Region("Photos").Alert().TextContent);
        Assert.Single(BlobStorage.Uploads);
    }

    [Fact]
    public async Task Removing_a_photo_saves_the_image_list_without_it()
    {
        string[] two = [$"https://blob.test/images/{PropertyId}/{AccommodationId}/a.jpg", $"https://blob.test/images/{PropertyId}/{AccommodationId}/b.jpg"];
        AccommodationList = AccommodationJson.List(AccommodationJson.AccommodationObject("Sea View Suite", id: AccommodationId, images: two));
        var cut = await OpenEditFormAsync();

        cut.Button("Remove photo 1").Click();

        await cut.WaitForAssertionAsync(() => Assert.Single(cut.Region("Photos").Images()));
        Assert.Equal(two[1], cut.Image("Photo 1").GetAttribute("src"));
        var body = await BodyOf(PropertyManagement.Requests.Single(r => r.Method == HttpMethod.Put));
        Assert.Equal([two[1]], body.GetProperty("images").EnumerateArray().Select(image => image.GetString()));
        Assert.Empty(BlobStorage.Uploads);
    }

    [Fact]
    public async Task Photos_are_saved_from_the_stored_accommodation_not_from_unsaved_form_input()
    {
        var cut = await OpenEditFormAsync();
        cut.Input("Name").Change("Half typed");

        await AddPhotosAsync(cut, InputFileContent.CreateFromBinary([1], "front.jpg", contentType: "image/jpeg"));

        await cut.WaitForAssertionAsync(() => Assert.Equal(2, cut.Region("Photos").Images().Count));
        var body = await BodyOf(PropertyManagement.Requests.Single(r => r.Method == HttpMethod.Put));
        Assert.Equal("Sea View Suite", body.GetProperty("name").GetString());
        Assert.Equal("Half typed", cut.Input("Name").GetAttribute("value"));
    }

    [Fact]
    public async Task When_PropertyManagement_refuses_a_token_nothing_is_written_to_storage()
    {
        var inner = CommandResponder!;
        CommandResponder = request => request.RequestUri!.AbsolutePath.EndsWith("/upload-token")
            ? Respond(HttpStatusCode.NotFound, PropertyManagementJson.Problem("Properties.AccommodationNotFound", 404, "Accommodation not found."))
            : inner(request);
        var cut = await OpenEditFormAsync();

        await AddPhotosAsync(cut, InputFileContent.CreateFromBinary([1], "front.jpg", contentType: "image/jpeg"));

        await cut.WaitForAssertionAsync(() => Assert.Contains("front.jpg wasn't uploaded: Accommodation not found.", cut.Region("Photos").Alert().TextContent));
        Assert.Empty(BlobStorage.Uploads);
        Assert.DoesNotContain(PropertyManagement.Requests, r => r.Method == HttpMethod.Put);
        Assert.Single(cut.Region("Photos").Images());
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.Unauthorized)]
    public async Task When_storage_refuses_the_photo_the_image_list_is_not_changed(HttpStatusCode status)
    {
        BlobStorage.Status = status;
        var cut = await OpenEditFormAsync();

        await AddPhotosAsync(cut, InputFileContent.CreateFromBinary([1], "front.jpg", contentType: "image/jpeg"));

        await cut.WaitForAssertionAsync(() => Assert.Contains("front.jpg couldn't be uploaded", cut.Region("Photos").Alert().TextContent));
        Assert.DoesNotContain("session has expired", cut.Region("Photos").Alert().TextContent);
        Assert.DoesNotContain(PropertyManagement.Requests, r => r.Method == HttpMethod.Put);
        Assert.Single(cut.Region("Photos").Images());
        Assert.Empty(cut.Region("Photos").Statuses());
    }

    [Fact]
    public async Task When_saving_the_image_list_fails_the_photo_is_not_shown_and_the_reason_is()
    {
        var inner = CommandResponder!;
        CommandResponder = request => request.Method == HttpMethod.Put
            ? Respond(HttpStatusCode.BadRequest, PropertyManagementJson.Validation(("NotEmptyValidator", "'Name' must not be empty.")))
            : inner(request);
        var cut = await OpenEditFormAsync();

        await AddPhotosAsync(cut, InputFileContent.CreateFromBinary([1], "front.jpg", contentType: "image/jpeg"));

        await cut.WaitForAssertionAsync(() => Assert.Contains("front.jpg was uploaded, but the photos couldn't be saved: 'Name' must not be empty.", cut.Region("Photos").Alert().TextContent));
        Assert.Single(cut.Region("Photos").Images());
    }

    [Fact]
    public async Task A_new_accommodation_cannot_take_photos_until_it_is_created()
    {
        var cut = RenderPropertyPage();
        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.Row("Sea View Suite")));

        cut.Button("New accommodation").Click();

        Assert.Empty(cut.FindComponents<InputFile>());
        Assert.NotNull(cut.GetByText("Create the accommodation first", exact: false));
    }

    private void AssertNothingWasUploaded(IRenderedComponent<Components.Pages.PropertyAccommodations> cut)
    {
        Assert.Empty(calls);
        Assert.Empty(BlobStorage.Uploads);
        Assert.Single(cut.Region("Photos").Images());
    }

    private void Record(string call)
    {
        lock (calls)
        {
            calls.Add(call);
        }
    }

    private async Task<IRenderedComponent<Components.Pages.PropertyAccommodations>> OpenEditFormAsync()
    {
        var cut = RenderPropertyPage();
        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.Row("Sea View Suite")));
        cut.Button("Edit Sea View Suite").Click();
        return cut;
    }

    private static Task AddPhotosAsync(IRenderedComponent<Components.Pages.PropertyAccommodations> cut, params InputFileContent[] files) =>
        Task.Run(() => cut.FindComponent<InputFile>().UploadFiles(files), Xunit.TestContext.Current.CancellationToken);
}
