using System.Net;
using System.Xml.Linq;

namespace BookFast.Web.Guest.Tests;

public class FoundationTests(GuestAppFactory factory) : IClassFixture<GuestAppFactory>
{
    [Fact]
    public async Task Token_stylesheet_is_served_by_the_Guest_app_as_a_standalone_static_asset()
    {
        var response = await factory.CreateClient().GetAsync("/_content/BookFast.Web.UI/css/bookfast-tokens.css", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/css", response.Content.Headers.ContentType?.MediaType);
        var css = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("--colorBrandBackground:", css);
        Assert.Contains("--bf-navy:", css);
    }

    [Fact]
    public async Task Pages_load_the_shared_stylesheets_and_theme_the_body()
    {
        var document = await factory.CreateClient().GetDocumentAsync("/");

        var stylesheets = document.QuerySelectorAll("link[rel='stylesheet']").Select(l => l.GetAttribute("href")!).ToArray();
        Assert.Contains(stylesheets, href => href.Contains("bookfast-tokens"));
        Assert.Contains(stylesheets, href => href.Contains("bookfast-layout"));
        var body = document.Body!;
        Assert.Contains("bf-body", body.ClassList);
        Assert.Equal("#1B6B93", body.GetAttribute("data-theme-color"));
    }

    [Theory]
    [InlineData("BookFast.Web.Guest")]
    [InlineData("BookFast.Web.Common")]
    [InlineData("BookFast.Web.UI")]
    public void Web_projects_do_not_reference_service_assemblies(string project)
    {
        var csproj = Path.Combine(FindSrcWebDirectory(), project, $"{project}.csproj");

        var references = XDocument.Load(csproj).Descendants("ProjectReference").Select(r => (string)r.Attribute("Include")!).ToArray();

        Assert.All(references, reference => Assert.DoesNotContain("Services", reference, StringComparison.OrdinalIgnoreCase));
        Assert.All(references.Where(reference =>
                !reference.EndsWith(@"BookFast.Common.SeedWork\BookFast.Common.SeedWork.csproj", StringComparison.Ordinal)
                && !reference.EndsWith(@"BookFast.Web.Common\BookFast.Web.Common.csproj", StringComparison.Ordinal)),
            reference => Assert.DoesNotContain("Common", reference, StringComparison.OrdinalIgnoreCase));
    }

    private static string FindSrcWebDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "BookFast.Web.UI")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("src/Web not found above the test output directory.");
    }
}
