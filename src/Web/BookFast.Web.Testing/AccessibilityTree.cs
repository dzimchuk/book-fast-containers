using System.Text;
using AngleSharp.Dom;

namespace BookFast.Web.Testing;

/// <summary>
/// A small model of what assistive technology sees: an element's role, its accessible name and its text. It covers the
/// HTML the web apps render, not the whole of WAI-ARIA. Fluent UI's custom elements are mapped to the roles their web
/// components give themselves in the browser, so that knowledge stays here and not in the tests.
/// </summary>
internal static class AccessibilityTree
{
    private static readonly HashSet<string> NameFromContent =
    [
        "button", "link", "heading", "row", "cell", "gridcell", "columnheader", "rowheader", "checkbox", "radio",
        "option", "tab", "menuitem", "switch", "tooltip", "treeitem", "term",
    ];

    private static readonly HashSet<string> Labelable =
    [
        "input", "textarea", "select", "button", "meter", "output", "progress",
        "fluent-text-input", "fluent-textarea", "fluent-checkbox", "fluent-switch", "fluent-radio", "fluent-select",
        "fluent-combobox", "fluent-slider",
    ];

    public static string? RoleOf(IElement element)
    {
        if (element.GetAttribute("role") is { } explicitRole && explicitRole.Split(' ', StringSplitOptions.RemoveEmptyEntries) is [var first, ..])
        {
            return first;
        }

        return element.LocalName switch
        {
            "button" or "fluent-button" => "button",
            "a" => element.HasAttribute("href") ? "link" : null,
            "h1" or "h2" or "h3" or "h4" or "h5" or "h6" => "heading",
            "input" => InputRole(element),
            "textarea" or "fluent-text-input" or "fluent-textarea" => "textbox",
            "fluent-checkbox" => "checkbox",
            "select" => element.HasAttribute("multiple") ? "listbox" : "combobox",
            "option" => "option",
            "img" => element.GetAttribute("alt") is "" ? "presentation" : "img",
            "section" => HasOwnName(element) ? "region" : null,
            "form" => HasOwnName(element) ? "form" : null,
            "aside" => "complementary",
            "article" => "article",
            "nav" => "navigation",
            "main" => "main",
            "header" => IsInsideSectioningContent(element) ? null : "banner",
            "footer" => IsInsideSectioningContent(element) ? null : "contentinfo",
            "fieldset" => "group",
            "dialog" => "dialog",
            "fluent-dialog" => element.GetAttribute("type") == "alert" ? "alertdialog" : "dialog",
            "table" => "table",
            "tr" => "row",
            "td" => element.Closest("table") is { } table && RoleOf(table) is "grid" or "treegrid" ? "gridcell" : "cell",
            "th" => element.GetAttribute("scope") == "row" ? "rowheader" : "columnheader",
            "ul" or "ol" => "list",
            "li" => "listitem",
            "dt" => "term",
            "dd" => "definition",
            "progress" => "progressbar",
            "output" => "status",
            "hr" => "separator",
            "p" => "paragraph",
            _ => null,
        };
    }

    private static string? InputRole(IElement input) => (input.GetAttribute("type") ?? "text").ToLowerInvariant() switch
    {
        "button" or "submit" or "reset" or "image" => "button",
        "checkbox" => "checkbox",
        "radio" => "radio",
        "number" => "spinbutton",
        "range" => "slider",
        "search" => "searchbox",
        "hidden" or "file" => null,
        _ => input.HasAttribute("list") ? "combobox" : "textbox",
    };

    public static int? LevelOf(IElement element) =>
        int.TryParse(element.GetAttribute("aria-level"), out var level) ? level
        : element.LocalName is ['h', var digit] && char.IsAsciiDigit(digit) ? digit - '0'
        : null;

    public static bool IsHidden(IElement element)
    {
        for (var current = element; current is not null; current = current.ParentElement)
        {
            if (current.HasAttribute("hidden") || current.GetAttribute("aria-hidden") == "true")
            {
                return true;
            }
        }

        return false;
    }

    public static string NameOf(IElement element)
    {
        if (element.GetAttribute("aria-labelledby") is { Length: > 0 } labelledBy)
        {
            var referenced = labelledBy.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(id => ById(element, id))
                .OfType<IElement>()
                .Select(TextOf);
            var name = Normalize(string.Join(' ', referenced));
            if (name.Length > 0)
            {
                return name;
            }
        }

        if (element.GetAttribute("aria-label") is { } ariaLabel && Normalize(ariaLabel) is { Length: > 0 } label)
        {
            return label;
        }

        var native = element.LocalName switch
        {
            "input" when element.GetAttribute("type") is "button" or "submit" or "reset" => element.GetAttribute("value") ?? "",
            _ when Labelable.Contains(element.LocalName) => string.Join(' ', LabelsOf(element).Select(TextOf)),
            "img" => element.GetAttribute("alt") ?? "",
            "fieldset" => element.Children.FirstOrDefault(child => child.LocalName == "legend") is { } legend ? TextOf(legend) : "",
            "table" => element.Children.FirstOrDefault(child => child.LocalName == "caption") is { } caption ? TextOf(caption) : "",
            _ => "",
        };
        if (Normalize(native) is { Length: > 0 } nativeName)
        {
            return nativeName;
        }

        if (RoleOf(element) is { } role && NameFromContent.Contains(role) && TextOf(element) is { Length: > 0 } content)
        {
            return content;
        }

        return Normalize(element.GetAttribute("title") ?? "");
    }

    /// <summary>The text a user reads in <paramref name="node"/>: hidden parts, scripts and styles left out, whitespace collapsed.</summary>
    public static string TextOf(INode node)
    {
        var text = new StringBuilder();
        Append(node, text);
        return Normalize(text.ToString());

        static void Append(INode node, StringBuilder text)
        {
            if (node is IElement element)
            {
                if (element.LocalName is "script" or "style" or "template" || element.HasAttribute("hidden") || element.GetAttribute("aria-hidden") == "true")
                {
                    return;
                }

                if (element.LocalName == "img")
                {
                    text.Append(' ').Append(element.GetAttribute("alt")).Append(' ');
                    return;
                }
            }

            if (node.NodeType == NodeType.Text)
            {
                text.Append(node.TextContent);
                return;
            }

            foreach (var child in node.ChildNodes)
            {
                Append(child, text);
            }
        }
    }

    /// <summary>The labels of a form control: <c>&lt;label for&gt;</c> anywhere in the rendered tree, or a label around it.</summary>
    public static IEnumerable<IElement> LabelsOf(IElement control)
    {
        if (control.Id is { Length: > 0 } id)
        {
            foreach (var label in Tree(control).Where(e => e.LocalName == "label" && e.GetAttribute("for") == id))
            {
                yield return label;
            }
        }

        if (control.Closest("label") is { } wrapping && !wrapping.HasAttribute("for"))
        {
            yield return wrapping;
        }
    }

    /// <summary>The control a <c>&lt;label&gt;</c> names: the one it points at, or the first control inside it.</summary>
    public static IElement? ControlOf(IElement label) =>
        label.GetAttribute("for") is { Length: > 0 } id
            ? ById(label, id)
            : label.QuerySelectorAll("*").FirstOrDefault(e => Labelable.Contains(e.LocalName) && e.GetAttribute("type") != "hidden");

    public static bool Matches(string actual, string expected, bool exact) =>
        exact
            ? string.Equals(Normalize(actual), Normalize(expected), StringComparison.Ordinal)
            : Normalize(actual).Contains(Normalize(expected), StringComparison.OrdinalIgnoreCase);

    public static string Normalize(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    public static string Describe(IElement element) =>
        RoleOf(element) is { } role ? $"{role} \"{NameOf(element)}\"" : $"<{element.LocalName}>";

    private static IElement? ById(IElement anyElement, string id) => Tree(anyElement).FirstOrDefault(e => e.Id == id);

    /// <summary>Every element rendered alongside <paramref name="element"/>, for id references that leave a query's scope.</summary>
    private static IEnumerable<IElement> Tree(IElement element)
    {
        INode top = element;
        while (top.Parent is { } parent)
        {
            top = parent;
        }

        return top switch
        {
            IElement root => [root, .. root.QuerySelectorAll("*")],
            IParentNode parentNode => parentNode.QuerySelectorAll("*"),
            _ => [],
        };
    }

    private static bool HasOwnName(IElement element) =>
        element.HasAttribute("aria-label") || element.HasAttribute("aria-labelledby") || element.HasAttribute("title");

    // A header or footer is the page's banner or contentinfo only when it isn't part of an article, section and so on.
    private static bool IsInsideSectioningContent(IElement element) =>
        element.ParentElement?.Closest("article, aside, main, nav, section") is not null;

    /// <summary>The cell of <paramref name="row"/> under the column header named <paramref name="column"/>, column spans counted.</summary>
    public static IElement CellOf(IElement row, string column)
    {
        var table = row.ParentElement?.Closest("table, [role=table], [role=grid], [role=treegrid]")
            ?? throw new QueryException($"{Describe(row)} is not in a table or grid.");

        var headers = table.QuerySelectorAll("*").Where(e => RoleOf(e) == "columnheader").ToList();
        int? start = null;
        var position = 0;
        foreach (var header in headers)
        {
            if (Matches(TextOf(header), column, exact: true))
            {
                start = position;
                break;
            }

            position += Span(header);
        }

        if (start is null)
        {
            throw new QueryException($"Found no column \"{column}\". Columns: {string.Join(", ", headers.Select(h => $"\"{TextOf(h)}\""))}");
        }

        position = 0;
        foreach (var cell in row.Children.Where(e => RoleOf(e) is "cell" or "gridcell" or "rowheader" or "columnheader"))
        {
            if (start < position + Span(cell))
            {
                return cell;
            }

            position += Span(cell);
        }

        throw new QueryException($"{Describe(row)} has no cell under \"{column}\".");

        static int Span(IElement cell) => int.TryParse(cell.GetAttribute("colspan"), out var span) && span > 0 ? span : 1;
    }
}
