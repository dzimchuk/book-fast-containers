using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace BookFast.Web.Guest.Tests;

internal static class HtmlExtensions
{
    public static async Task<IDocument> GetDocumentAsync(this HttpClient client, string url)
    {
        var html = await client.GetStringAsync(url, TestContext.Current.CancellationToken);
        return new HtmlParser().ParseDocument(html);
    }

    public static IReadOnlyList<IElement> Cards(this IDocument document) => document.QueryAllByRole("article");
}
