using soft.square.net.WebApi.Contracts.Packs;

namespace soft.square.net.WebApi.Packs;

/// <summary>
/// One call of a module's <see cref="IConfigurationPackContributor"/>, as it goes over the provider route
/// (<c>providers/configuration-pack/{module}</c>) to a module of another pool. Exactly one operation is set.
/// </summary>
internal sealed record PackOperation(
    bool List = false,
    PackExportRequest? Export = null,
    PackPartRequest? Plan = null,
    PackPartRequest? Apply = null,
    PackUndoRequest? Undo = null)
{
    public bool IsValid() =>
        (List ? 1 : 0) + (Export is null ? 0 : 1) + (Plan is null ? 0 : 1) + (Apply is null ? 0 : 1) + (Undo is null ? 0 : 1) == 1
        && Export is not { Selection: null }
        && Plan is not ({ Needed: null } or { Provided: null } or { Replace: null })
        && Apply is not ({ Needed: null } or { Provided: null } or { Replace: null });

    /// <summary>The same call as one that came over HTTP: never the platform's own, whatever the body said.</summary>
    public PackOperation FromOutside() => this with
    {
        Plan = Plan is null ? null : Plan with { System = false },
        Apply = Apply is null ? null : Apply with { System = false },
        Undo = Undo is null ? null : Undo with { System = false }
    };

    public static async Task<PackResponse> RunAsync(IConfigurationPackContributor module, PackOperation operation, CancellationToken ct)
    {
        if (operation.List) return new(Catalog: await module.ListAsync(ct));
        if (operation.Export is { } export) return new(Exported: await module.ExportAsync(export, ct));
        if (operation.Plan is { } plan) return new(Plan: await module.PlanAsync(plan, ct));
        if (operation.Apply is { } apply) return new(Applied: await module.ApplyAsync(apply, ct));
        await module.UndoAsync(operation.Undo!, ct);
        return new(Undone: true);
    }
}

internal sealed record PackResponse(
    PackCatalog? Catalog = null,
    PackExported? Exported = null,
    PackPlan? Plan = null,
    PackApplied? Applied = null,
    bool Undone = false)
{
    /// <summary>The response carries a whole answer to <paramref name="operation"/>.</summary>
    public bool Answers(PackOperation operation) =>
        operation.List ? Catalog is { Items: not null }
        : operation.Export is not null ? Exported is { Requires: not null, Warnings: not null }
        : operation.Plan is not null ? Plan is { Items: not null, Provides: not null } && Known(Plan.Items)
        : operation.Apply is not null ? Applied is { Items: not null, Provides: not null } && Known(Applied.Items)
        : Undone;

    private static bool Known(IReadOnlyList<PackItem> items) =>
        items.All(i => i is { Type: not null, Key: not null } && PackActions.IsKnown(i.Action));
}
