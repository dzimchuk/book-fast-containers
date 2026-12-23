using AngleSharp.Dom;
using static BookFast.Web.Testing.AccessibilityTree;

namespace BookFast.Web.Testing;

/// <summary>
/// A component scope reads the component's latest DOM on every query, so a query made after a
/// re-render sees the new markup. An element scope is the element as it was when it was found.
/// </summary>
internal sealed class Scope(Func<IReadOnlyList<IElement>> elements, Func<string> text, string description)
{
    private static readonly string[] Regions = ["region", "complementary", "group", "form", "navigation", "main", "article", "search", "banner", "contentinfo"];
    private static readonly string[] Dialogs = ["dialog", "alertdialog"];

    public static Scope Of(Bunit.IRenderedComponent<Microsoft.AspNetCore.Components.IComponent> cut) => new(
        () => [.. cut.Nodes.OfType<IElement>().SelectMany(root => (IEnumerable<IElement>)[root, .. root.QuerySelectorAll("*")])],
        () => Normalize(string.Join(' ', cut.Nodes.Select(TextOf))),
        "the rendered component");

    // A document is searched from its body: the head's <title> and <meta> are metadata, not what the user reads.
    public static Scope Of(IParentNode scope) => scope is IDocument { Body: { } body }
        ? new(() => [.. body.QuerySelectorAll("*")], () => TextOf(body), "the document")
        : new(() => [.. scope.QuerySelectorAll("*")], () => TextOf((INode)scope), scope is IElement element ? Describe(element) : "the document");

    public IReadOnlyList<IElement> AllByRole(IReadOnlyCollection<string> roles, string? name, bool exact, int? level) =>
    [
        .. elements().Where(e =>
            RoleOf(e) is { } role && roles.Contains(role)
            && !IsHidden(e)
            && (level is null || LevelOf(e) == level)
            && (name is null || Matches(NameOf(e), name, exact))),
    ];

    public IElement? ByRole(IReadOnlyCollection<string> roles, string? name, bool exact, int? level, bool required)
    {
        var found = AllByRole(roles, name, exact, level);
        return Single(found, Wanted(roles, name, level), required, () => RoleContext(roles));
    }

    public IReadOnlyList<IElement> AllByText(string text, bool exact)
    {
        var matching = elements()
            .Where(e => e.LocalName is not ("script" or "style" or "template") && !IsHidden(e) && Matches(TextOf(e), text, exact))
            .ToList();

        // The innermost element that holds the text, not every ancestor that also contains it.
        return [.. matching.Where(e => !matching.Any(other => other != e && e.Contains(other)))];
    }

    public IElement? ByText(string text, bool exact, bool required) =>
        Single(AllByText(text, exact), $"text \"{text}\"", required, () => $"Its text is: \"{Shorten(Text())}\"");

    public IReadOnlyList<IElement> AllByLabel(string label, bool exact)
    {
        var found = new List<IElement>();
        foreach (var element in elements())
        {
            var control = element.LocalName == "label"
                ? Matches(TextOf(element), label, exact) ? ControlOf(element) : null
                : (element.GetAttribute("aria-label") is { } ariaLabel && Matches(ariaLabel, label, exact))
                  || (element.HasAttribute("aria-labelledby") && Matches(NameOf(element), label, exact))
                    ? element
                    : null;

            if (control is not null && !found.Contains(control))
            {
                found.Add(control);
            }
        }

        return found;
    }

    public IElement? ByLabel(string label, bool exact, bool required) =>
        Single(AllByLabel(label, exact), $"control labelled \"{label}\"", required, LabelContext);

    public IElement? DefinitionOf(string term, bool required)
    {
        var dt = Single(
            [.. elements().Where(e => e.LocalName == "dt" && !IsHidden(e) && Matches(TextOf(e), term, exact: true))],
            $"term \"{term}\"",
            required,
            () => $"Terms here: {List(elements().Where(e => e.LocalName == "dt").Select(e => $"\"{TextOf(e)}\""))}");

        for (var sibling = dt?.NextElementSibling; sibling is not null; sibling = sibling.NextElementSibling)
        {
            if (sibling.LocalName == "dd")
            {
                return sibling;
            }

            if (sibling.LocalName == "dt")
            {
                break;
            }
        }

        return required && dt is not null ? throw new QueryException($"The term \"{term}\" in {description} has no definition after it.") : null;
    }

    public IReadOnlyList<IElement> DataRows() =>
        [.. AllByRole(["row"], null, true, null).Where(row => row.QuerySelectorAll("*").Any(cell => RoleOf(cell) is "cell" or "gridcell"))];

    public IElement Row(string containing)
    {
        var rows = DataRows();
        return Single([.. rows.Where(row => Matches(TextOf(row), containing, exact: false))], $"row containing \"{containing}\"", true,
            () => $"Rows here: {List(rows.Select(row => $"\"{TextOf(row)}\""))}")!;
    }

    public IElement Field(string label)
    {
        var control = ByLabel(label, exact: true, required: true)!;
        return control.Closest("fluent-field") ?? control.ParentElement ?? control;
    }

    public string Text() => text();

    public static IReadOnlyCollection<string> RegionRoles => Regions;

    public static IReadOnlyCollection<string> DialogRoles => Dialogs;

    private IElement? Single(IReadOnlyList<IElement> found, string wanted, bool required, Func<string> context) => found.Count switch
    {
        1 => found[0],
        0 when !required => null,
        0 => throw new QueryException($"Found no {wanted} in {description}. {context()}"),
        _ => throw new QueryException($"Found {found.Count} of {wanted} in {description}, expected one: {List(found.Select(Describe))}"),
    };

    private string RoleContext(IReadOnlyCollection<string> roles)
    {
        var accessible = elements().Where(e => !IsHidden(e) && RoleOf(e) is { } role && role is not ("paragraph" or "presentation" or "none")).ToList();
        var sameRole = accessible.Where(e => roles.Contains(RoleOf(e)!)).ToList();
        return sameRole.Count > 0
            ? $"Of that role there is: {List(sameRole.Select(Describe))}"
            : $"Roles here: {List(accessible.Select(Describe).Distinct())}";
    }

    private string LabelContext() =>
        $"Labels here: {List(elements().Where(e => e.LocalName == "label" || e.HasAttribute("aria-label")).Select(e => $"\"{(e.LocalName == "label" ? TextOf(e) : e.GetAttribute("aria-label"))}\""))}";

    private static string Wanted(IReadOnlyCollection<string> roles, string? name, int? level) =>
        string.Join(" or ", roles) + (level is null ? "" : $" (level {level})") + (name is null ? "" : $" named \"{name}\"");

    private static string List(IEnumerable<string> items)
    {
        var all = items.ToList();
        return all.Count == 0 ? "nothing" : string.Join(", ", all.Take(40)) + (all.Count > 40 ? $", … ({all.Count - 40} more)" : "");
    }

    private static string Shorten(string text) => text.Length <= 500 ? text : text[..500] + "…";
}

/// <summary>A query found nothing, or more than the one element it expected.</summary>
public sealed class QueryException(string message) : Exception(message);
