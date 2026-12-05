using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modularity;
using soft.square.net.WebApi.Modules.Core.Tenancy;
using soft.square.net.WebApi.Security;
using soft.square.net.WebApi.Tenancy;

namespace soft.square.net.WebApi.Tests.Tenancy;

/// <summary>
/// Who reads what describes the deployment: the tenant list, one tenant and <c>/api/pool</c> need a platform permission;
/// <c>/current</c> answers any signed-in caller without the database placement. The two callers with no grant are a
/// service client (a token with no tenant, naming one with X-Tenant) and a signed-in member of a tenant.
/// </summary>
public sealed class PlatformReadTests : IAsyncLifetime
{
    private const string Issuer = "platform-read-tests";
    private static readonly byte[] Key = Encoding.UTF8.GetBytes("platform-read-tests-signing-key-0123456789");

    private WebApplication _app = null!;
    private HttpClient _http = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Tenancy:Tenants:0:Id"] = "acme",
            ["Tenancy:Tenants:0:Hosts:0"] = "acme.test",
            ["Tenancy:Tenants:0:DatabaseServer"] = "tenant-data",
            ["Tenancy:Tenants:0:DatabaseName"] = "tenant-acme",
            ["Tenancy:Tenants:1:Id"] = "globex",
            ["Tenancy:Tenants:1:DatabaseServer"] = "tenant-data",
            ["Tenancy:Tenants:1:DatabaseName"] = "tenant-globex",
            ["Authentication:Schemes:Bearer:ValidIssuer"] = Issuer,
            ["Authentication:Schemes:Bearer:ValidAudiences:0"] = Issuer,
            ["Authentication:Schemes:Bearer:SigningKeys:0:Issuer"] = Issuer,
            ["Authentication:Schemes:Bearer:SigningKeys:0:Value"] = Convert.ToBase64String(Key),
        });
        builder.AddPlatformTenancy("broker");
        builder.AddPlatformSecurity("broker");

        _app = builder.Build();
        _app.UseRouting();
        _app.UsePlatformSecurity();
        new TenancyEndpoints().AddRoutes(_app.MapGroup("/api/tenancy").WithMetadata(new RuntimeModuleMetadata("tenancy", "2.3.0")));
        new PoolEndpoints().AddRoutes(_app);
        await _app.StartAsync(Ct);
        await _app.Services.GetRequiredService<TenantDirectory>().Ready;
        var address = _app.Services.GetRequiredService<IServer>().Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.First();
        _http = new HttpClient { BaseAddress = new Uri(address) };
    }

    public async ValueTask DisposeAsync()
    {
        _http.Dispose();
        await _app.StopAsync();
        await _app.DisposeAsync();
    }

    private static string Token(string userId, string? tenant, params string[] roles)
    {
        var claims = new Dictionary<string, object> { [PlatformClaims.Subject] = userId };
        if (tenant is not null) claims[PlatformClaims.Tenant] = tenant;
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

    private Task<HttpResponseMessage> GetAsync(string path, string? token, string? header = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (header is not null) request.Headers.Add(TenancyNames.Header, header);
        return _http.SendAsync(request, Ct);
    }

    [Theory]
    [InlineData("/api/tenancy/tenants")]
    [InlineData("/api/tenancy/tenants/acme")]
    [InlineData("/api/tenancy/tenants/globex")]
    [InlineData("/api/pool")]
    public async Task What_describes_the_deployment_needs_a_platform_permission(string path)
    {
        (await GetAsync(path, null)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        var client = Token("some-client", null);
        var member = Token("u1", "acme");
        foreach (var (token, header) in new[] { (client, (string?)null), (client, "acme"), (client, "globex"), (member, null), (member, "acme") })
        {
            var refused = await GetAsync(path, token, header);
            refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await refused.Content.ReadAsStringAsync(Ct)).ShouldNotContain("tenant-");
        }

        // A platform administrator, with and without a tenant (the admin pages send the selected one).
        (await GetAsync(path, Token("root", null, PlatformRoles.Admin))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await GetAsync(path, Token("root", null, PlatformRoles.Admin), "globex")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_platform_administrator_of_a_tenant_this_deployment_does_not_know_is_refused()
    {
        (await GetAsync("/api/tenancy/tenants", Token("root", "newsdesk", PlatformRoles.Admin))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData(null)]   // a service client naming the tenant with the header
    [InlineData("acme")] // a member's token for it
    public async Task Without_tenant_management_the_current_tenant_comes_without_its_database(string? claim)
    {
        var current = await ReadCurrentAsync(Token("u1", claim), "acme");

        current.Tenant.Id.ShouldBe("acme");
        current.Tenant.Hosts.ShouldBe(["acme.test"]);
        current.Tenant.Status.ShouldBe(TenantStatus.Active);
        current.Tenant.DatabaseServer.ShouldBeEmpty();
        current.Tenant.DatabaseName.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_tenant_manager_sees_where_the_current_tenant_database_is()
    {
        var current = await ReadCurrentAsync(Token("root", null, PlatformRoles.Admin), "acme");

        current.Tenant.DatabaseServer.ShouldBe("tenant-data");
        current.Tenant.DatabaseName.ShouldBe("tenant-acme");

        // The directory's own record is untouched by what another caller was shown.
        await ReadCurrentAsync(Token("u1", "acme"), "acme");
        _app.Services.GetRequiredService<TenantDirectory>().Find("acme")!.DatabaseName.ShouldBe("tenant-acme");
    }

    private async Task<CurrentTenant> ReadCurrentAsync(string token, string tenant)
    {
        var response = await GetAsync("/api/tenancy/current", token, tenant);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
        return (await response.Content.ReadFromJsonAsync<CurrentTenant>(json, Ct))!;
    }
}
