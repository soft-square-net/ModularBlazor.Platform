using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Security;
using soft.square.net.WebApi.Tenancy;

namespace soft.square.net.WebApi.Tests.Security;

/// <summary>
/// Impersonated tokens (claim <c>act</c>) on a real host: the session must be active in the module that owns sessions
/// (a fake here), blocked permissions are never held, and every write is recorded with the actor.
/// </summary>
public sealed class ActingTests : IAsyncLifetime
{
    private const string Issuer = "acting-tests";
    private static readonly byte[] Key = Encoding.UTF8.GetBytes("acting-tests-signing-key-0123456789-abcdefgh");

    private WebApplication _app = null!;
    private HttpClient _http = null!;
    private readonly FakeSessions _sessions = new();

    public sealed record Seen(string? UserId, string? ActorId, bool IsActing, bool OrgRead, bool Grants, bool Secret, bool Impersonate, string[] Permissions);

    public async ValueTask InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Tenancy:Tenants:0:Id"] = "acme",
            ["Tenancy:Tenants:1:Id"] = "globex",
            ["Authentication:Schemes:Bearer:ValidIssuer"] = Issuer,
            ["Authentication:Schemes:Bearer:ValidAudiences:0"] = Issuer,
            ["Authentication:Schemes:Bearer:SigningKeys:0:Issuer"] = Issuer,
            ["Authentication:Schemes:Bearer:SigningKeys:0:Value"] = Convert.ToBase64String(Key),
        });
        builder.AddPlatformTenancy("broker");
        builder.AddPlatformSecurity("broker");
        // A module that declares "news.secret" blocked while acting.
        builder.Services.AddSingleton<IPermissionCatalog>(new FakeCatalog());

        _app = builder.Build();
        _app.UseRouting();
        _app.UsePlatformSecurity();
        _app.MapGet("/me", Describe);
        _app.MapPost("/write", () => Results.NoContent());
        _app.MapPost("/fail", IResult () => throw new InvalidOperationException("boom"));
        _app.MapPost("/grants", () => Results.NoContent()).RequirePermission(PlatformPermissions.GrantsManage);
        _app.MapGet("/org", () => Results.Ok()).RequirePermission("org.read");
        await _app.StartAsync();
        await _app.Services.GetRequiredService<TenantDirectory>().Ready;

        var grants = _app.Services.GetRequiredService<IGrantRepository>();
        foreach (var permission in new[] { "org.read", PlatformPermissions.GrantsManage, "news.secret", "impersonation.use" })
            await grants.AddAsync(new AccessGrant(Guid.NewGuid(), "acme", "editor", permission, AccessScope.Tenant, null, null,
                GrantSources.Standing, DateTimeOffset.UtcNow, null), TestContext.Current.CancellationToken);

        var address = _app.Services.GetRequiredService<IServer>().Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.First();
        _http = new HttpClient { BaseAddress = new Uri(address) };
    }

    public async ValueTask DisposeAsync()
    {
        _http.Dispose();
        await _app.DisposeAsync();
    }

    private void LoadSessionModule()
    {
        var services = new ServiceCollection();
        services.AddScoped<TenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContext>());
        services.AddScoped<ITenantScopeInitializer>(sp => sp.GetRequiredService<TenantContext>());
        services.AddSingleton(_sessions);
        services.AddScoped<IActingSessionSource>(sp => sp.GetRequiredService<FakeSessions>());
        _app.Services.GetRequiredService<ActingSessionSources>().Loaded("impersonation", services.BuildServiceProvider());
    }

    private static async Task<Seen> Describe(IAccessScopes access, CancellationToken ct) =>
        new(access.UserId, access.ActorId, access.IsActing,
            await access.HasPermissionAsync("org.read", ct),
            await access.HasPermissionAsync(PlatformPermissions.GrantsManage, ct),
            await access.HasPermissionAsync("news.secret", ["press:a"], ct),
            await access.HasPermissionAsync(PlatformPermissions.Impersonate, ct),
            [.. await access.PermissionsAsync(ct)]);

    private static string Token(string userId, string? tenant, object? actor = null, string? session = "s1", params string[] roles)
    {
        var claims = new Dictionary<string, object> { [PlatformClaims.Subject] = userId };
        if (tenant is not null) claims[PlatformClaims.Tenant] = tenant;
        if (roles.Length > 0) claims[PlatformClaims.Role] = roles;
        if (actor is not null) claims[ActingClaims.Actor] = actor;
        if (actor is not null && session is not null) claims[ActingClaims.Session] = session;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Issuer,
            Claims = claims,
            Expires = DateTime.UtcNow.AddHours(1),
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(Key), SecurityAlgorithms.HmacSha256)
        });
    }

    private static Dictionary<string, object> Admin => new() { ["sub"] = "admin", ["name"] = "Ahmed" };

    private Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string token)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return _http.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private async Task<Seen> MeAsync(string token)
    {
        using var response = await SendAsync(HttpMethod.Get, "/me", token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await response.Content.ReadFromJsonAsync<Seen>(TestContext.Current.CancellationToken))!;
    }

    [Fact]
    public async Task Without_a_session_module_every_impersonated_token_is_refused()
    {
        using var response = await SendAsync(HttpMethod.Get, "/me", Token("editor", "acme", Admin));
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        response.Headers.WwwAuthenticate.ToString().ShouldContain("invalid_token");
        (await MeAsync(Token("editor", "acme"))).IsActing.ShouldBeFalse(); // an ordinary token is untouched
    }

    [Fact]
    public async Task An_active_session_acts_with_the_targets_rights_minus_the_blocked_ones()
    {
        LoadSessionModule();
        _sessions.Active.Add("s1");

        var acting = await MeAsync(Token("editor", "acme", Admin));
        acting.UserId.ShouldBe("editor");
        acting.ActorId.ShouldBe("admin");
        acting.IsActing.ShouldBeTrue();
        acting.OrgRead.ShouldBeTrue();
        acting.Grants.ShouldBeFalse();   // platform permission held as a grant: blocked
        acting.Secret.ShouldBeFalse();   // declared BlockedWhileActing by its module
        acting.Permissions.ShouldBe(["org.read"]); // impersonation.* is blocked too
        _sessions.Asked.ShouldContain(new ActingSessionQuery("acme", "s1", "admin", "editor"));

        var self = await MeAsync(Token("editor", "acme"));
        self.Grants.ShouldBeTrue();
        self.Secret.ShouldBeTrue();
        self.ActorId.ShouldBeNull();

        (await SendAsync(HttpMethod.Get, "/org", Token("editor", "acme", Admin))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await SendAsync(HttpMethod.Post, "/grants", Token("editor", "acme", Admin))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await SendAsync(HttpMethod.Post, "/grants", Token("editor", "acme"))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task A_platform_admin_acting_holds_no_platform_permission()
    {
        LoadSessionModule();
        _sessions.Active.Add("s1");
        var seen = await MeAsync(Token("editor", "acme", Admin, roles: PlatformRoles.Admin));
        seen.Impersonate.ShouldBeFalse();
        seen.Permissions.ShouldNotContain(PlatformPermissions.ModulesManage);
        (await MeAsync(Token("editor", "acme", roles: PlatformRoles.Admin))).Impersonate.ShouldBeTrue();
    }

    [Fact]
    public async Task Every_write_is_recorded_with_the_actor_and_reads_are_not()
    {
        LoadSessionModule();
        _sessions.Active.Add("s1");
        var token = Token("editor", "acme", Admin);

        (await SendAsync(HttpMethod.Get, "/me", token)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await SendAsync(HttpMethod.Post, "/write", token)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await SendAsync(HttpMethod.Post, "/grants", token)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await SendAsync(HttpMethod.Post, "/fail", token)).StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        (await SendAsync(HttpMethod.Post, "/write", Token("editor", "acme"))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var writes = _sessions.Writes.OrderBy(w => w.At).ToArray();
        writes.Select(w => (w.Path, w.StatusCode)).ShouldBe([("/write", 204), ("/grants", 403), ("/fail", 500)]);
        writes.ShouldAllBe(w => w.ActorId == "admin" && w.TargetUserId == "editor" && w.TenantId == "acme" && w.SessionId == "s1" && w.Method == "POST");
    }

    [Fact]
    public async Task An_ended_or_foreign_or_malformed_session_is_refused()
    {
        LoadSessionModule();
        _sessions.Active.Add("s1");

        (await SendAsync(HttpMethod.Get, "/me", Token("editor", "acme", Admin, session: "s2"))).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await SendAsync(HttpMethod.Get, "/me", Token("editor", "acme", Admin, session: null))).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await SendAsync(HttpMethod.Get, "/me", Token("admin", "acme", Admin))).StatusCode.ShouldBe(HttpStatusCode.Unauthorized); // acting as oneself
        (await SendAsync(HttpMethod.Get, "/me", Token("editor", "acme", "not-an-object"))).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await SendAsync(HttpMethod.Get, "/me", Token("editor", null, Admin))).StatusCode.ShouldBe(HttpStatusCode.Forbidden); // no tenant

        // Ended: refused once the cached answer runs out.
        _sessions.Active.Clear();
        _app.Services.GetRequiredService<ActingSessionSources>().Forget();
        (await SendAsync(HttpMethod.Get, "/me", Token("editor", "acme", Admin))).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        _sessions.Writes.ShouldBeEmpty();
    }

    [Fact]
    public void The_actor_claim_reads_an_object_and_never_mistakes_a_bad_one_for_not_acting()
    {
        ClaimsPrincipal With(string? act) => new(new ClaimsIdentity(act is null ? [] : [new Claim(ActingClaims.Actor, act)], "test"));
        ActingClaims.ActorOf(With(null)).ShouldBeNull();
        ActingClaims.ActorOf(With("""{"sub":"a1","name":"Ahmed"}""")).ShouldBe(new ActingActor("a1", "Ahmed"));
        ActingClaims.ActorOf(With("not json"))!.UserId.ShouldBe("");
        ActingClaims.ActorOf(With("""["a1"]"""))!.UserId.ShouldBe("");
        ActingBlockedPermissions.IsAlwaysBlocked("impersonation.use").ShouldBeTrue();
        ActingBlockedPermissions.IsAlwaysBlocked(PlatformPermissions.Impersonate).ShouldBeTrue();
        ActingBlockedPermissions.IsAlwaysBlocked("content.edit").ShouldBeFalse();
    }

    public sealed class FakeSessions : IActingSessionSource
    {
        public ConcurrentBag<string> Active { get; } = [];
        public ConcurrentBag<ActingSessionQuery> Asked { get; } = [];
        public ConcurrentBag<ActingWrite> Writes { get; } = [];

        public Task<ActingSessionStatus> CheckAsync(ActingSessionQuery query, CancellationToken ct)
        {
            Asked.Add(query);
            return Task.FromResult(Active.Contains(query.SessionId) ? new ActingSessionStatus(true, DateTimeOffset.UtcNow.AddMinutes(30)) : ActingSessionStatus.Inactive);
        }

        public Task RecordWriteAsync(ActingWrite write, CancellationToken ct)
        {
            Writes.Add(write);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeCatalog : IPermissionCatalog
    {
        public Task<IReadOnlyList<ModulePermissionSet>> ListAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ModulePermissionSet>>(
            [
                new("platform", "Platform", PlatformPermissions.All),
                new("news", "News", [new("news.secret") { BlockedWhileActing = true }, new("org.read")]),
            ]);
    }
}
