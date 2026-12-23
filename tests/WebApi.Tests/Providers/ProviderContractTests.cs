using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using soft.square.net.WebApi.Contracts.Cdn;
using soft.square.net.WebApi.Contracts.Files;
using soft.square.net.WebApi.Contracts.Indexing;
using soft.square.net.WebApi.Contracts.Providers;
using soft.square.net.WebApi.Contracts.Publishing;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modularity;
using soft.square.net.WebApi.Providers;
using soft.square.net.WebApi.Tenancy;

namespace soft.square.net.WebApi.Tests.Providers;

/// <summary>The contracts' own rules, the manifest's provider declarations, CDN purges and the indexable flag.</summary>
public sealed class ProviderContractTests
{
    private static readonly TenantInfo Acme = new("acme", "Acme", TenantStatus.Active, [], "", "");

    [Theory]
    [InlineData("seo", true)]
    [InlineData("ai.readability", true)]
    [InlineData("seo.search-console", true)]
    [InlineData("", false)]
    [InlineData("SEO", false)]
    [InlineData("seo.", false)]
    [InlineData("seo/x", false)]
    [InlineData("a..b", false)]
    public void Provider_keys_are_lowercase_words(string key, bool valid) => ProviderContracts.IsValidKey(key).ShouldBe(valid);

    [Fact]
    public void A_manifest_declares_known_contracts_valid_keys_and_each_once()
    {
        ModuleRuntime.ValidateProviders([new(ProviderContracts.PublishCheck, "seo"), new(ProviderContracts.KeywordSuggester, "seo")]);

        Should.Throw<ModuleException>(() => ModuleRuntime.ValidateProviders([new("cdn-purger", "x")])).Message.ShouldContain("Unknown provider contract");
        Should.Throw<ModuleException>(() => ModuleRuntime.ValidateProviders([new(ProviderContracts.TrendSource, "Bad Key")])).Message.ShouldContain("Invalid trend-source key");
        Should.Throw<ModuleException>(() => ModuleRuntime.ValidateProviders(
            [new(ProviderContracts.PublishCheck, "seo"), new(ProviderContracts.PublishCheck, "seo")])).Message.ShouldContain("more than once");
    }

    [Fact]
    public void A_result_passes_unless_a_finding_blocks_and_reads_as_the_seo_example()
    {
        var warning = new PublishFinding("headline-length", PublishCheckLevel.Warning, "The headline has 74 characters.")
        {
            Where = new(Property: "headline")
        };
        var blocks = new PublishFinding("image-alt", PublishCheckLevel.Blocks, "This image has no alternative text.")
        {
            Fix = "Add alternative text in the image block.",
            Where = new("c1", "image")
        };
        new PublishCheckResult([warning]).Passed.ShouldBeTrue();
        PublishCheckResult.Pass.Passed.ShouldBeTrue();

        var json = JsonSerializer.Serialize(new PublishCheckResult([blocks, warning]), ProviderContract.Json);
        using var doc = JsonDocument.Parse(json);
        doc.RootElement.GetProperty("passed").GetBoolean().ShouldBeFalse();
        var first = doc.RootElement.GetProperty("findings")[0];
        first.GetProperty("rule").GetString().ShouldBe("image-alt");
        first.GetProperty("level").GetString().ShouldBe("blocks");
        first.GetProperty("fix").GetString().ShouldBe("Add alternative text in the image block.");
        first.GetProperty("where").GetProperty("content").GetString().ShouldBe("c1");
        doc.RootElement.GetProperty("findings")[1].GetProperty("level").GetString().ShouldBe("warning");

        // "passed" is derived: a body that claims to pass with a blocking finding does not.
        var claimed = JsonSerializer.Deserialize<PublishCheckResult>(
            """{"passed":true,"findings":[{"rule":"x","level":"blocks","message":"m"}]}""", ProviderContract.Json)!;
        claimed.Passed.ShouldBeFalse();
    }

    [Fact]
    public void An_outcome_can_publish_only_when_every_check_answered_and_passed()
    {
        var pass = new ProviderAnswer<PublishCheckResult>("seo", "seo") { Result = PublishCheckResult.Pass };
        var missing = new ProviderAnswer<PublishCheckResult>("legal", "legal") { Problem = "It failed." };

        new PublishCheckOutcome([]).CanPublish.ShouldBeTrue();
        new PublishCheckOutcome([pass]).CanPublish.ShouldBeTrue();
        new PublishCheckOutcome([pass, missing]).CanPublish.ShouldBeFalse();
        new PublishCheckOutcome([pass, missing]).Missing.ShouldBe([missing]);
    }

    [Fact]
    public async Task Without_a_purger_nothing_is_purged()
    {
        var (_, cache) = Cdn();

        (await cache.PurgeAsync(new CdnPurgeRequest(["post-1"]))).ShouldBe(CdnPurgeOutcome.NoCdn);
    }

    [Fact]
    public async Task Every_loaded_purger_purges_each_tag_once_and_a_failure_is_reported()
    {
        var (purgers, cache) = Cdn();
        var cloudflare = new FakePurger();
        purgers.Loaded("content", Module(_ => { })); // registers no purger: not one
        purgers.Loaded("cdn.cloudflare", Module(s => s.AddScoped<ICdnPurger>(_ => cloudflare)));

        (await cache.PurgeAsync(new CdnPurgeRequest(["post-1", "post-1", "section-sport"]) { Hard = true })).ShouldBe(CdnPurgeOutcome.Purged);
        var purge = cloudflare.Purged.ShouldHaveSingleItem();
        purge.Tags.ShouldBe(["post-1", "section-sport"]);
        purge.Hard.ShouldBeTrue();

        purgers.Loaded("cdn.broken", Module(s => s.AddScoped<ICdnPurger>(_ => new FakePurger { Fail = true })));
        (await cache.PurgeAsync(new CdnPurgeRequest(["post-1"]))).ShouldBe(CdnPurgeOutcome.Failed);
    }

    [Fact]
    public async Task A_purge_needs_valid_tags()
    {
        var (_, cache) = Cdn();

        await Should.ThrowAsync<ArgumentException>(() => cache.PurgeAsync(new CdnPurgeRequest([])));
        await Should.ThrowAsync<ArgumentException>(() => cache.PurgeAsync(new CdnPurgeRequest(["post 1"])));
        await Should.ThrowAsync<ArgumentException>(() => cache.PurgeAsync(new CdnPurgeRequest(["a,b"])));
    }

    [Theory]
    [InlineData("Production", null, true)]
    [InlineData("Staging", null, false)]
    [InlineData("Development", null, false)]
    [InlineData("Production", "false", false)]
    [InlineData("Staging", "true", true)]
    public void Only_production_is_indexable_unless_the_setting_says_otherwise(string environment, string? setting, bool indexable)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(setting is null ? [] : [new(IEnvironmentIndexing.SettingKey, setting)])
            .Build();

        new EnvironmentIndexing(configuration, new Environment(environment)).Indexable.ShouldBe(indexable);
    }

    [Fact]
    public async Task Without_an_ingestor_nothing_is_stored()
    {
        var (_, ingest) = Files();

        (await ingest.StoreAsync(Picture())).Outcome.ShouldBe(FileIngestOutcome.NoStorage);
        (await ingest.DeleteAsync("a1")).ShouldBe(FileIngestOutcome.NoStorage);
    }

    [Fact]
    public async Task A_loaded_ingestor_stores_and_deletes_and_its_refusal_is_an_outcome()
    {
        var (ingestors, ingest) = Files();
        var storage = new FakeIngestor();
        ingestors.Loaded("storage", Module(s => s.AddScoped<IFileIngestor>(_ => storage)));

        var stored = await ingest.StoreAsync(Picture());
        stored.Stored.ShouldBeTrue();
        stored.File!.AssetId.ShouldBe("asset-1");
        (await ingest.DeleteAsync("asset-1")).ShouldBe(FileIngestOutcome.Done);
        storage.Deleted.ShouldBe(["asset-1"]);

        storage.Mode = "reject";
        var rejected = await ingest.StoreAsync(Picture());
        rejected.Outcome.ShouldBe(FileIngestOutcome.Rejected);
        rejected.Problem.ShouldBe("Too big.");

        storage.Mode = "fail";
        (await ingest.StoreAsync(Picture())).Outcome.ShouldBe(FileIngestOutcome.Failed);
        (await ingest.DeleteAsync("asset-1")).ShouldBe(FileIngestOutcome.Failed);
    }

    [Fact]
    public async Task A_file_request_must_be_valid()
    {
        var (_, ingest) = Files();

        await Should.ThrowAsync<ArgumentException>(() => ingest.StoreAsync(new("realestate", "a/b.jpg", "image/jpeg", new MemoryStream())));
        await Should.ThrowAsync<ArgumentException>(() => ingest.StoreAsync(new("", "a.jpg", "image/jpeg", new MemoryStream())));
        await Should.ThrowAsync<ArgumentException>(() => ingest.DeleteAsync(" "));
    }

    private static FileIngestRequest Picture() => new("realestate", "a.jpg", "image/jpeg", new MemoryStream([1, 2, 3])) { Folder = "pictures" };

    private static (FileIngestors, IFileIngest) Files()
    {
        var ingestors = new FileIngestors(NullLogger<FileIngestors>.Instance, new ServiceCollection().BuildServiceProvider());
        var context = new TenantContext();
        context.Use(Acme, "test");
        return (ingestors, new FileIngest(ingestors, context));
    }

    private sealed class FakeIngestor : IFileIngestor
    {
        public string Mode { get; set; } = "";
        public List<string> Deleted { get; } = [];

        public Task<StoredFile> StoreAsync(FileIngestRequest request, CancellationToken ct) => Mode switch
        {
            "reject" => throw new FileIngestRejectedException("Too big."),
            "fail" => throw new HttpRequestException("down"),
            _ => Task.FromResult(new StoredFile("asset-1", "/files/asset-1", 3, "abc"))
        };

        public Task DeleteAsync(string assetId, CancellationToken ct)
        {
            if (Mode == "fail") throw new HttpRequestException("down");
            Deleted.Add(assetId);
            return Task.CompletedTask;
        }
    }

    private static (CdnPurgers, ICdnCache) Cdn()
    {
        var purgers = new CdnPurgers(NullLogger<CdnPurgers>.Instance, new ServiceCollection().BuildServiceProvider());
        var context = new TenantContext();
        context.Use(Acme, "test");
        return (purgers, new CdnCache(purgers, context));
    }

    private static IServiceProvider Module(Action<IServiceCollection> register)
    {
        var services = new ServiceCollection();
        services.AddScoped<TenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContext>());
        services.AddScoped<ITenantScopeInitializer>(sp => sp.GetRequiredService<TenantContext>());
        register(services);
        return services.BuildServiceProvider();
    }

    private sealed class FakePurger : ICdnPurger
    {
        public bool Fail { get; init; }
        public List<CdnPurgeRequest> Purged { get; } = [];

        public Task PurgeAsync(CdnPurgeRequest request, CancellationToken ct)
        {
            if (Fail) throw new HttpRequestException("the CDN said no");
            Purged.Add(request);
            return Task.CompletedTask;
        }
    }

    private sealed class Environment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "test";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
