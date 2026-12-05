namespace soft.square.net.ModularBlazor.Abstractions;

/// <summary>
/// The theme's color and font tokens: what typed style values name (DynamicFields' <c>StyleVocabulary</c>: foreground
/// and background are colors, font is a font) and what the platform's pickers (<see cref="PickerCapabilities.Color"/>,
/// <see cref="PickerCapabilities.Font"/>) offer. Never raw colors or font names: MudTail maps each token to a palette
/// variable (<c>--mb-color-{token}</c>, <c>--mb-font-{token}</c>), so it follows the theme and its dark mode. Keep the
/// lists in step with DynamicFields' vocabulary and MudTail's <c>_theme-tokens.scss</c>.
/// </summary>
public static class ThemeTokens
{
    public static IReadOnlyList<string> Colors { get; } = ["primary", "secondary", "surface", "text", "muted", "accent", "inverse", "brand-1", "brand-2"];

    public static IReadOnlyList<string> Fonts { get; } = ["body", "heading", "serif", "sans", "mono"];

    /// <summary>The CSS of a color token (a MudTail variable).</summary>
    public static string ColorCss(string token) => $"var(--mb-color-{token})";

    /// <summary>The CSS of the text color that stays readable on a color token used as a background.</summary>
    public static string ContrastCss(string token) => $"var(--mb-color-{token}-contrast)";

    /// <summary>The CSS of a font token (a MudTail variable).</summary>
    public static string FontCss(string token) => $"var(--mb-font-{token})";

    /// <summary>A token's English name (an i18n key), or null for a token the platform doesn't know.</summary>
    public static string? NameOf(string token) => token switch
    {
        "primary" => "Primary",
        "secondary" => "Secondary",
        "surface" => "Surface",
        "text" => "Text",
        "muted" => "Muted",
        "accent" => "Accent",
        "inverse" => "Inverse",
        "brand-1" => "Brand 1",
        "brand-2" => "Brand 2",
        "body" => "Body",
        "heading" => "Heading",
        "serif" => "Serif",
        "sans" => "Sans-serif",
        "mono" => "Monospace",
        _ => null
    };

    /// <summary>
    /// The tokens a picker offers: <paramref name="values"/> in their order, keeping only the known ones; null or none
    /// known: every token of <paramref name="known"/>.
    /// </summary>
    public static IReadOnlyList<string> Offered(IReadOnlyList<string> known, IReadOnlyList<string>? values)
    {
        var offered = (values ?? []).Where(known.Contains).Distinct(StringComparer.Ordinal).ToList();
        return offered.Count > 0 ? offered : known;
    }
}

/// <summary>What a <see cref="ThemeTokenPicker"/> offers.</summary>
public enum ThemeTokenKind
{
    Color,
    Font
}
