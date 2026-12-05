using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace soft.square.net.WebApi.Contracts.Packs;

/// <summary>
/// A configuration pack: what a tenant needs for one use (a news article kind: its fields, displays and templates) as
/// one versioned file. Each part belongs to one module, which alone reads and writes its <see cref="PackPart.Content"/>
/// (<see cref="IConfigurationPackContributor"/>). Nothing in a pack is a database id of the tenant it came from.
/// </summary>
/// <param name="Format">Always <see cref="FormatName"/>.</param>
/// <param name="FormatVersion">The version of this shape; a newer one than <see cref="CurrentFormatVersion"/> is refused.</param>
/// <param name="Id">The pack's own id (lowercase words of a-z and 0-9 joined by '.' or '-'): <c>news.article</c>.</param>
/// <param name="Version">The pack's version, 1 or more.</param>
/// <param name="Name">The name by language; <c>ar</c> and <c>en</c> are required.</param>
/// <param name="Parts">One per module.</param>
/// <param name="Description">What the pack is for, by language.</param>
public sealed record ConfigurationPack(
    string Format,
    int FormatVersion,
    string Id,
    int Version,
    IReadOnlyDictionary<string, string> Name,
    IReadOnlyList<PackPart> Parts,
    IReadOnlyDictionary<string, string>? Description = null)
{
    public const string FormatName = "modularblazor.configuration-pack";
    public const int CurrentFormatVersion = 1;

    /// <summary>The largest pack, as JSON text.</summary>
    public const int MaxLength = 8 * 1024 * 1024;

    public const int MaxParts = 32;
    public const int MaxIdLength = 100;
    public const int MaxTextLength = 2000;

    /// <summary>Why this is not a pack this version reads; empty when it is one.</summary>
    public IReadOnlyList<string> Problems()
    {
        var problems = new List<string>();
        if (Format != FormatName) return [$"This is not a configuration pack (its format is not '{FormatName}')."];
        if (FormatVersion is < 1 or > CurrentFormatVersion)
            return [$"Version {FormatVersion} of the pack format is not supported (up to {CurrentFormatVersion})."];
        if (Id is not { Length: > 0 and <= MaxIdLength } || !PackIds.Pattern().IsMatch(Id))
            problems.Add("The pack's id is lowercase words of a-z and 0-9 joined by '.' or '-'.");
        if (Version < 1) problems.Add("The pack's version is 1 or more.");
        if (Name is null || !Has("ar") || !Has("en")) problems.Add("The pack needs its name in Arabic (ar) and English (en).");
        if (Name?.Values.Concat(Description?.Values ?? []).Any(v => v is null || v.Length > MaxTextLength) == true)
            problems.Add($"A name or description is at most {MaxTextLength} characters.");
        if (Parts is not { Count: > 0 and <= MaxParts }) problems.Add($"A pack has 1 to {MaxParts} parts.");
        else if (Parts.Any(p => p is null || string.IsNullOrWhiteSpace(p.Module) || p.Content.ValueKind != JsonValueKind.Object
                     || p.Requires?.Any(r => r is null || string.IsNullOrWhiteSpace(r.Type) || string.IsNullOrWhiteSpace(r.Key)) == true))
            problems.Add("Each part names its module, has an object as content, and names what it requires by type and key.");
        else if (Parts.GroupBy(p => p.Module, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
            problems.Add("The pack has two parts for one module.");
        return problems;

        bool Has(string language) => Name.TryGetValue(language, out var text) && !string.IsNullOrWhiteSpace(text);
    }
}

internal static partial class PackIds
{
    [GeneratedRegex("^[a-z0-9]+(?:[.-][a-z0-9]+)*$")]
    internal static partial Regex Pattern();
}

/// <summary>One module's part of a pack.</summary>
/// <param name="Module">The module that reads it: the module id.</param>
/// <param name="Content">The module's own versioned shape.</param>
/// <param name="Requires">What it needs to be there, from other modules' parts or already in the tenant.</param>
public sealed record PackPart(string Module, JsonElement Content, IReadOnlyList<PackResource>? Requires = null);

/// <summary>
/// A thing one module's part needs or brings. <see cref="Type"/> starts with the owning module's id and a '.':
/// <c>dynamicfields.field</c>, <c>dynamicfields.display</c>, <c>contentdesigner.template</c>.
/// </summary>
/// <param name="Facts">What the owner tells others about it (a field's version and value keys); null in a pack file.</param>
public sealed record PackResource(string Type, string Key, JsonElement? Facts = null)
{
    /// <summary>The module that owns resources of this type.</summary>
    [JsonIgnore]
    public string Module => Type.Split('.', 2)[0];
}

/// <summary>What installing does with one item of a pack.</summary>
public static class PackActions
{
    /// <summary>It is not here: it is made.</summary>
    public const string Create = "create";

    /// <summary>It is here and differs, and the caller chose the pack's.</summary>
    public const string Update = "update";

    /// <summary>It is here the same already: nothing to do.</summary>
    public const string Skip = "skip";

    /// <summary>
    /// It cannot simply be made. This tenant's is kept, unless the item is <see cref="PackItem.Replaceable"/> and the caller
    /// replaces it; when it <see cref="PackItem.Blocks"/>, nothing of the pack is installed.
    /// </summary>
    public const string Conflict = "conflict";

    public static bool IsKnown(string? action) => action is Create or Update or Skip or Conflict;
}

/// <summary>One item of a plan or of what was done.</summary>
/// <param name="Type">The resource type (<see cref="PackResource.Type"/>).</param>
/// <param name="Key">The resource's key.</param>
/// <param name="Action">One of <see cref="PackActions"/>.</param>
/// <param name="Detail">Why, in the caller's language.</param>
/// <param name="Replaceable">The caller may choose the pack's over this tenant's.</param>
/// <param name="Blocks">Nothing of the pack can be installed while this stands.</param>
public sealed record PackItem(string Type, string Key, string Action, string? Detail = null, bool Replaceable = false, bool Blocks = false)
{
    /// <summary>How a caller names the item in the replace choices: <c>{type}:{key}</c>.</summary>
    [JsonIgnore]
    public string Id => $"{Type}:{Key}";
}

/// <summary>Something of the tenant that can go into a pack.</summary>
public sealed record PackCatalogItem(string Type, string Key, string Title, string? Detail = null);

public sealed record PackCatalog(IReadOnlyList<PackCatalogItem> Items);

/// <summary>What an export asks one module for: these of its resources (type and key).</summary>
public sealed record PackExportRequest(IReadOnlyList<PackResource> Selection);

/// <summary>
/// One module's part of a new pack. <see cref="Content"/> is null when nothing selected exists. <see cref="Requires"/>
/// names what the content needs from other modules (the host asks them to add it). <see cref="Warnings"/>: what was
/// asked for and is not in it, in the caller's language.
/// </summary>
public sealed record PackExported(JsonElement? Content, IReadOnlyList<PackResource> Requires, IReadOnlyList<string> Warnings);

/// <summary>
/// One module's part to plan or install.
/// </summary>
/// <param name="Content">The part's content.</param>
/// <param name="Needed">Resources of this module that other parts require: answer for them in <see cref="PackPlan.Provides"/>.</param>
/// <param name="Provided">What the parts planned or installed before this one will have or have, with their facts.</param>
/// <param name="Replace">The <see cref="PackItem.Id"/>s the caller chose to replace.</param>
/// <param name="System">
/// The platform itself installs (a tenant seed): there is no user, so no user's rights are checked. Only the host sets
/// it, in process; a call over HTTP never carries it.
/// </param>
public sealed record PackPartRequest(
    JsonElement Content,
    IReadOnlyList<PackResource> Needed,
    IReadOnlyList<PackResource> Provided,
    IReadOnlyList<string> Replace,
    bool System = false);

/// <summary>
/// What installing a part would do. <see cref="Provides"/>: the resources that will be there afterwards (the part's own
/// and the <see cref="PackPartRequest.Needed"/> ones this tenant has). <see cref="State"/>: anything that changes when the
/// tenant's side of the plan changes (versions), so an install of a stale preview is refused.
/// </summary>
public sealed record PackPlan(IReadOnlyList<PackItem> Items, IReadOnlyList<PackResource> Provides, string? State = null);

/// <summary>
/// What installing a part did. <see cref="Undo"/> is handed back to <see cref="IConfigurationPackContributor.UndoAsync"/>
/// when a later part fails, so the pack is never half installed; null when nothing changed.
/// </summary>
public sealed record PackApplied(IReadOnlyList<PackItem> Items, IReadOnlyList<PackResource> Provides, JsonElement? Undo = null);

/// <summary>Take back one <see cref="PackApplied"/>.</summary>
public sealed record PackUndoRequest(JsonElement Undo, bool System = false);

/// <summary>
/// A module's side of configuration packs. Declare it as
/// <c>new ModuleProvider(ProviderContracts.ConfigurationPack, "&lt;module id&gt;")</c> (the key <b>is</b> the module id) and
/// register it in the module's services (scoped). It runs in a scope of the tenant, as the asking user when there is one.
/// <list type="bullet">
/// <item>Check the caller's rights in every method, unless the request says <see cref="PackPartRequest.System"/>.</item>
/// <item><see cref="PlanAsync"/> changes nothing.</item>
/// <item><see cref="ApplyAsync"/> saves all of the part or nothing of it (one transaction), and nothing when the plan has
/// an item that <see cref="PackItem.Blocks"/>.</item>
/// <item>Installing the same pack again changes nothing: every item is <see cref="PackActions.Skip"/>.</item>
/// </list>
/// </summary>
public interface IConfigurationPackContributor
{
    /// <summary>The module id.</summary>
    string Key { get; }

    /// <summary>What of the tenant can be exported.</summary>
    Task<PackCatalog> ListAsync(CancellationToken ct);

    Task<PackExported> ExportAsync(PackExportRequest request, CancellationToken ct);

    Task<PackPlan> PlanAsync(PackPartRequest request, CancellationToken ct);

    Task<PackApplied> ApplyAsync(PackPartRequest request, CancellationToken ct);

    /// <summary>Removes what an <see cref="ApplyAsync"/> just made and puts back what it changed, as far as unchanged since.</summary>
    Task UndoAsync(PackUndoRequest request, CancellationToken ct);
}
