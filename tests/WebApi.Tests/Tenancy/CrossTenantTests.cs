using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modularity;
using soft.square.net.WebApi.Security;
using soft.square.net.WebApi.Tenancy;

namespace soft.square.net.WebApi.Tests.Tenancy;

/// <summary>
/// A token for one known tenant on another known tenant's request, on a real host: tenants acme, beta and closed
/// (suspended). <c>/cross</c> is a runtime-module endpoint marked CrossTenant("archive.deposit"), <c>/plain</c> is not.
/// </summary>
public sealed class CrossTenantTests
{
    private const string Issuer = "cross-tenant-tests";
    private const string ServiceClient = "archiving-service";
    private static readonly byte[] Key = Encoding.UTF8.GetBytes("cross-tenant-tests-signing-key-0123456789-abcdef");

    public sealed record Seen(string? Tenant, string? Caller, bool IsCrossTenant, string[] Permissions, bool HasGrant);

    private sealed class Host(WebApplication app, HttpClient http) : IAsyncDisposable
    {
        public HttpClient Http { get; } = http;

        public async ValueTask DisposeAsync()
        {
            Http.Dispose();
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }

    /// <param name="grants">Entries of <c>Tenancy:CrossTenant:Grants</c> as (caller, server, capability); none by default.</param>
    private static async Task<Host> StartAsync(params (string Caller, string Server, string Capability)[] grants)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var settings = new Dictionary<string, string?>
        {
            ["Tenancy:Tenants:0:Id"] = "acme",
            ["Tenancy:Tenants:1:Id"] = "beta",
            ["Tenancy:Tenants:2:Id"] = "closed",
            ["Tenancy:Tenants:2:Status"] = "Suspended",
            ["Authentication:Schemes:Bearer:ValidIssuer"] = Issuer,
            ["Authentication:Schemes:Bearer:ValidAudiences:0"] = Issuer,
            ["Authentication:Schemes:Bearer:SigningKeys:0:Issuer"] = Issuer,
            ["Authentication:Schemes:Bearer:SigningKeys:0:Value"] = Convert.ToBase64String(Key),
        };
        for (var i = 0; i < grants.Length; i++)
        {
            settings[$"Tenancy:CrossTenant:Grants:{i}:Caller"] = grants[i].Caller;
            settings[$"Tenancy:CrossTenant:Grants:{i}:Server"] = grants[i].Server;
            settings[$"Tenancy:CrossTenant:Grants:{i}:Capability"] = grants[i].Capability;
        }
        builder.Configuration.AddInMemoryCollection(settings);
        builder.AddPlatformTenancy("broker");
        builder.AddPlatformSecurity("broker");

        var app = builder.Build();
        app.UseRouting();
        app.UsePlatformSecurity();
        var module = new RuntimeModuleMetadata("fake", "1.0.0");
        app.MapGet("/cross", Describe).WithMetadata(module).CrossTenant("archive.deposit").AllowAnonymous();
        app.MapGet("/plain", Describe).WithMetadata(module).AllowAnonymous();
        await app.StartAsync();
        await app.Services.GetRequiredService<TenantDirectory>().Ready;

        // The caller holds a grant in its own tenant: it must never count in the other one.
        await app.Services.GetRequiredService<IGrantRepository>().AddAsync(new AccessGrant(Guid.NewGuid(), "beta", "u1", "org.read",
            AccessScope.Tenant, null, null, GrantSources.Standing, DateTimeOffset.UtcNow, null), TestContext.Current.CancellationToken);

        // A module's service client holds a grant in both tenants (the host grants it per tenant): what it holds in one never counts in the other.
        foreach (var tenant in new[] { "acme", "beta" })
            await app.Services.GetRequiredService<IGrantRepository>().AddAsync(new AccessGrant(Guid.NewGuid(), tenant, ServiceClient, "org.read",
                AccessScope.Tenant, null, null, GrantSources.Standing, DateTimeOffset.UtcNow, null), TestContext.Current.CancellationToken);

        var address = app.Services.GetRequiredService<IServer>().Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.First();
        return new Host(app, new HttpClient { BaseAddress = new Uri(address) });
    }

    private static async Task<Seen> Describe(ITenantContext tenant, IAccessScopes access, CancellationToken ct) =>
        new(tenant.TenantId, tenant.CallerTenantId, tenant.IsCrossTenant, [.. await access.PermissionsAsync(ct)], await access.HasPermissionAsync("org.read", ct));

    private static string Token(string userId, string tenant, params string[] roles)
    {
        var claims = new Dictionary<string, object> { [PlatformClaims.Subject] = userId, [PlatformClaims.Tenant] = tenant };
        if (roles.Length > 0) claims[PlatformClaims.Role] = roles;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Issuer,
            Claims = claims,
            Expires = DateTime.UtcNow.AddHours(1),
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(Key), SecurityAlgorithms.HmacSha256)
        });
    }

    /// <summary>A service client's token as the identity service issues it: sub is the client id; the tenant claim only when it is a tenant-bound one.</summary>
    private static string ServiceToken(string? boundTenant)
    {
        var claims = new Dictionary<string, object> { [PlatformClaims.Subject] = ServiceClient };
        if (boundTenant is not null) claims[PlatformClaims.Tenant] = boundTenant;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Issuer,
            Claims = claims,
            Expires = DateTime.UtcNow.AddHours(1),
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(Key), SecurityAlgorithms.HmacSha256)
        });
    }

    private static Task<HttpResponseMessage> GetAsync(Host host, string path, string token, string tenantHeader)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add(TenancyNames.Header, tenantHeader);
        return host.Http.SendAsync(request, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Nothing_is_accepted_by_default_even_on_a_marked_endpoint()
    {
        await using var host = await StartAsync();

        (await GetAsync(host, "/cross", Token("u1", "beta"), "acme")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_grant_lets_the_caller_in_with_no_rights_of_its_own_there()
    {
        await using var host = await StartAsync(("beta", "acme", "archive.deposit"));

        var response = await GetAsync(host, "/cross", Token("u1", "beta", PlatformRoles.Admin), "acme");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var seen = (await response.Content.ReadFromJsonAsync<Seen>(TestContext.Current.CancellationToken))!;

        seen.Tenant.ShouldBe("acme");
        seen.Caller.ShouldBe("beta");
        seen.IsCrossTenant.ShouldBeTrue();
        seen.Permissions.ShouldBeEmpty();   // no platform-role permissions
        seen.HasGrant.ShouldBeFalse();      // and not the grant it holds in beta
    }

    [Fact]
    public async Task An_unmarked_endpoint_refuses_the_caller_even_with_a_grant()
    {
        await using var host = await StartAsync(("beta", "acme", "archive.deposit"), ("*", "*", "plain"));

        (await GetAsync(host, "/plain", Token("u1", "beta"), "acme")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_grant_is_for_one_caller_one_server_and_one_capability()
    {
        await using var host = await StartAsync(("beta", "acme", "archive.deposit"), ("acme", "beta", "archive.read"));

        (await GetAsync(host, "/cross", Token("u1", "acme"), "beta")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);  // wrong capability
        (await GetAsync(host, "/cross", Token("u1", "closed"), "acme")).StatusCode.ShouldBe(HttpStatusCode.Forbidden); // other caller
    }

    [Fact]
    public async Task A_suspended_caller_or_an_unknown_one_is_refused_even_with_a_wildcard_grant()
    {
        await using var host = await StartAsync(("*", "*", "archive.deposit"));

        (await GetAsync(host, "/cross", Token("u1", "closed"), "acme")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await GetAsync(host, "/cross", Token("u1", "elsewhere"), "acme")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_token_for_the_requests_own_tenant_is_not_cross_tenant()
    {
        await using var host = await StartAsync();

        var response = await GetAsync(host, "/cross", Token("u1", "beta"), "beta");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var seen = (await response.Content.ReadFromJsonAsync<Seen>(TestContext.Current.CancellationToken))!;
        seen.Caller.ShouldBeNull();
        seen.IsCrossTenant.ShouldBeFalse();
        seen.HasGrant.ShouldBeTrue();
    }

    [Fact]
    public async Task A_tenant_bound_service_token_is_a_cross_tenant_caller_with_nothing_of_its_own_there()
    {
        await using var host = await StartAsync(("beta", "acme", "archive.deposit"));

        var response = await GetAsync(host, "/cross", ServiceToken("beta"), "acme");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var seen = (await response.Content.ReadFromJsonAsync<Seen>(TestContext.Current.CancellationToken))!;
        seen.Tenant.ShouldBe("acme");
        seen.Caller.ShouldBe("beta");
        seen.IsCrossTenant.ShouldBeTrue();
        seen.Permissions.ShouldBeEmpty();
        seen.HasGrant.ShouldBeFalse();   // the client's grant in acme does not count for a call from beta
    }

    [Fact]
    public async Task A_service_token_bound_to_tenant_A_cannot_act_as_tenant_B()
    {
        // Only beta -> acme is granted. A token bound to beta gets nothing on a call the other way, nor on an unmarked endpoint,
        // nor on a tenant with no grant, nor on a suspended one.
        await using var host = await StartAsync(("beta", "acme", "archive.deposit"));

        (await GetAsync(host, "/cross", ServiceToken("acme"), "beta")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);   // acme -> beta: no grant
        (await GetAsync(host, "/plain", ServiceToken("beta"), "acme")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);   // not a cross-tenant endpoint
        (await GetAsync(host, "/cross", ServiceToken("beta"), "closed")).StatusCode.ShouldBe(HttpStatusCode.Forbidden); // no grant to closed
        (await GetAsync(host, "/cross", ServiceToken("beta"), "elsewhere")).StatusCode.ShouldBe(HttpStatusCode.NotFound); // unknown tenant
    }

    [Fact]
    public async Task A_bound_service_token_is_narrower_than_the_plain_one()
    {
        await using var host = await StartAsync(("beta", "acme", "archive.deposit"));

        // The plain token (no tenant claim) works in any tenant where the client holds grants; it is never a cross-tenant caller.
        var plainInAcme = (await (await GetAsync(host, "/plain", ServiceToken(null), "acme")).Content.ReadFromJsonAsync<Seen>(TestContext.Current.CancellationToken))!;
        (plainInAcme.Tenant, plainInAcme.IsCrossTenant, plainInAcme.HasGrant).ShouldBe(("acme", false, true));

        // A bound one works in its own tenant just the same, and is refused on an ordinary endpoint of every other tenant.
        var boundInBeta = (await (await GetAsync(host, "/plain", ServiceToken("beta"), "beta")).Content.ReadFromJsonAsync<Seen>(TestContext.Current.CancellationToken))!;
        (boundInBeta.Tenant, boundInBeta.IsCrossTenant, boundInBeta.HasGrant).ShouldBe(("beta", false, true));
        (await GetAsync(host, "/plain", ServiceToken("beta"), "acme")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task No_grants_are_configured_by_default()
    {
        (await new ConfiguredCrossTenantGrants(new FixedOptions(new CrossTenantOptions()))
            .AllowsAsync("beta", "acme", "archive.deposit", TestContext.Current.CancellationToken)).ShouldBeFalse();
        new CrossTenantOptions().Grants.ShouldBeEmpty();
    }

    private sealed class FixedOptions(CrossTenantOptions value) : Microsoft.Extensions.Options.IOptionsMonitor<CrossTenantOptions>
    {
        public CrossTenantOptions CurrentValue => value;
        public CrossTenantOptions Get(string? name) => value;
        public IDisposable? OnChange(Action<CrossTenantOptions, string?> listener) => null;
    }
}
