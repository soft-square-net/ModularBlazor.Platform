using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modularity;

namespace soft.square.net.WebApi.Tests.Modularity;

/// <summary>
/// Module elsa's host-only settings: the host's values always win, the settings API does not store anything it would not
/// use, and a host that is not set up is reported in the shared catalog.
/// </summary>
public sealed class ElsaHostSettingsTests : IDisposable
{
    private const string Authority = "Elsa:IdentityAuthority";
    private const string Api = "Elsa:PlatformApiBaseUrl";
    private const string Secret = "Identity:ElsaClient:ClientSecret";

    private readonly string _folder = Directory.CreateTempSubdirectory("elsa-host-settings-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static IConfiguration Host(params (string Key, string? Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.ToDictionary(v => v.Key, v => v.Value)).Build();

    private static IConfiguration CompleteHost() => Host(
        ("ConnectionStrings:elsa", "Host=db;Database=elsa"), (Secret, "host-secret"),
        (Authority, "http://identity:5090/"), (Api, "http://gateway:5080"));

    [Fact]
    public void The_host_wins_over_whatever_the_catalog_holds_even_when_it_has_no_value()
    {
        var module = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            [Authority] = "https://elsewhere.example", ["elsa:platformapibaseurl"] = "https://elsewhere.example", ["Elsa:Schema"] = "elsa"
        };

        ElsaHostSettings.Inject(module, Host((Api, "http://gateway:5080")));

        module[Authority].ShouldBeNull(); // the secret goes nowhere an admin chose
        module[Api].ShouldBe("http://gateway:5080");
        module["Elsa:Schema"].ShouldBe("elsa");
    }

    [Theory]
    [InlineData(Authority)]
    [InlineData(Api)]
    [InlineData("elsa:identityauthority")]
    [InlineData(" Elsa__PlatformApiBaseUrl ")]
    public void Saving_another_address_is_refused_naming_the_host_key(string name)
    {
        var refused = Should.Throw<ModuleException>(() =>
            ElsaHostSettings.Accept(new Dictionary<string, string?> { [name] = "https://elsewhere.example" }, CompleteHost()));

        refused.StatusCode.ShouldBe(400);
        refused.Message.ShouldContain(ElsaHostSettings.Keys.Single(k => k.Equals(name.Trim().Replace("__", ":"), StringComparison.OrdinalIgnoreCase)));
        refused.Message.ShouldContain("environment variable Elsa__");
        refused.Message.ShouldNotContain("elsewhere");
        refused.Message.ShouldNotContain("identity:5090");
    }

    [Fact]
    public void An_address_is_refused_when_the_answering_host_has_none() =>
        Should.Throw<ModuleException>(() => ElsaHostSettings.Accept(
            new Dictionary<string, string?> { [Authority] = "http://identity:5090/", [Api] = "http://gateway:5080" }, Host()))
            .Message.ShouldSatisfyAllConditions(m => m.ShouldContain(Authority), m => m.ShouldContain(Api));

    [Fact]
    public void Repeating_the_hosts_address_or_leaving_it_blank_saves_the_other_settings_without_it()
    {
        var stored = ElsaHostSettings.Accept(new Dictionary<string, string?>
        {
            [Authority] = "http://IDENTITY:5090", // the host's, written differently
            [Api] = "http://gateway:5080/",
            [Secret] = " ",
            ["Elsa:Newsroom:ReviewerRole"] = "editor"
        }, CompleteHost());

        stored.Keys.ShouldBe(["Elsa:Newsroom:ReviewerRole"]);
    }

    [Theory]
    [InlineData(Secret, "host-secret")] // even the right one: the answer must not confirm a guess
    [InlineData(Secret, "another")]
    [InlineData("ConnectionStrings:elsa", "Host=db;Database=elsa")]
    [InlineData("Identity:ElsaClient:ClientId", "elsa-workflows")]
    public void A_secret_or_the_client_is_refused_without_being_compared(string key, string value) =>
        Should.Throw<ModuleException>(() => ElsaHostSettings.Accept(new Dictionary<string, string?> { [key] = value }, CompleteHost()))
            .Message.ShouldNotContain(value == "elsa-workflows" ? "host-secret" : value);

    [Fact]
    public void A_complete_host_has_no_problems() =>
        ElsaHostSettings.Problems("workflow", new Dictionary<string, string?>(), CompleteHost()).ShouldBeEmpty();

    [Theory]
    [InlineData(true)] // the module setting in the catalog
    [InlineData(false)] // the host's override of it
    public void A_database_per_tenant_needs_no_database_of_the_modules_own(bool inCatalog)
    {
        const string Setting = "Elsa:PerTenantDatabases";
        var catalog = new Dictionary<string, string?>();
        var values = new List<(string, string?)> { (Secret, "s"), (Authority, "http://identity:5090/"), (Api, "http://gateway:5080") };
        if (inCatalog) catalog[Setting] = "true";
        else values.Add(("Modules:Settings:elsa:" + Setting, "true"));

        ElsaHostSettings.Problems("workflow", catalog, Host([.. values])).ShouldBeEmpty();

        // Off, which is the default, the database is still required; the host's override wins over the catalog.
        values.Add(("Modules:Settings:elsa:" + Setting, "false"));
        ElsaHostSettings.Problems("workflow", catalog, Host([.. values.Where(v => v.Item2 != "true")]))
            .ShouldHaveSingleItem().Key.ShouldBe("ConnectionStrings:elsa");
    }

    [Fact]
    public void Missing_and_invalid_host_values_are_named_with_their_environment_variables()
    {
        var problems = ElsaHostSettings.Problems("workflow", new Dictionary<string, string?>(),
            Host(("ConnectionStrings:elsa", "Host=db"), (Secret, "s"), (Authority, "  "), (Api, "gateway:5080")));

        problems.Select(p => (p.Key, p.Code)).ShouldBe([(Authority, ModuleSetupProblem.Missing), (Api, ModuleSetupProblem.Invalid)]);
        problems[0].Message.ShouldContain("Elsa__IdentityAuthority");
        problems[1].Message.ShouldContain("Elsa__PlatformApiBaseUrl");
        problems[1].Message.ShouldNotContain("gateway:5080");
    }

    [Fact]
    public void A_saved_address_the_host_does_not_use_is_reported_and_one_that_repeats_it_is_not()
    {
        var saved = new Dictionary<string, string?> { [Authority] = "http://identity:5090/", [Api] = "https://elsewhere.example" };

        var problem = ElsaHostSettings.Problems("workflow", saved, CompleteHost()).ShouldHaveSingleItem();

        problem.Key.ShouldBe(Api);
        problem.Code.ShouldBe(ModuleSetupProblem.IgnoredSetting);
        problem.Message.ShouldNotContain("elsewhere");
    }

    // The other domains' identities and the provider catalog's reader.

    private const string HrId = "Workflows:Domains:hr:ClientId";
    private const string HrSecret = "Workflows:Domains:hr:ClientSecret";
    private const string FinanceId = "Workflows:Domains:finance:ClientId";
    private const string FinanceSecret = "Workflows:Domains:finance:ClientSecret";
    private const string ReaderId = "Workflows:CatalogReader:ClientId";
    private const string ReaderSecret = "Workflows:CatalogReader:ClientSecret";

    private static IConfiguration DomainHost(params (string Key, string? Value)[] values) => Host(
        [("ConnectionStrings:elsa", "Host=db;Database=elsa"), (Secret, "host-secret"),
         (Authority, "http://identity:5090/"), (Api, "http://gateway:5080"), .. values]);

    /// <summary>What module elsa is given under the two host-only sections.</summary>
    private static Dictionary<string, string?> Identities(IConfiguration host, params (string Key, string Value)[] saved)
    {
        var module = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in saved) module[key] = value;
        ElsaHostSettings.Inject(module, host);
        return module.Where(p => p.Key.StartsWith("Workflows", StringComparison.OrdinalIgnoreCase))
            .ToDictionary(p => p.Key, p => p.Value);
    }

    [Fact]
    public void The_module_gets_each_domains_own_pair_and_the_catalog_readers()
    {
        var host = DomainHost((HrId, " workflow-hr "), (HrSecret, "hr-secret"), (FinanceId, "workflow-finance"),
            (FinanceSecret, "finance-secret"), (ReaderId, "workflow-catalog"), (ReaderSecret, "catalog-secret"),
            ("Workflows:CatalogClients:0", "workflow-catalog"), ("Workflows:Domains:hr:Note", "not for the module"));

        Identities(host).ShouldBe(new Dictionary<string, string?>
        {
            [HrId] = "workflow-hr", [HrSecret] = "hr-secret",
            [FinanceId] = "workflow-finance", [FinanceSecret] = "finance-secret",
            [ReaderId] = "workflow-catalog", [ReaderSecret] = "catalog-secret"
        }, ignoreOrder: true);
        ElsaHostSettings.Problems("workflow", new Dictionary<string, string?>(), host).ShouldBeEmpty();
    }

    [Fact]
    public void Nothing_saved_or_overridden_adds_or_replaces_an_identity()
    {
        var given = Identities(DomainHost((HrId, "workflow-hr"), (HrSecret, "hr-secret")),
            ("workflows:domains:HR:clientsecret", "saved"), (FinanceId, "saved"), (FinanceSecret, "saved"),
            (ReaderId, "saved"), (ReaderSecret, "saved"), ("Workflows:Domains:hr:Other", "saved"), ("Workflows:Domains", "saved"));

        given.Count.ShouldBe(2);
        given[HrId].ShouldBe("workflow-hr");
        given[HrSecret].ShouldBe("hr-secret");
    }

    [Theory]
    [InlineData("elsa-workflows")] // the newsroom's client
    [InlineData("ELSA-WORKFLOWS")]
    [InlineData("workflow-finance")] // finance's too: neither gets it
    public void A_client_a_domain_may_not_use_never_reaches_the_module(string client)
    {
        var host = DomainHost((HrId, client), (HrSecret, "hr-secret"), (FinanceId, "workflow-finance"), (FinanceSecret, "finance-secret"));

        var given = Identities(host);

        given.Keys.ShouldNotContain(HrId);
        given.Keys.ShouldNotContain(HrSecret);
        given.Values.ShouldNotContain("hr-secret");
        var problem = ElsaHostSettings.Problems("workflow", new Dictionary<string, string?>(), host).First(p => p.Key == HrId);
        problem.Code.ShouldBe(ModuleSetupProblem.Invalid);
        problem.Message.ShouldContain("Workflows__Domains__hr__ClientId");
        problem.Message.ShouldNotContain("hr-secret");
    }

    [Fact]
    public void The_engines_client_under_another_id_is_the_newsrooms_too()
    {
        var host = DomainHost(("Identity:ElsaClient:ClientId", "engine-2"), (HrId, "engine-2"), (HrSecret, "hr-secret"));

        Identities(host).ShouldBeEmpty();
    }

    [Fact]
    public void The_newsroom_keeps_the_engines_client_and_gets_no_domain_identity()
    {
        var host = DomainHost(("Workflows:Domains:newsroom:ClientId", "elsa-workflows"),
            ("Workflows:Domains:newsroom:ClientSecret", "another-secret"));

        Identities(host).ShouldBeEmpty();
        ElsaHostSettings.Problems("workflow", new Dictionary<string, string?>(), host).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(HrId, "workflow-hr", HrSecret)]
    [InlineData(HrSecret, "hr-secret", HrId)]
    [InlineData(ReaderId, "workflow-catalog", ReaderSecret)]
    [InlineData(ReaderSecret, "catalog-secret", ReaderId)]
    public void Half_a_pair_is_reported_and_not_handed_over(string set, string value, string missing)
    {
        var host = DomainHost((set, value));

        Identities(host).ShouldBeEmpty();
        var problem = ElsaHostSettings.Problems("workflow", new Dictionary<string, string?>(), host).ShouldHaveSingleItem();
        problem.Key.ShouldBe(missing);
        problem.Code.ShouldBe(ModuleSetupProblem.Missing);
        problem.Message.ShouldContain(missing.Replace(":", "__"));
        problem.Message.ShouldNotContain(value);
    }

    [Theory]
    [InlineData(HrSecret)]
    [InlineData(HrId)]
    [InlineData(" Workflows__Domains__hr__ClientSecret ")]
    [InlineData("workflows:domains:finance:anything")]
    [InlineData(ReaderSecret)]
    [InlineData(ReaderId)]
    public void An_identity_cannot_be_saved_as_a_module_setting(string name)
    {
        // The host's own value is refused like any other: the answer must not confirm a guess.
        var host = DomainHost((HrId, "workflow-hr"), (HrSecret, "hr-secret"));
        foreach (var value in (string[])["hr-secret", "workflow-hr", "typed-by-an-admin"])
        {
            var refused = Should.Throw<ModuleException>(() =>
                ElsaHostSettings.Accept(new Dictionary<string, string?> { [name] = value }, host));
            refused.StatusCode.ShouldBe(400);
            refused.Message.ShouldContain(name.Trim().Replace("__", ":"), Case.Insensitive);
            refused.Message.ShouldNotContain("typed-by-an-admin");
            refused.Message.ShouldNotContain("hr-secret");
        }

        ElsaHostSettings.Accept(new Dictionary<string, string?> { [name] = " " }, host).ShouldBeEmpty();

        var problem = ElsaHostSettings.Problems("workflow", new Dictionary<string, string?> { [name] = "typed-by-an-admin" }, host)
            .ShouldHaveSingleItem();
        problem.Code.ShouldBe(ModuleSetupProblem.IgnoredSetting);
        problem.Message.ShouldNotContain("typed-by-an-admin");
    }

    // The runtime: what reaches modules.json. The package files are absent on purpose, so nothing is loaded; the setup
    // report does not depend on the module loading.

    [Fact]
    public async Task A_pool_that_runs_elsa_reports_to_the_catalog_which_a_pool_that_does_not_shows()
    {
        WriteCatalog(ModuleState.Active, new() { [Authority] = "https://elsewhere.example" });
        var core = Runtime("core", Host(), excluded: ["elsa"]);
        var workflow = Runtime("workflow", Host());

        await workflow.SyncAsync(TestContext.Current.CancellationToken);
        await core.SyncAsync(TestContext.Current.CancellationToken);

        var seen = (await core.ListAsync(TestContext.Current.CancellationToken)).Single().Module.SetupProblems;
        seen.ShouldAllBe(p => p.Pool == "workflow");
        seen.Where(p => p.Code == ModuleSetupProblem.Missing).Select(p => p.Key)
            .ShouldBe(["ConnectionStrings:elsa", Secret, Authority, Api]);
        seen.ShouldContain(p => p.Code == ModuleSetupProblem.IgnoredSetting && p.Key == Authority);

        // The host is fixed and restarted, and the saved line removed: the report goes.
        WriteSettings(new());
        var restarted = Runtime("workflow", CompleteHost());
        await restarted.SyncAsync(TestContext.Current.CancellationToken);
        (await core.ListAsync(TestContext.Current.CancellationToken)).Single().Module.SetupProblems.ShouldBeEmpty();
    }

    [Fact]
    public async Task Deactivating_the_module_clears_its_report()
    {
        WriteCatalog(ModuleState.Active, new());
        var workflow = Runtime("workflow", Host());
        await workflow.SyncAsync(TestContext.Current.CancellationToken);

        var status = await workflow.DeactivateAsync("elsa", TestContext.Current.CancellationToken);

        status.Module.SetupProblems.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_refused_save_changes_nothing_in_the_catalog()
    {
        WriteCatalog(ModuleState.Installed, new() { ["Elsa:Schema"] = "elsa" });
        var core = Runtime("core", Host(), excluded: ["elsa"]);
        var before = File.ReadAllText(Catalog);

        await Should.ThrowAsync<ModuleException>(() => core.UpdateSettingsAsync("elsa",
            new() { ["Elsa:Schema"] = "other", [Authority] = "https://elsewhere.example" }, TestContext.Current.CancellationToken));

        File.ReadAllText(Catalog).ShouldBe(before);
    }

    [Fact]
    public async Task Another_module_may_save_the_same_names()
    {
        WriteCatalog(ModuleState.Installed, new(), id: "greeting");
        var core = Runtime("core", Host(), excluded: ["greeting"]);

        var record = await core.UpdateSettingsAsync("greeting",
            new() { [Authority] = "https://elsewhere.example" }, TestContext.Current.CancellationToken);

        record.Settings.ShouldContainKey(Authority);
        record.SetupProblems.ShouldBeEmpty();
    }

    private string Catalog => Path.Combine(_folder, "modules.json");

    private void WriteCatalog(ModuleState state, Dictionary<string, string?> settings, string id = "elsa") =>
        new ModuleRegistryStore(Catalog).Save(
        [
            new ModuleRecord
            {
                Id = id, Name = id, Version = "1.0.0", RoutePrefix = id, EntryAssembly = "absent.dll",
                Settings = settings, DesiredState = state, InstalledAt = DateTimeOffset.UnixEpoch
            }
        ]);

    private void WriteSettings(Dictionary<string, string?> settings)
    {
        var store = new ModuleRegistryStore(Catalog);
        var records = store.Load().ToList();
        records.Single().Settings = settings;
        store.Save(records);
    }

    private ModuleRuntime Runtime(string pool, IConfiguration host, string[]? excluded = null)
    {
        var services = new ServiceCollection().AddSingleton(host);
        return new ModuleRuntime(
            Options.Create(new ModuleRuntimeOptions { Path = _folder, Pool = pool, Excluded = excluded ?? [] }),
            new TestEnvironment(_folder), new ModuleEndpointDataSource(), new HostServices(services), services.BuildServiceProvider(),
            new NullModuleStateBus(), NullLogger<ModuleRuntime>.Instance);
    }

    private sealed class TestEnvironment(string root) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;
        public string ApplicationName { get; set; } = "tests";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
