using System.Net;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modularity;
using soft.square.net.WebApi.Security;
using soft.square.net.WebApi.Tenancy;

namespace soft.square.net.WebApi.Tests.Security;

/// <summary>
/// Setup at startup (SEO rollout wave 5a): <c>Access:DevGrants</c> written when the platform starts, and a module's
/// service client granted the rights its manifest declares while the module is active.
/// </summary>
public sealed class StartupGrantsTests : IAsyncDisposable
{
    private static readonly TenantInfo Acme = new("acme", "Acme", TenantStatus.Active, [], "", "");
    private static readonly TenantInfo Globex = new("globex", "Globex", TenantStatus.Active, [], "", "");
    private static readonly TenantInfo Paused = new("paused", "Paused", TenantStatus.Suspended, [], "", "");

    private readonly FakeDirectory _directory = new(Acme, Globex, Paused);
    private readonly FakeCatalog _catalog = new();
    private readonly ServiceProvider _services;

    public StartupGrantsTests()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Access:DevGrants:0:Tenant"] = "acme",
            ["Access:DevGrants:0:Email"] = "Writer@Acme.test",
            ["Access:DevGrants:0:Permissions:0"] = "content.*",
            ["Access:DevGrants:0:Permissions:1"] = "platform.modules.manage", // never a tenant grant
            ["Access:DevGrants:1:Tenant"] = "acme",
            ["Access:DevGrants:1:Email"] = "editor@acme.test",
            ["Access:DevGrants:1:Permissions:0"] = "content.publish",
            ["Access:DevGrants:2:Tenant"] = "paused",
            ["Access:DevGrants:2:Email"] = "writer@acme.test",
            ["Access:DevGrants:2:Permissions:0"] = "content.read",
        }).Build();
        var services = new ServiceCollection().AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton<TimeProvider>(TimeProvider.System);
        services.AddSingleton<IHttpContextAccessor, HttpContextAccessor>();
        services.AddScoped<TenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContext>());
        services.AddScoped<ITenantScopeInitializer>(sp => sp.GetRequiredService<TenantContext>());
        services.AddSingleton<ITenantDirectory>(_directory);
        services.AddSingleton<IGrantRepository, InMemoryGrantRepository>();
        services.AddSingleton<GrantCache>();
        services.AddSingleton<IGrantChangeBus, LocalGrantChangeBus>();
        services.AddScoped<IGrantStore, GrantStore>();
        services.AddSingleton<IPermissionCatalog>(_catalog);
        services.AddSingleton<DevGrants>();
        services.AddSingleton<ServiceClientGrants>();
        _services = services.BuildServiceProvider();
    }

    public ValueTask DisposeAsync() => _services.DisposeAsync();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<IReadOnlyList<AccessGrant>> GrantsAsync(TenantInfo tenant, string? source = null)
    {
        await using var scope = _services.CreateTenantScope(tenant);
        return await scope.ServiceProvider.GetRequiredService<IGrantStore>().ListAsync(source: source, ct: Ct);
    }

    private DevGrantStartup Startup(FakeAccounts accounts) =>
        new(_services.GetRequiredService<DevGrants>(), accounts, _services, _directory, NullLogger<DevGrantStartup>.Instance);

    // ---- Dev grants at startup ----

    [Fact]
    public async Task Dev_grants_are_written_at_startup_for_people_who_never_signed_in()
    {
        var accounts = new FakeAccounts { ["acme/writer@acme.test"] = "u-writer", ["acme/editor@acme.test"] = "u-editor" };

        (await Startup(accounts).RunOnceAsync(Ct)).ShouldBeFalse(); // the suspended tenant is still waited for

        var grants = await GrantsAsync(Acme, DevGrants.Source);
        grants.Select(g => (g.UserId, g.Permission)).OrderBy(g => g).ShouldBe([
            ("u-editor", "content.publish"), ("u-writer", "content.publish"), ("u-writer", "content.read")]);
        grants.ShouldAllBe(g => g.Scope == AccessScope.Tenant);
        (await GrantsAsync(Paused)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_second_start_writes_nothing_twice()
    {
        var accounts = new FakeAccounts { ["acme/writer@acme.test"] = "u-writer", ["acme/editor@acme.test"] = "u-editor" };
        await Startup(accounts).RunOnceAsync(Ct);
        var first = await GrantsAsync(Acme);

        // A restart: a new process (empty caches), the same grant store.
        await new DevGrantStartup(new DevGrants(_services.GetRequiredService<IConfiguration>(), NullLogger<DevGrants>.Instance), accounts,
            _services, _directory, NullLogger<DevGrantStartup>.Instance).RunOnceAsync(Ct);

        (await GrantsAsync(Acme)).Select(g => g.Id).Order().ShouldBe(first.Select(g => g.Id).Order());
    }

    [Fact]
    public async Task People_the_identity_service_cannot_answer_for_yet_are_tried_again()
    {
        var accounts = new FakeAccounts { Down = true };
        var startup = Startup(accounts);

        (await startup.RunOnceAsync(Ct)).ShouldBeFalse();
        (await GrantsAsync(Acme)).ShouldBeEmpty();

        accounts.Down = false;
        accounts["acme/writer@acme.test"] = "u-writer";
        (await startup.RunOnceAsync(Ct)).ShouldBeFalse(); // the editor has no account yet
        (await GrantsAsync(Acme)).Select(g => g.UserId).Distinct().ShouldBe(["u-writer"]);

        accounts["acme/editor@acme.test"] = "u-editor";
        _directory.Remove(Paused.Id);
        (await startup.RunOnceAsync(Ct)).ShouldBeFalse(); // "paused" is not a tenant here at all now: still not there
        (await GrantsAsync(Acme)).Select(g => g.UserId).Distinct().Order().ShouldBe(["u-editor", "u-writer"]);
    }

    [Fact]
    public async Task A_module_loaded_later_adds_its_permissions_to_module_patterns()
    {
        var accounts = new FakeAccounts { ["acme/writer@acme.test"] = "u-writer", ["acme/editor@acme.test"] = "u-editor" };
        var startup = Startup(accounts);
        await startup.RunOnceAsync(Ct);

        _catalog.Add("content.review");
        await startup.RunOnceAsync(Ct);

        (await GrantsAsync(Acme, DevGrants.Source)).Where(g => g.UserId == "u-writer").Select(g => g.Permission).Order()
            .ShouldBe(["content.publish", "content.read", "content.review"]);
        accounts.Asked.Count(a => a == "acme/writer@acme.test").ShouldBe(1); // the id is kept
    }

    [Fact]
    public async Task The_background_service_writes_them_without_any_request()
    {
        var accounts = new FakeAccounts { ["acme/writer@acme.test"] = "u-writer", ["acme/editor@acme.test"] = "u-editor" };
        using var startup = Startup(accounts);

        await startup.StartAsync(Ct);
        for (var i = 0; i < 100 && (await GrantsAsync(Acme)).Count < 3; i++) await Task.Delay(20, Ct);
        await startup.StopAsync(Ct);

        (await GrantsAsync(Acme)).Count.ShouldBe(3);
    }

    [Fact]
    public async Task Without_a_way_to_look_people_up_the_startup_writes_nothing_and_stops()
    {
        var accounts = new FakeAccounts { CanLookUp = false, ["acme/writer@acme.test"] = "u-writer" };
        using var startup = Startup(accounts);

        await startup.StartAsync(Ct);
        await (startup.ExecuteTask ?? Task.CompletedTask).WaitAsync(TimeSpan.FromSeconds(5), Ct);

        accounts.Asked.ShouldBeEmpty();
        (await GrantsAsync(Acme)).ShouldBeEmpty();
        Accounts(new FakeIdentity(), secret: null).CanLookUp.ShouldBeFalse();
        Accounts(new FakeIdentity()).CanLookUp.ShouldBeTrue();
    }

    [Fact]
    public async Task Accounts_are_found_by_their_whole_address_with_the_members_client()
    {
        var identity = new FakeIdentity
        {
            SearchBody = """
                {"items":[{"userId":"u-other","displayName":"Other","email":"other-writer@acme.test"},
                          {"userId":"u-writer","displayName":"Writer","email":" Writer@acme.test "}],"hasMore":false}
                """,
        };
        var accounts = Accounts(identity);

        (await accounts.FindAsync("acme", "writer@acme.test", Ct)).ShouldBe("u-writer");
        (await accounts.FindAsync("acme", "nobody@acme.test", Ct)).ShouldBeNull();

        identity.Calls.Select(c => c.Url).Distinct().ShouldBe([
            "https://login.example/id/connect/token", "https://login.example/id/api/service/tenants/acme/member-search"]);
        identity.Calls[1].Authorization.ShouldBe("Bearer service-token");
        identity.Calls[1].Body.ShouldContain("\"includeEmails\":true");
        identity.Calls[1].Body.ShouldContain("\"q\":\"writer@acme.test\"");
    }

    [Fact]
    public async Task Without_a_members_client_or_an_answer_the_lookup_is_unavailable()
    {
        await Should.ThrowAsync<UserNamesUnavailableException>(() => Accounts(new FakeIdentity(), secret: null).FindAsync("acme", "a@acme.test", Ct));
        await Should.ThrowAsync<UserNamesUnavailableException>(() =>
            Accounts(new FakeIdentity { SearchStatus = HttpStatusCode.BadGateway }).FindAsync("acme", "a@acme.test", Ct));
    }

    private static IdentityServiceDevGrantAccounts Accounts(FakeIdentity identity, string? secret = "s3cret")
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Auth:Authority"] = "https://login.example/id",
            ["Auth:Members:ClientSecret"] = secret,
        }).Build();
        return new IdentityServiceDevGrantAccounts(identity,
            new MembersClientTokens(identity, configuration, TimeProvider.System, NullLogger<MembersClientTokens>.Instance), configuration);
    }

    // ---- Service-client rights on activation ----

    private ServiceClientGrants ServiceClients => _services.GetRequiredService<ServiceClientGrants>();

    private static ModuleServiceClient? Content(string? clientId, params string[] permissions) =>
        ModuleServiceClient.From("content", new ServiceClientRights("Content:Render:ServiceClientId", permissions.Length > 0 ? permissions : ["dynamicfields.read"]),
            key => key == "Content:Render:ServiceClientId" ? clientId : null);

    [Fact]
    public async Task Activation_grants_the_service_client_its_rights_in_the_tenant()
    {
        ServiceClients.Loaded(Content("content-render"), "content");

        await ServiceClients.ApplyAsync("content", Acme, Ct);

        var grant = (await GrantsAsync(Acme)).ShouldHaveSingleItem();
        (grant.UserId, grant.Permission, grant.Scope, grant.Source).ShouldBe(("content-render", "dynamicfields.read", AccessScope.Tenant, "module:content"));
        (await GrantsAsync(Globex)).ShouldBeEmpty(); // each tenant on its own initialization
    }

    [Fact]
    public async Task Applying_again_keeps_the_grant_and_removes_a_second_copy()
    {
        ServiceClients.Loaded(Content("content-render"), "content");
        await ServiceClients.ApplyAsync("content", Acme, Ct);
        (await GrantsAsync(Acme)).ShouldHaveSingleItem();
        await using (var scope = _services.CreateTenantScope(Acme)) // what two replicas at once could leave
            await scope.ServiceProvider.GetRequiredService<IGrantStore>().AddAsync(new NewGrant("content-render", "dynamicfields.read", AccessScope.Tenant),
                GrantSources.Module("content"), Ct);

        await ServiceClients.ApplyAsync("content", Acme, Ct);

        var kept = (await GrantsAsync(Acme)).ShouldHaveSingleItem();
        (kept.UserId, kept.Permission).ShouldBe(("content-render", "dynamicfields.read"));
    }

    [Fact]
    public async Task A_new_client_id_or_permission_list_replaces_the_old_grants_and_leaves_others_alone()
    {
        await using (var scope = _services.CreateTenantScope(Acme))
            await scope.ServiceProvider.GetRequiredService<IGrantStore>().AddAsync(new NewGrant("content-render", "keywords.read", AccessScope.Tenant), ct: Ct);
        ServiceClients.Loaded(Content("content-render"), "content");
        await ServiceClients.ApplyAsync("content", Acme, Ct);

        ServiceClients.Loaded(Content("content-public", "dynamicfields.read", "taxonomies.read"), "content"); // a settings swap
        await ServiceClients.ApplyAsync("content", Acme, Ct);

        (await GrantsAsync(Acme, GrantSources.Module("content"))).Select(g => (g.UserId, g.Permission)).OrderBy(g => g)
            .ShouldBe([("content-public", "dynamicfields.read"), ("content-public", "taxonomies.read")]);
        (await GrantsAsync(Acme, GrantSources.Standing)).ShouldHaveSingleItem().Permission.ShouldBe("keywords.read"); // an admin's grant
    }

    [Fact]
    public async Task Without_a_client_id_nothing_is_granted_and_earlier_grants_go()
    {
        ServiceClients.Loaded(Content("content-render"), "content");
        await ServiceClients.ApplyAsync("content", Acme, Ct);

        ServiceClients.Loaded(Content(null), "content");
        await ServiceClients.ApplyAsync("content", Acme, Ct);
        (await GrantsAsync(Acme)).ShouldBeEmpty();

        ServiceClients.Loaded(null, "content"); // a version that declares no client
        await ServiceClients.ApplyAsync("content", Acme, Ct);
        (await GrantsAsync(Acme)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Deactivation_revokes_the_grants_in_every_tenant()
    {
        ServiceClients.Loaded(Content("content-render"), "content");
        ServiceClients.Loaded(ModuleServiceClient.From("seo", new ServiceClientRights("Seo:ClientId", ["content.read"]), _ => "seo-client"), "seo");
        foreach (var tenant in new[] { Acme, Globex })
        {
            await ServiceClients.ApplyAsync("content", tenant, Ct);
            await ServiceClients.ApplyAsync("seo", tenant, Ct);
        }

        await ServiceClients.RemoveAsync("content", Ct);

        (await GrantsAsync(Acme)).ShouldHaveSingleItem().UserId.ShouldBe("seo-client");
        (await GrantsAsync(Globex)).ShouldHaveSingleItem().UserId.ShouldBe("seo-client");
        await ServiceClients.ApplyAsync("content", Acme, Ct); // not loaded any more: nothing comes back
        (await GrantsAsync(Acme)).ShouldHaveSingleItem().UserId.ShouldBe("seo-client");
    }

    [Theory]
    [InlineData("", "dynamicfields.read")]
    [InlineData("Content:Render:ServiceClientId", "")]
    [InlineData("Content:Render:ServiceClientId", "access.grants.manage")]
    [InlineData("Content:Render:ServiceClientId", "platform.modules.manage")]
    public void A_declaration_the_host_cannot_grant_is_refused_at_install(string setting, string permission)
    {
        Should.Throw<ModuleException>(() => ModuleRuntime.ValidateServiceClient(new ServiceClientRights(setting, [permission])));
        Should.Throw<ModuleException>(() => ModuleRuntime.ValidateServiceClient(new ServiceClientRights("Content:X", [])));
        Should.Throw<ModuleException>(() => ModuleRuntime.ValidateServiceClient(new ServiceClientRights("Content:X", ["a.read"]) { Scope = " " }));
        Should.NotThrow(() => ModuleRuntime.ValidateServiceClient(new ServiceClientRights("Content:X", ["dynamicfields.read"])));
        Should.NotThrow(() => ModuleRuntime.ValidateServiceClient(null));
    }

    // ---- Fakes ----

    private sealed class FakeAccounts : IDevGrantAccounts
    {
        private readonly Dictionary<string, string> _ids = new(StringComparer.OrdinalIgnoreCase);

        public bool Down { get; set; }
        public bool CanLookUp { get; set; } = true;
        public List<string> Asked { get; } = [];

        public string this[string key] { set => _ids[key] = value; }

        public Task<string?> FindAsync(string tenantId, string email, CancellationToken ct)
        {
            Asked.Add($"{tenantId}/{email}");
            if (Down) throw new UserNamesUnavailableException("the identity service did not answer");
            return Task.FromResult(_ids.GetValueOrDefault($"{tenantId}/{email}"));
        }
    }

    private sealed class FakeDirectory(params TenantInfo[] tenants) : ITenantDirectory
    {
        private readonly List<TenantInfo> _tenants = [.. tenants];

        public void Remove(string id) => _tenants.RemoveAll(t => t.Id == id);

        public IReadOnlyCollection<TenantInfo> All => _tenants;
        public TenantInfo? Find(string id) => _tenants.FirstOrDefault(t => t.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        public TenantInfo? FindByHost(string host) => null;
        public Task NotifyChangedAsync(string tenantId, CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakeCatalog : IPermissionCatalog
    {
        private readonly List<PermissionDefinition> _content = [new("content.read"), new("content.publish")];

        public void Add(string permission) => _content.Add(new(permission));

        public Task<IReadOnlyList<ModulePermissionSet>> ListAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ModulePermissionSet>>([
                new("platform", "Platform", PlatformPermissions.All), new("content", "Content", [.. _content])]);
    }

    private sealed class FakeIdentity : HttpMessageHandler, IHttpClientFactory
    {
        public HttpStatusCode SearchStatus { get; set; } = HttpStatusCode.OK;
        public string SearchBody { get; set; } = """{"items":[],"hasMore":false}""";
        public List<(string Url, string? Authorization, string Body)> Calls { get; } = [];

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.ToString();
            Calls.Add((url, request.Headers.Authorization?.ToString(), await request.Content!.ReadAsStringAsync(cancellationToken)));
            return url.EndsWith("/connect/token")
                ? new HttpResponseMessage(HttpStatusCode.OK)
                    { Content = new StringContent("""{"access_token":"service-token","expires_in":600}""", Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(SearchStatus) { Content = new StringContent(SearchBody, Encoding.UTF8, "application/json") };
        }
    }
}
