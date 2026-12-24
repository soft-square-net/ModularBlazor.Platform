using System.Text.Json.Serialization;
using soft.square.net.Share.All;

namespace soft.square.net.ModularBlazor.Abstractions;

/// <summary>
/// The standard picker capabilities (<see cref="ClientDialogAttribute.Provides"/>). Every picker dialog takes
/// <see cref="PickerParameters"/> and closes with a <see cref="PickerResult"/>, so a caller can use whichever module
/// provides one. Other capabilities follow the same "{kind}:{name}" form; the module that defines one documents its shapes.
/// </summary>
public static class PickerCapabilities
{
    /// <summary>Files and images (the Storage module). <see cref="PickerParameters.Accept"/> and <see cref="PickerParameters.PublicOnly"/> apply.</summary>
    public const string Asset = "picker:asset";

    /// <summary>Keywords (tags). <see cref="PickerParameters.Search"/> applies.</summary>
    public const string Keyword = "picker:keyword";

    /// <summary>Terms of a taxonomy (sections, categories).</summary>
    public const string Term = "picker:term";

    /// <summary>Concepts (people, places, organisations) of a knowledge graph.</summary>
    public const string Concept = "picker:concept";

    /// <summary>
    /// Members of the current tenant (ids are user ids, the token's <c>sub</c>). The host provides one that searches by
    /// name; a module such as Organization may provide a richer one (by organization unit), which callers then get
    /// instead. <see cref="PickerParameters.UnitId"/> applies; <see cref="PickedItem.Detail"/> is the email address when
    /// the user may see it.
    /// </summary>
    public const string User = "picker:user";

    /// <summary>
    /// A theme color token (<see cref="ThemeTokens.Colors"/>: primary, muted, accent, brand-1, ...), never a raw color, so
    /// it follows the theme and dark mode. The host provides <c>platform/pick-color</c>; a module may provide a richer one
    /// (a brand palette), which callers then get instead. <see cref="PickerParameters.Values"/> limits the tokens offered;
    /// ids are tokens.
    /// </summary>
    public const string Color = "picker:color";

    /// <summary>
    /// A theme font token (<see cref="ThemeTokens.Fonts"/>: body, heading, serif, sans, mono). The host provides
    /// <c>platform/pick-font</c>. <see cref="PickerParameters.Values"/> limits the tokens offered; ids are tokens.
    /// </summary>
    public const string Font = "picker:font";

    /// <summary>
    /// A field template (a display) of the DynamicFields module, which provides the dialog and checks its own permission.
    /// Pass the field's key in <see cref="PickerParameters.Values"/>[0]: only templates that fit that field are offered.
    /// Ids are display keys.
    /// </summary>
    public const string Display = "picker:display";

    /// <summary>
    /// A post template of the Content Designer module, which provides the dialog and checks its own permission. Pass the
    /// post kind in <see cref="PickerParameters.Values"/>[0]: only templates for that kind are offered. Ids are template ids.
    /// </summary>
    public const string PostTemplate = "picker:post-template";
}

/// <summary>
/// What a picker dialog is opened with (web JSON: <c>{ multiple, selected, accept?, publicOnly?, unitId?, values?, search? }</c>).
/// A picker ignores what does not apply to it.
/// </summary>
/// <param name="Multiple">True: the user may pick several items.</param>
/// <param name="Selected">The ids picked already, shown as selected.</param>
/// <param name="Accept">Assets: what may be picked, like an HTML accept attribute ("image/*", ".pdf,.docx").</param>
/// <param name="PublicOnly">Assets: only files with a public URL (for content that is published).</param>
/// <param name="UnitId">Users: the organization unit to start in (a picker that knows units; others ignore it).</param>
/// <param name="Values">
/// Colors and fonts: the tokens that may be picked, in order (a field's style offers only part of its set); null: all of
/// them. Tokens the picker doesn't know are left out.
/// </param>
public sealed record PickerParameters(
    bool Multiple = false,
    IReadOnlyList<string>? Selected = null,
    string? Accept = null,
    bool? PublicOnly = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? UnitId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? Values = null)
{
    /// <summary>
    /// What the picker searches for as it opens (the words selected in a text); the person may change it. Null or empty: no
    /// search. A property, not a constructor parameter, so modules built against an earlier version keep working.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Search { get; init; }
}

/// <summary>
/// What a picker dialog closes with (web JSON: <c>{ ids, items: [{ id, text, thumbnailUrl?, url?, detail? }] }</c>): the ids in
/// the order picked, and enough about each item to show it without asking its module.
/// </summary>
public sealed record PickerResult(IReadOnlyList<string> Ids, IReadOnlyList<PickedItem> Items);

/// <summary>One picked item.</summary>
/// <param name="Id">Its id in the providing module, as text.</param>
/// <param name="Text">What to show for it (a file name, a term's name).</param>
/// <param name="ThumbnailUrl">A small image, when it has one.</param>
/// <param name="Url">Where it is served (an asset's public URL).</param>
/// <param name="Detail">A second line to show under the text (a user's email address, when the user may see it).</param>
public sealed record PickedItem(string Id, string Text, string? ThumbnailUrl = null, string? Url = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Detail = null);

public static class PickerDialogExtensions
{
    /// <summary>
    /// Opens the first dialog that provides <paramref name="capability"/> and returns what was picked, or null when the
    /// user canceled.
    /// </summary>
    /// <exception cref="ModuleDialogException">No module in the user's catalog provides the capability.</exception>
    public static async Task<PickerResult?> PickAsync(this IModuleDialogs dialogs, string capability, PickerParameters? parameters = null,
        DialogOptions? options = null, CancellationToken cancellationToken = default)
    {
        var id = dialogs.FindProvider(capability)
            ?? throw new ModuleDialogException($"No module you can use provides '{capability}'.");
        var result = await dialogs.ShowAsync(id, parameters ?? new PickerParameters(), options, cancellationToken);
        return result.Canceled ? null : result.As<PickerResult>() ?? new PickerResult([], []);
    }
}

/// <summary>
/// How a host orders the dialogs that provide a capability (<see cref="IModuleDialogs.FindProviders"/>): the modules'
/// dialogs the user may be offered, in module id order, then the host's own, which are fallbacks. Each one's
/// <see cref="ModuleDialogInfo.Title"/> comes back in the user's language (the current UI culture).
/// </summary>
public static class DialogProviders
{
    /// <param name="moduleDialogs">The dialogs of the user's catalog.</param>
    /// <param name="hostDialogs">The host's own dialogs (no module, no permissions).</param>
    /// <param name="permissions">
    /// The user's permissions. A dialog with <see cref="ModuleDialogInfo.Permissions"/> is offered only when one of them is
    /// held; while they are not loaded (or there are none), it is not offered and the next provider is.
    /// </param>
    public static IReadOnlyList<ModuleDialogInfo> Order(string capability, IEnumerable<ModuleDialogInfo> moduleDialogs,
        IEnumerable<ModuleDialogInfo> hostDialogs, Shell.IUserPermissions? permissions)
    {
        if (string.IsNullOrWhiteSpace(capability)) return [];
        var modules = moduleDialogs
            .Where(d => d.HasCapability(capability) && MayOffer(d, permissions))
            .OrderBy(d => d.ModuleId, StringComparer.OrdinalIgnoreCase)
            .ThenBy(d => d.Id, StringComparer.OrdinalIgnoreCase);
        var host = hostDialogs
            .Where(d => d.HasCapability(capability))
            .OrderBy(d => d.Id, StringComparer.OrdinalIgnoreCase);
        // Callers show Title as it is (a button, a menu), before the module and its language files are loaded.
        return modules.Concat(host).Select(d => d with { Title = d.LocalTitle }).ToList();
    }

    private static bool MayOffer(ModuleDialogInfo dialog, Shell.IUserPermissions? permissions) =>
        dialog.Permissions is not { Count: > 0 } required
        || (permissions is { IsLoaded: true } held && required.Any(held.Has));
}
