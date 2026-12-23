using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using BookFast.Web.Common.Authentication;

namespace BookFast.Web.Provider.Tests;

public class FoundationTests(ProviderAppFactory factory) : IClassFixture<ProviderAppFactory>
{
    [Fact]
    public async Task Pages_use_the_shared_BookFast_look()
    {
        factory.PropertyManagement.RespondWithJson(PropertyManagementJson.List());

        var document = await factory.CreateSignedInClient("tenant_admin").GetDocumentAsync("/properties");

        var stylesheets = document.QuerySelectorAll("link[rel='stylesheet']").Select(l => l.GetAttribute("href")!).ToArray();
        Assert.Contains(stylesheets, href => href.Contains("bookfast-tokens"));
        Assert.Contains(stylesheets, href => href.Contains("bookfast-layout"));
        Assert.Contains("bf-body", document.Body!.ClassList);
        Assert.Equal("#1B6B93", document.Body.GetAttribute("data-theme-color"));
    }

    [Fact]
    public async Task The_page_header_has_sign_out_for_a_signed_in_user()
    {
        factory.PropertyManagement.RespondWithJson(PropertyManagementJson.List());

        var document = await factory.CreateSignedInClient("tenant_user").GetDocumentAsync("/properties");

        // Signing out is a POST to the logout endpoint, so the form's action and method are the contract.
        var form = document.GetByRole("banner").Button("Sign out").Closest("form")!;
        Assert.Equal("/authentication/logout", form.GetAttribute("action"));
        Assert.Equal("post", form.GetAttribute("method"));
    }

    [Fact]
    public async Task Circuits_of_hidden_tabs_are_paused_after_two_minutes()
    {
        factory.PropertyManagement.RespondWithJson(PropertyManagementJson.List());

        var response = await factory.CreateSignedInClient("tenant_admin").GetAsync("/properties", TestContext.Current.CancellationToken);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        var configuration = Regex.Match(html, "<!--Blazor-Configuration:(?<base64>[^-]+)--").Groups["base64"].Value;
        var server = JsonDocument.Parse(Convert.FromBase64String(configuration)).RootElement.GetProperty("server");
        Assert.True(server.GetProperty("autoPauseEnabled").GetBoolean());
        Assert.Equal(120_000, server.GetProperty("autoPauseHiddenDelayMilliseconds").GetInt32());
    }

    [Theory]
    [InlineData("/properties", "/properties")]
    [InlineData("/", "/")]
    [InlineData(null, "/")]
    [InlineData("", "/")]
    [InlineData("https://evil.test/", "/")]
    [InlineData("//evil.test/", "/")]
    [InlineData("/\\evil.test", "/")]
    [InlineData("properties", "/")]
    public void The_sign_in_only_returns_to_local_urls(string? returnUrl, string expected)
    {
        Assert.Equal(expected, AuthenticationExtensions.LocalUrl(returnUrl));
    }

    [Theory]
    [InlineData("BookFast.Web.Provider")]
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
