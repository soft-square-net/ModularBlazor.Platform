using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Localization;
using soft.square.net.WebApi.Contracts.Packs;

namespace soft.square.net.WebApi.Packs;

/// <summary>
/// Plans, installs and exports configuration packs for the current scope's tenant. It knows no module's content: each
/// part goes to its module's contributor.
/// <list type="bullet">
/// <item>Parts are planned in dependency order (a part after those that own what it requires); each is told what the ones
/// before it will bring, with facts, so a pack's templates can be checked against fields the pack itself creates.</item>
/// <item>Nothing is installed while any item blocks. If a part then fails, the parts already installed are undone, newest
/// first, so a pack is never half installed.</item>
/// </list>
/// </summary>
internal sealed class PackOrchestrator(IPackModules modules, IStringLocalizer<PackOrchestrator> texts, ILogger<PackOrchestrator> log)
{
    private static readonly JsonElement NoContent = JsonSerializer.SerializeToElement(new { });

    /// <summary>The item type of a message about a module's part as a whole (<c>{module}.part</c>).</summary>
    private static string PartType(string module) => module + ".part";

    private sealed record Step(string Module, JsonElement Content, IReadOnlyList<PackResource> Needed);

    private sealed record Planned(Step Step, PackPlan Plan, PackPartRequest Request);

    public async Task<IReadOnlyList<PackModuleCatalog>> CatalogAsync(CancellationToken ct)
    {
        var catalogs = new List<PackModuleCatalog>();
        foreach (var module in await modules.ListAsync(ct))
        {
            var (response, problem) = await modules.AskAsync(module, new PackOperation(List: true), ct);
            catalogs.Add(new(module, response?.Catalog?.Items ?? [], problem));
        }
        return catalogs;
    }

    public async Task<PackReport> PlanAsync(ConfigurationPack pack, IReadOnlyList<string> replace, bool system, CancellationToken ct) =>
        (await PlanStepsAsync(pack, replace, system, ct)).Report;

    /// <param name="stamp">The preview's stamp; null installs whatever the plan is now (the platform's own installs).</param>
    public async Task<PackReport> InstallAsync(ConfigurationPack pack, IReadOnlyList<string> replace, string? stamp, bool system,
        CancellationToken ct)
    {
        var (planned, report) = await PlanStepsAsync(pack, replace, system, ct);
        if (stamp is not null && stamp != report.Stamp) return report with { Stale = true };
        if (!report.CanInstall) return report;

        var provided = new List<PackResource>();
        var items = new List<PackReportItem>();
        var done = new List<(string Module, JsonElement Undo)>();
        foreach (var (step, plan, request) in planned)
        {
            // A part with nothing to change is not called: what its plan said stands.
            if (!plan.Items.Any(i => i.Action is PackActions.Create or PackActions.Update))
            {
                items.AddRange(plan.Items.Select(i => PackReportItem.Of(step.Module, i)));
                provided.AddRange(plan.Provides);
                continue;
            }

            (PackResponse? Response, string? Problem) answer;
            try
            {
                answer = await modules.AskAsync(step.Module, new PackOperation(Apply: request with { Provided = [.. provided] }), ct);
            }
            catch (OperationCanceledException)
            {
                await UndoAsync(done, system);
                throw;
            }
            var applied = answer.Response?.Applied;
            if (applied is null || applied.Items.Any(i => i.Blocks))
            {
                var failures = applied?.Items.Where(i => i.Blocks).Select(i => PackReportItem.Of(step.Module, i)).ToList()
                               ?? [Failure(step.Module, texts["Installing failed: {0}", answer.Problem ?? "?"])];
                var left = await UndoAsync(done, system);
                failures.AddRange(left.Select(module => Failure(module,
                    texts["It could not be undone: check what the pack created here."])));
                var rest = report.Items.Where(i => failures.All(f => f.Id != i.Id));
                return report with { CanInstall = false, Items = [.. failures, .. rest] };
            }
            items.AddRange(applied.Items.Select(i => PackReportItem.Of(step.Module, i)));
            provided.AddRange(applied.Provides);
            if (applied.Undo is { } undo) done.Add((step.Module, undo));
        }
        return report with { Installed = true, Items = items };
    }

    /// <summary>Newest first, whatever happened to the caller; the modules that could not undo.</summary>
    private async Task<IReadOnlyList<string>> UndoAsync(List<(string Module, JsonElement Undo)> done, bool system)
    {
        var failed = new List<string>();
        foreach (var (module, undo) in Enumerable.Reverse(done))
        {
            try
            {
                var (response, problem) = await modules.AskAsync(module,
                    new PackOperation(Undo: new PackUndoRequest(undo, system)), CancellationToken.None);
                if (response is { Undone: true }) continue;
                log.LogError("Module {Module} did not undo its part of a configuration pack: {Problem}. Undo token: {Undo}",
                    module, problem, undo.GetRawText());
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                log.LogError(e, "Module {Module} did not undo its part of a configuration pack. Undo token: {Undo}",
                    module, undo.GetRawText());
            }
            failed.Add(module);
        }
        return failed;
    }

    private async Task<(IReadOnlyList<Planned> Steps, PackReport Report)> PlanStepsAsync(ConfigurationPack pack,
        IReadOnlyList<string> replace, bool system, CancellationToken ct)
    {
        var problems = pack.Problems();
        if (problems.Count > 0) throw new ArgumentException(string.Join(" ", problems), nameof(pack));

        var items = new List<PackReportItem>();
        var planned = new List<Planned>();
        var provided = new List<PackResource>();
        var state = new StringBuilder(JsonSerializer.Serialize(pack)).Append('|').AppendJoin(',', replace.Order(StringComparer.Ordinal));

        foreach (var step in Steps(pack))
        {
            var request = new PackPartRequest(step.Content, step.Needed, [.. provided], replace, system);
            var (response, problem) = await modules.AskAsync(step.Module, new PackOperation(Plan: request), ct);
            if (response?.Plan is not { } plan)
            {
                items.Add(Failure(step.Module, texts["The module cannot take part: {0}", problem ?? "?"]));
                continue;
            }
            planned.Add(new(step, plan, request));
            provided.AddRange(plan.Provides);
            items.AddRange(plan.Items.Select(i => PackReportItem.Of(step.Module, i)));
            state.Append('|').Append(step.Module).Append(':').Append(plan.State)
                .AppendJoin(';', plan.Items.Select(i => $"{i.Id}={i.Action}{(i.Blocks ? "!" : "")}"));
        }

        var stamp = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(state.ToString())));
        return (planned, new PackReport(items.All(i => !i.Blocks), false, stamp, items));
    }

    /// <summary>
    /// The pack's parts, each after the modules it requires something from. A required module with no part in the pack is
    /// still asked (with no content), for what the tenant has of it.
    /// </summary>
    private static IReadOnlyList<Step> Steps(ConfigurationPack pack)
    {
        var requires = pack.Parts.SelectMany(p => p.Requires ?? []).ToList();
        var parts = pack.Parts.Select(p => (p.Module, p.Content, Requires: p.Requires ?? [])).ToList();
        parts.InsertRange(0, requires.Select(r => r.Module).Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(m => pack.Parts.All(p => !string.Equals(p.Module, m, StringComparison.OrdinalIgnoreCase)))
            .Select(m => (m, NoContent, (IReadOnlyList<PackResource>)[])));

        return
        [
            .. InOrder(parts, p => p.Module, p => p.Requires.Select(r => r.Module)).Select(p => new Step(p.Module, p.Content,
                [.. requires.Where(r => string.Equals(r.Module, p.Module, StringComparison.OrdinalIgnoreCase)).DistinctBy(r => (r.Type, r.Key))]))
        ];
    }

    /// <summary>Each after what it depends on; in a circle, as listed.</summary>
    private static List<T> InOrder<T>(IReadOnlyList<T> all, Func<T, string> name, Func<T, IEnumerable<string>> dependsOn)
    {
        var byName = all.ToDictionary(name, StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ordered = new List<T>();
        void Visit(T item)
        {
            if (!seen.Add(name(item))) return;
            foreach (var other in dependsOn(item))
                if (byName.TryGetValue(other, out var dependency)) Visit(dependency);
            ordered.Add(item);
        }
        foreach (var item in all) Visit(item);
        return ordered;
    }

    /// <summary>
    /// A pack of the chosen resources. What a part requires from another module is added to that module's selection, until
    /// nothing new is asked for.
    /// </summary>
    public async Task<PackExportResult> ExportAsync(PackExportSpec spec, CancellationToken ct)
    {
        var header = new ConfigurationPack(ConfigurationPack.FormatName, ConfigurationPack.CurrentFormatVersion,
            spec.Id?.Trim() ?? "", spec.Version, spec.Name, [new PackPart("check", NoContent)], spec.Description);
        var problems = header.Problems();
        if (problems.Count > 0) throw new ArgumentException(string.Join(" ", problems), nameof(spec));
        if (spec.Selection is not { Count: > 0 } || spec.Selection.Any(s => s is null || string.IsNullOrWhiteSpace(s.Type) || string.IsNullOrWhiteSpace(s.Key)))
            throw new ArgumentException(texts["Choose what goes into the pack."], nameof(spec));

        var wanted = new Dictionary<string, List<PackResource>>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<string>();
        bool Want(PackResource resource)
        {
            if (!wanted.TryGetValue(resource.Module, out var list)) wanted[resource.Module] = list = [];
            if (list.Any(r => r.Type == resource.Type && r.Key == resource.Key)) return false;
            list.Add(new(resource.Type, resource.Key));
            if (!queue.Contains(resource.Module, StringComparer.OrdinalIgnoreCase)) queue.Enqueue(resource.Module);
            return true;
        }
        foreach (var chosen in spec.Selection) Want(new(chosen.Type, chosen.Key));

        // A module is exported again when something new is asked of it: its selection only grows, so this ends.
        var exported = new Dictionary<string, PackExported>(StringComparer.OrdinalIgnoreCase);
        var failed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        while (queue.TryDequeue(out var module))
        {
            var (response, problem) = await modules.AskAsync(module,
                new PackOperation(Export: new PackExportRequest([.. wanted[module]])), ct);
            if (response?.Exported is not { } part)
            {
                failed[module] = texts["{0} could not export: {1}", module, problem ?? "?"];
                continue;
            }
            exported[module] = part;
            foreach (var required in part.Requires) Want(required);
        }

        var warnings = failed.Values.Concat(exported.Values.SelectMany(e => e.Warnings)).Distinct().ToList();
        var parts = exported.Where(e => e.Value.Content is not null)
            .OrderBy(e => e.Key, StringComparer.Ordinal)
            .Select(e => new PackPart(e.Key, e.Value.Content!.Value,
                e.Value.Requires.Count == 0 ? null : [.. e.Value.Requires.Select(r => new PackResource(r.Type, r.Key)).Distinct()]))
            .ToList();
        // A pack missing a module's whole part would install and then not work: no file rather than that.
        if (parts.Count == 0 || failed.Count > 0) return new(null, warnings);
        parts = InOrder(parts, p => p.Module, p => (p.Requires ?? []).Select(r => r.Module));
        return new(header with { Parts = parts }, warnings);
    }

    private PackReportItem Failure(string module, string detail) =>
        PackReportItem.Of(module, new PackItem(PartType(module), module, PackActions.Conflict, detail, Blocks: true));
}
