namespace BookFast.Web.UI;

/// <summary>Theme settings both apps put on <c>&lt;body&gt;</c>. See the token values in <c>css/bookfast-tokens.css</c>.</summary>
public static class BookFastTheme
{
    /// <summary>Brand seed Fluent UI Blazor builds its colour ramp from (<c>data-theme-color</c>).</summary>
    public const string AccentSeed = "#1B6B93";

    /// <summary>Mode (<c>data-theme</c>). Currently only "light" is supported.</summary>
    public const string Mode = "light";

    /// <summary>Class that makes the token and layout stylesheets apply to the page.</summary>
    public const string BodyClass = "bf-body";

    /// <summary>Static asset path of the standalone token stylesheet (usable outside Blazor).</summary>
    public const string TokenStylesheetPath = "_content/BookFast.Web.UI/css/bookfast-tokens.css";
}
