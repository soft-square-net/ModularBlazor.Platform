extern alias identity;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using identity::soft.square.net.WebApi.Identity.Server.Admin;
using identity::soft.square.net.WebApi.Identity.Server.Auth;
using identity::soft.square.net.WebApi.Identity.Server.Data;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OpenIddict.Abstractions;
using OpenIddict.EntityFrameworkCore.Models;
using OpenIddict.Server.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace soft.square.net.WebApi.Tests.Security;

/// <summary>
/// Inviting members on the membership admin API (Administration > Members) into a tenant the identity service has not
/// heard of yet: one created on a WebApi (the Tenants page, an Organization tenant seed) after the identity service
/// started. A platform admin vouches for it, so its first invitation adds the tenant; a tenant admin, who only ever
/// administers a tenant the service knows, is still refused one it does not. Tokens come from a password grant this
/// test host adds; the real service has none.
/// </summary>
public sealed class MembershipInviteTests : IAsyncLifetime
{
    private const string MembersSecret = "members-test-secret";
    private const string ImpersonationSecret = "impersonation-test-secret";
    private const string Password = "Pa55word!";

    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private WebApplication _app = null!;
    private HttpClient _http = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _connection.OpenAsync(Ct);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Identity:MembersClient:ClientSecret"] = MembersSecret,
            ["Identity:ImpersonationClient:ClientSecret"] = ImpersonationSecret,
        });
        builder.Services.Configure<IdentityServerOptions>(builder.Configuration.GetSection("Identity"));

        builder.Services.AddDbContext<IdentityDb>(db => db.UseSqlite(_connection).UseOpenIddict());
        builder.Services.AddIdentity<ApplicationUser, IdentityRole>(o =>
            {
                o.ClaimsIdentity.UserNameClaimType = Claims.Name;
                o.ClaimsIdentity.UserIdClaimType = Claims.Subject;
                o.ClaimsIdentity.RoleClaimType = Claims.Role;
                o.ClaimsIdentity.EmailClaimType = Claims.Email;
            })
            .AddEntityFrameworkStores<IdentityDb>()
            .AddDefaultTokenProviders()
            .AddSetPasswordLinks();
        builder.Services.AddOpenIddict()
            .AddCore(o =>
            {
                o.UseEntityFrameworkCore().UseDbContext<IdentityDb>();
                o.ReplaceApplicationManager<OpenIddictEntityFrameworkCoreApplication, RotatingApplicationManager>();
            })
            .AddServer(o =>
            {
                o.SetTokenEndpointUris("connect/token");
                o.AllowClientCredentialsFlow().AllowRefreshTokenFlow().AllowTokenExchangeFlow()
                 .AllowPasswordFlow(); // test only: the member's own token
                o.RegisterScopes(Scopes.OpenId, Scopes.Profile, Scopes.Email, Scopes.OfflineAccess, IdentityClaims.ApiScope,
                    IdentityClaims.AdminScope, ImpersonationNames.Scope, IdentityClaims.MembersScope);
                o.AddEphemeralEncryptionKey().AddEphemeralSigningKey().DisableAccessTokenEncryption();
                o.UseAspNetCore().EnableTokenEndpointPassthrough().DisableTransportSecurityRequirement();
            })
            .AddValidation(o =>
            {
                o.UseLocalServer();
                o.UseAspNetCore();
                o.AddAudiences(IdentityClaims.Audience, IdentityClaims.IdentityAudience);
            });
        builder.Services.AddScoped<TokenIssuer>();
        builder.Services.AddScoped<TenantAuthorizations>();
        builder.Services.AddScoped<SessionEnds>();
        builder.Services.AddMembershipAdmin();
        builder.Services.AddImpersonation(builder.Configuration);
        builder.Services.AddMemberSearch();
        builder.Services.AddSingleton(TimeProvider.System);

        _app = builder.Build();
        _app.UseRouting();
        _app.UseAuthentication();
        _app.UseAuthorization();
        _app.MapPost("/connect/token", TokenAsync);
        _app.MapMembershipAdmin();
        _app.MapImpersonation();
        _app.MapMemberSearch();

        await SeedAsync();
        await _app.StartAsync(Ct);
        var address = _app.Services.GetRequiredService<IServer>().Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.First();
        _http = new HttpClient { BaseAddress = new Uri(address) };
    }

    public async ValueTask DisposeAsync()
    {
        _http.Dispose();
        await _app.DisposeAsync();
        await _connection.DisposeAsync();
    }

    /// <summary>The service's own token endpoint, plus a password grant for this test.</summary>
    private static async Task<IResult> TokenAsync(HttpContext context, UserManager<ApplicationUser> users, TokenIssuer issuer,
        IOpenIddictApplicationManager applications)
    {
        var request = context.GetOpenIddictServerRequest()!;
        if (!request.IsPasswordGrantType()) return await ConnectEndpoints.TokenAsync(context, users, issuer, applications);
        var user = await users.FindByEmailAsync(request.Username!);
        if (user is null || !await users.CheckPasswordAsync(user, request.Password!))
            return Results.Forbid(authenticationSchemes: [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
        var identity = await issuer.CreateIdentityAsync(user, (string?)request["tenant"], ["pwd"], request.GetScopes(), context.RequestAborted);
        return Results.SignIn(new ClaimsPrincipal(identity), authenticationScheme: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    private async Task SeedAsync()
    {
        await using var scope = _app.Services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<IdentityDb>();
        await db.Database.EnsureCreatedAsync(Ct);
        await IdentitySeeder.EnsureScopesAsync(sp.GetRequiredService<IOpenIddictScopeManager>(), Ct);
        var options = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<IdentityServerOptions>>().Value;
        var applications = sp.GetRequiredService<IOpenIddictApplicationManager>();
        await IdentitySeeder.EnsureClientsAsync(applications, options, NullLogger.Instance, Ct);
        var blazor = (await applications.FindByClientIdAsync(options.BlazorClient.ClientId, Ct))!;
        var descriptor = new OpenIddictApplicationDescriptor();
        await applications.PopulateAsync(descriptor, blazor, Ct);
        descriptor.Permissions.Add(Permissions.GrantTypes.Password);
        await applications.UpdateAsync(blazor, descriptor, Ct);

        await sp.GetRequiredService<RoleManager<IdentityRole>>().CreateAsync(new IdentityRole(IdentityClaims.PlatformAdmin));
        var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
        var platform = new ApplicationUser { UserName = "platform@test", Email = "platform@test", DisplayName = "Platform", EmailConfirmed = true };
        (await users.CreateAsync(platform, Password)).Succeeded.ShouldBeTrue();
        await users.AddToRoleAsync(platform, IdentityClaims.PlatformAdmin);
        var boss = new ApplicationUser { UserName = "boss@test", Email = "boss@test", DisplayName = "Boss", EmailConfirmed = true };
        (await users.CreateAsync(boss, Password)).Succeeded.ShouldBeTrue();
        db.Tenants.Add(new TenantSettings { TenantId = "acme", DisplayName = "Acme" });
        db.TenantMemberships.Add(new TenantMembership
            { UserId = boss.Id, TenantId = "acme", Status = MembershipStatus.Active, Role = MembershipRoles.Admin, JoinedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(Ct);
    }

    // ------------------------------------------------------------------------------------------------ helpers

    private async Task<string> OwnTokenAsync(string user, string? tenant)
    {
        var form = new Dictionary<string, string>
        {
            ["grant_type"] = GrantTypes.Password, ["client_id"] = "blazor-client", ["username"] = $"{user}@test",
            ["password"] = Password, ["scope"] = "api profile email",
        };
        if (tenant is not null) form["tenant"] = tenant;
        using var response = await _http.PostAsync("connect/token", new FormUrlEncodedContent(form), Ct);
        var text = await response.Content.ReadAsStringAsync(Ct);
        response.IsSuccessStatusCode.ShouldBeTrue(text);
        return JsonDocument.Parse(text).RootElement.GetProperty("access_token").GetString()!;
    }

    private async Task<HttpStatusCode> InviteAsync(string token, string tenant, string email)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"api/admin/tenants/{tenant}/members")
        {
            Content = JsonContent.Create(new { email, role = MembershipRoles.Member, displayName = "New Member" })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await _http.SendAsync(request, Ct);
        return response.StatusCode;
    }

    private async Task<bool> KnownAsync(string tenant)
    {
        await using var scope = _app.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IdentityDb>().Tenants.AnyAsync(t => t.TenantId == tenant, Ct);
    }

    // ------------------------------------------------------------------------------------------------ tests

    [Fact]
    public async Task A_platform_admin_invites_the_first_member_of_a_tenant_the_service_has_not_heard_of()
    {
        var token = await OwnTokenAsync("platform", null);

        (await InviteAsync(token, "akhbar", "first@test")).ShouldBe(HttpStatusCode.Created);

        (await KnownAsync("akhbar")).ShouldBeTrue();
        // The tenant is known now: the next invitation is an ordinary one.
        (await InviteAsync(token, "akhbar", "second@test")).ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task A_tenant_admin_cannot_invite_into_an_unknown_tenant()
    {
        // A tenant admin's token is for their own tenant; one for another tenant is refused before the tenant is looked up.
        var token = await OwnTokenAsync("boss", "acme");

        (await InviteAsync(token, "acme", "member@test")).ShouldBe(HttpStatusCode.Created);
        (await InviteAsync(token, "akhbar", "member@test")).ShouldBe(HttpStatusCode.Forbidden);
        (await KnownAsync("akhbar")).ShouldBeFalse();
    }
}
