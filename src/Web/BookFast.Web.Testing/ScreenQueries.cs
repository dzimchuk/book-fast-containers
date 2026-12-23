using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;

namespace BookFast.Web.Testing;

/// <summary>
/// Testing Library style queries for bUnit components and parsed (AngleSharp) pages: find elements by what the user sees and what assistive technology announces
/// (role and accessible name, label, text) rather than by CSS classes, ids or component-library tags.
/// </summary>
/// <remarks>
/// <para>
/// Queries on a rendered component read its latest markup on every call, so query again after an interaction rather
/// than holding on to an element. Queries on an element search inside it (e.g. <c>page.Dialog().Button("Delete")</c>).
/// </para>
/// <para>
/// <c>Get…</c> throws unless exactly one element matches, and the message lists what is there instead. <c>Query…</c>
/// returns null (or an empty list) when nothing matches. Pair every absence check with a check of what is shown
/// instead, so that a renamed button doesn't make the absence check pass by accident.
/// </para>
/// <para>
/// Names match exactly (whitespace collapsed) by default. With <c>exact: false</c> they match a case-insensitive part.
/// </para>
/// </remarks>
public static class ScreenQueries
{
    // Rendered component.

    public static IElement GetByRole(this IRenderedComponent<IComponent> cut, string role, string? name = null, bool exact = true, int? level = null) =>
        Scope.Of(cut).ByRole([role], name, exact, level, required: true)!;

    public static IElement? QueryByRole(this IRenderedComponent<IComponent> cut, string role, string? name = null, bool exact = true, int? level = null) =>
        Scope.Of(cut).ByRole([role], name, exact, level, required: false);

    public static IReadOnlyList<IElement> QueryAllByRole(this IRenderedComponent<IComponent> cut, string role, string? name = null, bool exact = true, int? level = null) =>
        Scope.Of(cut).AllByRole([role], name, exact, level);

    public static IElement GetByText(this IRenderedComponent<IComponent> cut, string text, bool exact = true) =>
        Scope.Of(cut).ByText(text, exact, required: true)!;

    public static IElement? QueryByText(this IRenderedComponent<IComponent> cut, string text, bool exact = true) =>
        Scope.Of(cut).ByText(text, exact, required: false);

    public static IReadOnlyList<IElement> QueryAllByText(this IRenderedComponent<IComponent> cut, string text, bool exact = true) =>
        Scope.Of(cut).AllByText(text, exact);

    /// <summary>The form control labelled <paramref name="label"/> (<c>&lt;label&gt;</c>, <c>aria-label</c> or <c>aria-labelledby</c>).</summary>
    public static IElement Input(this IRenderedComponent<IComponent> cut, string label, bool exact = true) =>
        Scope.Of(cut).ByLabel(label, exact, required: true)!;

    public static IElement? QueryInput(this IRenderedComponent<IComponent> cut, string label, bool exact = true) =>
        Scope.Of(cut).ByLabel(label, exact, required: false);

    /// <summary>The block around the control labelled <paramref name="label"/>: its label, the control and its validation message.</summary>
    public static IElement FieldOf(this IRenderedComponent<IComponent> cut, string label) => Scope.Of(cut).Field(label);

    public static IElement Button(this IRenderedComponent<IComponent> cut, string name, bool exact = true) => cut.GetByRole("button", name, exact);

    public static IElement? QueryButton(this IRenderedComponent<IComponent> cut, string name, bool exact = true) => cut.QueryByRole("button", name, exact);

    public static IElement Link(this IRenderedComponent<IComponent> cut, string name, bool exact = true) => cut.GetByRole("link", name, exact);

    public static IElement? QueryLink(this IRenderedComponent<IComponent> cut, string name, bool exact = true) => cut.QueryByRole("link", name, exact);

    public static IElement Heading(this IRenderedComponent<IComponent> cut, string name, int? level = null, bool exact = true) => cut.GetByRole("heading", name, exact, level);

    public static IElement? QueryHeading(this IRenderedComponent<IComponent> cut, string name, int? level = null, bool exact = true) => cut.QueryByRole("heading", name, exact, level);

    public static IElement Alert(this IRenderedComponent<IComponent> cut) => cut.GetByRole("alert");

    public static IReadOnlyList<IElement> Alerts(this IRenderedComponent<IComponent> cut) => cut.QueryAllByRole("alert");

    public static IElement Status(this IRenderedComponent<IComponent> cut) => cut.GetByRole("status");

    public static IReadOnlyList<IElement> Statuses(this IRenderedComponent<IComponent> cut) => cut.QueryAllByRole("status");

    /// <summary>A named part of the page: a region, landmark, article, form or group (a fieldset is named by its legend).</summary>
    public static IElement Region(this IRenderedComponent<IComponent> cut, string name, bool exact = true) =>
        Scope.Of(cut).ByRole(Scope.RegionRoles, name, exact, null, required: true)!;

    public static IElement? QueryRegion(this IRenderedComponent<IComponent> cut, string name, bool exact = true) =>
        Scope.Of(cut).ByRole(Scope.RegionRoles, name, exact, null, required: false);

    /// <summary>The open dialog, alert dialogs included.</summary>
    public static IElement Dialog(this IRenderedComponent<IComponent> cut) => Scope.Of(cut).ByRole(Scope.DialogRoles, null, true, null, required: true)!;

    public static IElement? QueryDialog(this IRenderedComponent<IComponent> cut) => Scope.Of(cut).ByRole(Scope.DialogRoles, null, true, null, required: false);

    public static IElement Image(this IRenderedComponent<IComponent> cut, string alt) => cut.GetByRole("img", alt);

    public static IReadOnlyList<IElement> Images(this IRenderedComponent<IComponent> cut) => cut.QueryAllByRole("img");

    /// <summary>The rows of tables and grids that hold data: header rows left out.</summary>
    public static IReadOnlyList<IElement> Rows(this IRenderedComponent<IComponent> cut) => Scope.Of(cut).DataRows();

    /// <summary>The one data row whose text contains <paramref name="text"/>.</summary>
    public static IElement Row(this IRenderedComponent<IComponent> cut, string text) => Scope.Of(cut).Row(text);

    /// <summary>The <c>&lt;dd&gt;</c> that follows the <c>&lt;dt&gt;</c> reading <paramref name="term"/>.</summary>
    public static IElement DefinitionOf(this IRenderedComponent<IComponent> cut, string term) => Scope.Of(cut).DefinitionOf(term, required: true)!;

    public static IElement? QueryDefinitionOf(this IRenderedComponent<IComponent> cut, string term) => Scope.Of(cut).DefinitionOf(term, required: false);

    /// <summary>The text the user reads: hidden parts, scripts and attributes left out, whitespace collapsed.</summary>
    public static string VisibleText(this IRenderedComponent<IComponent> cut) => Scope.Of(cut).Text();

    // Inside an element, or a whole parsed document (SSR tests).

    public static IElement GetByRole(this IParentNode scope, string role, string? name = null, bool exact = true, int? level = null) =>
        Scope.Of(scope).ByRole([role], name, exact, level, required: true)!;

    public static IElement? QueryByRole(this IParentNode scope, string role, string? name = null, bool exact = true, int? level = null) =>
        Scope.Of(scope).ByRole([role], name, exact, level, required: false);

    public static IReadOnlyList<IElement> QueryAllByRole(this IParentNode scope, string role, string? name = null, bool exact = true, int? level = null) =>
        Scope.Of(scope).AllByRole([role], name, exact, level);

    public static IElement GetByText(this IParentNode scope, string text, bool exact = true) => Scope.Of(scope).ByText(text, exact, required: true)!;

    public static IElement? QueryByText(this IParentNode scope, string text, bool exact = true) => Scope.Of(scope).ByText(text, exact, required: false);

    public static IReadOnlyList<IElement> QueryAllByText(this IParentNode scope, string text, bool exact = true) => Scope.Of(scope).AllByText(text, exact);

    public static IElement Input(this IParentNode scope, string label, bool exact = true) => Scope.Of(scope).ByLabel(label, exact, required: true)!;

    public static IElement? QueryInput(this IParentNode scope, string label, bool exact = true) => Scope.Of(scope).ByLabel(label, exact, required: false);

    public static IElement FieldOf(this IParentNode scope, string label) => Scope.Of(scope).Field(label);

    public static IElement Button(this IParentNode scope, string name, bool exact = true) => scope.GetByRole("button", name, exact);

    public static IElement? QueryButton(this IParentNode scope, string name, bool exact = true) => scope.QueryByRole("button", name, exact);

    public static IElement Link(this IParentNode scope, string name, bool exact = true) => scope.GetByRole("link", name, exact);

    public static IElement? QueryLink(this IParentNode scope, string name, bool exact = true) => scope.QueryByRole("link", name, exact);

    public static IElement Heading(this IParentNode scope, string name, int? level = null, bool exact = true) => scope.GetByRole("heading", name, exact, level);

    public static IElement? QueryHeading(this IParentNode scope, string name, int? level = null, bool exact = true) => scope.QueryByRole("heading", name, exact, level);

    public static IElement Alert(this IParentNode scope) => scope.GetByRole("alert");

    public static IReadOnlyList<IElement> Alerts(this IParentNode scope) => scope.QueryAllByRole("alert");

    public static IElement Status(this IParentNode scope) => scope.GetByRole("status");

    public static IReadOnlyList<IElement> Statuses(this IParentNode scope) => scope.QueryAllByRole("status");

    public static IElement Region(this IParentNode scope, string name, bool exact = true) =>
        Scope.Of(scope).ByRole(Scope.RegionRoles, name, exact, null, required: true)!;

    public static IElement? QueryRegion(this IParentNode scope, string name, bool exact = true) =>
        Scope.Of(scope).ByRole(Scope.RegionRoles, name, exact, null, required: false);

    public static IElement Image(this IParentNode scope, string alt) => scope.GetByRole("img", alt);

    public static IReadOnlyList<IElement> Images(this IParentNode scope) => scope.QueryAllByRole("img");

    public static IReadOnlyList<IElement> Rows(this IParentNode scope) => Scope.Of(scope).DataRows();

    public static IElement Row(this IParentNode scope, string text) => Scope.Of(scope).Row(text);

    public static IElement DefinitionOf(this IParentNode scope, string term) => Scope.Of(scope).DefinitionOf(term, required: true)!;

    public static IElement? QueryDefinitionOf(this IParentNode scope, string term) => Scope.Of(scope).DefinitionOf(term, required: false);

    public static string VisibleText(this IParentNode scope) => Scope.Of(scope).Text();

    // About an element.

    /// <summary>The cell of a table or grid row that sits under the column header named <paramref name="column"/>.</summary>
    public static IElement Cell(this IElement row, string column) => AccessibilityTree.CellOf(row, column);

    /// <summary>The element's accessible name: what a screen reader announces it as.</summary>
    public static string AccessibleName(this IElement element) => AccessibilityTree.NameOf(element);

    /// <summary>
    /// Disabled as the user experiences it: a <c>disabled</c> attribute (custom elements such as Fluent buttons included,
    /// which AngleSharp's <c>IsDisabled</c> doesn't recognise), <c>aria-disabled="true"</c>, or a disabled fieldset around it.
    /// </summary>
    public static bool AppearsDisabled(this IElement element) =>
        element.HasAttribute("disabled") || element.GetAttribute("aria-disabled") == "true" || element.Closest("fieldset[disabled]") is not null;
}
