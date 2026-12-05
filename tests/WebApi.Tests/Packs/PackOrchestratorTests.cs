using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using soft.square.net.WebApi.Contracts.Packs;
using soft.square.net.WebApi.Packs;

namespace soft.square.net.WebApi.Tests.Packs;

/// <summary>The orchestrator over fake contributors: order, blocking, all or nothing, and the export's closure.</summary>
public sealed class PackOrchestratorTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly FakeModules _modules = new();

    private PackOrchestrator Orchestrator() => new(_modules, new Echo(), NullLogger<PackOrchestrator>.Instance);

    private static JsonElement Json(params string[] keys) => JsonSerializer.SerializeToElement(new { keys });

    private static ConfigurationPack Pack(params PackPart[] parts) => new(ConfigurationPack.FormatName, 1, "news.article", 1,
        new Dictionary<string, string> { ["ar"] = "خبر", ["en"] = "News article" }, parts);

    private static ConfigurationPack DesignsThenFields() => Pack(
        new PackPart("designs", Json("front"), [new PackResource("fields.field", "post.news")]),
        new PackPart("fields", Json("post.news")));

    [Fact]
    public async Task A_part_is_planned_and_installed_after_what_it_requires()
    {
        _modules.Add("designs", "designs.template");
        _modules.Add("fields", "fields.field");

        var preview = await Orchestrator().PlanAsync(DesignsThenFields(), [], system: false, Ct);

        preview.CanInstall.ShouldBeTrue();
        preview.Installed.ShouldBeFalse();
        preview.Items.Select(i => (i.Module, i.Key, i.Action)).ShouldBe([("fields", "post.news", "create"), ("designs", "front", "create")]);
        _modules["fields"].Planned!.Needed.Select(n => n.Key).ShouldBe(["post.news"]);
        _modules["designs"].Planned!.Provided.Select(p => p.Key).ShouldContain("post.news");

        var report = await Orchestrator().InstallAsync(DesignsThenFields(), [], preview.Stamp, system: false, Ct);

        report.Installed.ShouldBeTrue();
        _modules.Calls.Where(c => c.StartsWith("apply")).ShouldBe(["apply fields", "apply designs"]);
        _modules["fields"].Items.ShouldBe(["post.news"]);

        // Again: everything is there, so nothing is applied.
        _modules.Calls.Clear();
        var again = await Orchestrator().PlanAsync(DesignsThenFields(), [], system: false, Ct);
        again.Items.ShouldAllBe(i => i.Action == PackActions.Skip);
        (await Orchestrator().InstallAsync(DesignsThenFields(), [], again.Stamp, system: false, Ct)).Installed.ShouldBeTrue();
        _modules.Calls.ShouldNotContain(c => c.StartsWith("apply"));
    }

    [Fact]
    public async Task A_stale_preview_installs_nothing()
    {
        _modules.Add("fields", "fields.field");
        var pack = Pack(new PackPart("fields", Json("a")));
        var preview = await Orchestrator().PlanAsync(pack, [], system: false, Ct);
        _modules["fields"].Items.Add("a"); // someone made it meanwhile

        var report = await Orchestrator().InstallAsync(pack, [], preview.Stamp, system: false, Ct);

        report.Stale.ShouldBeTrue();
        report.Installed.ShouldBeFalse();
        _modules.Calls.ShouldNotContain(c => c.StartsWith("apply"));
    }

    [Fact]
    public async Task A_module_that_is_not_there_blocks_the_whole_pack()
    {
        _modules.Add("fields", "fields.field");

        var report = await Orchestrator().InstallAsync(DesignsThenFields(), [], stamp: null, system: false, Ct);

        report.CanInstall.ShouldBeFalse();
        report.Installed.ShouldBeFalse();
        report.Items.Single(i => i.Blocks).Module.ShouldBe("designs");
        _modules.Calls.ShouldNotContain(c => c.StartsWith("apply"));
    }

    [Fact]
    public async Task A_failing_part_undoes_the_ones_before_it()
    {
        _modules.Add("fields", "fields.field");
        _modules.Add("designs", "designs.template").FailApply = "the database is down";

        var report = await Orchestrator().InstallAsync(DesignsThenFields(), [], stamp: null, system: false, Ct);

        report.Installed.ShouldBeFalse();
        report.CanInstall.ShouldBeFalse();
        report.Items.First().Detail!.ShouldContain("the database is down");
        _modules.Calls.ShouldContain("undo fields");
        _modules["fields"].Items.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_required_module_without_a_part_is_asked_for_what_the_tenant_has()
    {
        _modules.Add("designs", "designs.template");
        _modules.Add("fields", "fields.field").Items.Add("post.news");
        var pack = Pack(new PackPart("designs", Json("front"), [new PackResource("fields.field", "post.news")]));

        var preview = await Orchestrator().PlanAsync(pack, [], system: true, Ct);

        preview.CanInstall.ShouldBeTrue();
        _modules["designs"].Planned!.Provided.Select(p => p.Key).ShouldBe(["post.news"]);
        _modules["designs"].Planned!.System.ShouldBeTrue();
    }

    [Fact]
    public async Task An_export_adds_what_the_chosen_items_require()
    {
        _modules.Add("designs", "designs.template", requires: new PackResource("fields.field", "post.news")).Items.Add("front");
        _modules.Add("fields", "fields.field").Items.AddRange(["post.news", "other"]);

        var result = await Orchestrator().ExportAsync(new PackExportSpec("news.article", 2,
            new Dictionary<string, string> { ["ar"] = "خبر", ["en"] = "News" }, [new PackSelection("designs.template", "front")]), Ct);

        var pack = result.Pack.ShouldNotBeNull();
        pack.Version.ShouldBe(2);
        pack.Problems().ShouldBeEmpty();
        pack.Parts.Select(p => p.Module).ShouldBe(["fields", "designs"]);
        pack.Parts[0].Content.GetProperty("keys").EnumerateArray().Select(k => k.GetString()).ShouldBe(["post.news"]);
        pack.Parts[1].Requires!.Select(r => (r.Type, r.Key)).ShouldBe([("fields.field", "post.news")]);
    }

    [Theory]
    [InlineData("News", 1, "ar")]
    [InlineData("news article", 1, "ar")]
    [InlineData("news", 0, "ar")]
    [InlineData("news", 1, "fr")]
    public async Task A_pack_with_a_bad_header_is_refused(string id, int version, string language)
    {
        var pack = new ConfigurationPack(ConfigurationPack.FormatName, 1, id, version,
            new Dictionary<string, string> { [language] = "خبر", ["en"] = "News" }, [new PackPart("fields", Json())]);

        await Should.ThrowAsync<ArgumentException>(() => Orchestrator().PlanAsync(pack, [], system: false, Ct));
    }

    [Fact]
    public void A_call_from_outside_is_never_the_platforms_own()
    {
        var request = new PackPartRequest(Json(), [], [], [], System: true);

        new PackOperation(Apply: request).FromOutside().Apply!.System.ShouldBeFalse();
        new PackOperation(Plan: request).FromOutside().Plan!.System.ShouldBeFalse();
        new PackOperation(Undo: new PackUndoRequest(Json(), true)).FromOutside().Undo!.System.ShouldBeFalse();
        new PackOperation().IsValid().ShouldBeFalse();
        new PackOperation(List: true, Plan: request).IsValid().ShouldBeFalse();
    }

    /// <summary>A contributor that keeps a set of keys: what is not there is created, what is there is skipped.</summary>
    private sealed class FakeModule(string type, PackResource? requires)
    {
        public string Type { get; } = type;
        public List<string> Items { get; } = [];
        public string? FailApply { get; set; }
        public PackPartRequest? Planned { get; set; }

        private static IEnumerable<string> Keys(JsonElement content) =>
            content.TryGetProperty("keys", out var keys) ? keys.EnumerateArray().Select(k => k.GetString()!) : [];

        private List<PackItem> Plan(PackPartRequest r) =>
            [.. Keys(r.Content).Select(k => new PackItem(Type, k, Items.Contains(k) ? PackActions.Skip : PackActions.Create))];

        private List<PackResource> Provides(PackPartRequest r) =>
        [
            .. Keys(r.Content).Concat(r.Needed.Where(n => Items.Contains(n.Key)).Select(n => n.Key)).Distinct()
                .Select(k => new PackResource(Type, k))
        ];

        public (PackResponse?, string?) Run(PackOperation operation)
        {
            if (operation.Plan is { } plan)
            {
                Planned = plan;
                return (new(Plan: new PackPlan(Plan(plan), Provides(plan), string.Join(',', Items))), null);
            }
            if (operation.Apply is { } apply)
            {
                if (FailApply is not null) return (null, FailApply);
                var items = Plan(apply);
                var made = items.Where(i => i.Action == PackActions.Create).Select(i => i.Key).ToArray();
                Items.AddRange(made);
                return (new(Applied: new PackApplied(items, Provides(apply), JsonSerializer.SerializeToElement(made))), null);
            }
            if (operation.Undo is { } undo)
            {
                foreach (var key in undo.Undo.EnumerateArray()) Items.Remove(key.GetString()!);
                return (new(Undone: true), null);
            }
            var chosen = operation.Export!.Selection.Select(s => s.Key).Where(Items.Contains).ToArray();
            return (new(Exported: new PackExported(JsonSerializer.SerializeToElement(new { keys = chosen }),
                requires is null ? [] : [requires], [])), null);
        }
    }

    private sealed class FakeModules : IPackModules
    {
        private readonly Dictionary<string, FakeModule> _modules = [];
        public List<string> Calls { get; } = [];

        public FakeModule this[string id] => _modules[id];

        public FakeModule Add(string id, string type, PackResource? requires = null) => _modules[id] = new FakeModule(type, requires);

        public Task<IReadOnlyList<string>> ListAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<string>>([.. _modules.Keys]);

        public Task<(PackResponse? Response, string? Problem)> AskAsync(string module, PackOperation operation, CancellationToken ct)
        {
            operation.IsValid().ShouldBeTrue();
            var name = operation.Plan is not null ? "plan" : operation.Apply is not null ? "apply" : operation.Undo is not null ? "undo" : "export";
            Calls.Add($"{name} {module}");
            return Task.FromResult<(PackResponse?, string?)>(
                _modules.TryGetValue(module, out var fake) ? fake.Run(operation) : (null, "It is not installed."));
        }
    }

    private sealed class Echo : IStringLocalizer<PackOrchestrator>
    {
        public LocalizedString this[string name] => new(name, name);
        public LocalizedString this[string name, params object[] arguments] => new(name, string.Format(CultureInfo.InvariantCulture, name, arguments));
        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}
