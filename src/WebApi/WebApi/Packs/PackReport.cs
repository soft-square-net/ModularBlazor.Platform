using soft.square.net.WebApi.Contracts.Packs;

namespace soft.square.net.WebApi.Packs;

/// <summary>One item of a report: a <see cref="PackItem"/> and the module it belongs to.</summary>
/// <param name="Id">What the caller sends back to replace it (<see cref="PackItem.Id"/>).</param>
public sealed record PackReportItem(
    string Module, string Id, string Type, string Key, string Action, string? Detail, bool Replaceable, bool Blocks)
{
    internal static PackReportItem Of(string module, PackItem i) =>
        new(module, i.Id, i.Type, i.Key, i.Action, i.Detail, i.Replaceable, i.Blocks);
}

/// <summary>What installing a pack would do (<see cref="Installed"/> false) or did.</summary>
/// <param name="CanInstall">No item blocks.</param>
/// <param name="Stamp">Goes back with the install: if anything changed since the preview, it is refused.</param>
/// <param name="Stale">The install was refused because the preview is out of date; nothing changed.</param>
public sealed record PackReport(bool CanInstall, bool Installed, string Stamp, IReadOnlyList<PackReportItem> Items, bool Stale = false);

/// <summary>One module's resources that can go into a pack; <see cref="Problem"/>: why it did not answer.</summary>
public sealed record PackModuleCatalog(string Module, IReadOnlyList<PackCatalogItem> Items, string? Problem = null);

/// <summary>A resource chosen for a new pack.</summary>
public sealed record PackSelection(string Type, string Key);

/// <summary>A new pack from the tenant: its header and the resources chosen.</summary>
public sealed record PackExportSpec(
    string Id, int Version, IReadOnlyDictionary<string, string> Name, IReadOnlyList<PackSelection> Selection,
    IReadOnlyDictionary<string, string>? Description = null);

/// <summary>The pack and what was asked for and is not in it; <see cref="Pack"/> null: nothing could be exported.</summary>
public sealed record PackExportResult(ConfigurationPack? Pack, IReadOnlyList<string> Warnings);
