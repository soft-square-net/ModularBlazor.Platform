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
/// The member search routes end to end on a real OpenIddict server (SQLite, ephemeral keys): email addresses only on the
/// service route and only with the members client's token; a member's own token gets names only, whatever it asks for.
/// The member's own token comes from a password grant this test host adds; the real service has none.
/// </summary>
public sealed class MemberSearchEndpointTests : IAsyncLifetime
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
            .AddDefaultTokenProviders();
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

        var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
        async Task UserAsync(string key, string tenant, MembershipStatus status)
        {
            var user = new ApplicationUser { UserName = $"{key}@acme.test", Email = $"{key}@acme.test", DisplayName = key, EmailConfirmed = true };
            (await users.CreateAsync(user, Password)).Succeeded.ShouldBeTrue();
            db.TenantMemberships.Add(new TenantMembership
                { UserId = user.Id, TenantId = tenant, Status = status, Role = MembershipRoles.Member, JoinedAt = DateTimeOffset.UtcNow });
        }
        db.Tenants.Add(new TenantSettings { TenantId = "acme", DisplayName = "Acme" });
        await UserAsync("mona", "acme", MembershipStatus.Active);
        await UserAsync("omar", "acme", MembershipStatus.Active);
        await UserAsync("outsider", "globex", MembershipStatus.Active);
        await db.SaveChangesAsync(Ct);
    }

    // ------------------------------------------------------------------------------------------------ helpers

    private async Task<string?> TokenOrNullAsync(Dictionary<string, string> form)
    {
        using var response = await _http.PostAsync("connect/token", new FormUrlEncodedContent(form), Ct);
        if (!response.IsSuccessStatusCode) return null;
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).RootElement.GetProperty("access_token").GetString();
    }

    private async Task<string> MemberTokenAsync(string user, string tenant) =>
        (await TokenOrNullAsync(new Dictionary<string, string>
        {
            ["grant_type"] = GrantTypes.Password, ["client_id"] = "blazor-client", ["username"] = $"{user}@acme.test",
            ["password"] = Password, ["scope"] = "api profile email", ["tenant"] = tenant,
        })).ShouldNotBeNull();

    private Task<string?> ClientTokenAsync(string client, string secret, string scope) =>
        TokenOrNullAsync(new Dictionary<string, string>
        {
            ["grant_type"] = GrantTypes.ClientCredentials, ["client_id"] = client, ["client_secret"] = secret, ["scope"] = scope,
        });

    private async Task<(HttpStatusCode Status, JsonElement Body)> SearchAsync(string route, string token, object input)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, route) { Content = JsonContent.Create(input) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await _http.SendAsync(request, Ct);
        var text = await response.Content.ReadAsStringAsync(Ct);
        return (response.StatusCode, text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone());
    }

    private static string?[] Emails(JsonElement page) =>
        page.GetProperty("items").EnumerateArray()
            .Select(i => i.TryGetProperty("email", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null).ToArray();

    // ------------------------------------------------------------------------------------------------ tests

    [Fact]
    public async Task A_member_finds_names_but_never_addresses_even_when_asking_for_them()
    {
        var token = await MemberTokenAsync("mona", "acme");

        var (status, page) = await SearchAsync("api/tenants/acme/member-search", token, new { q = "o", includeEmails = true });

        status.ShouldBe(HttpStatusCode.OK);
        page.GetProperty("items").GetArrayLength().ShouldBe(2);
        Emails(page).ShouldAllBe(e => e == null);
        // An address is not a search term here either.
        (await SearchAsync("api/tenants/acme/member-search", token, new { q = "@acme.test", includeEmails = true })).Body
            .GetProperty("items").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task A_member_of_another_tenant_is_refused()
    {
        var token = await MemberTokenAsync("outsider", "globex");

        (await SearchAsync("api/tenants/acme/member-search", token, new { q = "" })).Status.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task The_members_client_gets_addresses_on_the_service_route()
    {
        var token = (await ClientTokenAsync("webapi-members", MembersSecret, IdentityClaims.MembersScope)).ShouldNotBeNull();

        var (status, page) = await SearchAsync("api/service/tenants/acme/member-search", token, new { q = "@acme.test", includeEmails = true });

        status.ShouldBe(HttpStatusCode.OK);
        Emails(page).ShouldBe(["mona@acme.test", "omar@acme.test"], ignoreOrder: true);
    }

    [Fact]
    public async Task Nobody_else_reaches_the_service_route()
    {
        var member = await MemberTokenAsync("mona", "acme");
        (await SearchAsync("api/service/tenants/acme/member-search", member, new { includeEmails = true })).Status.ShouldBe(HttpStatusCode.Forbidden);

        // Another service client, with its own scope, is not the members client.
        var impersonation = (await ClientTokenAsync("webapi-impersonation", ImpersonationSecret, ImpersonationNames.Scope)).ShouldNotBeNull();
        (await SearchAsync("api/service/tenants/acme/member-search", impersonation, new { includeEmails = true })).Status.ShouldBe(HttpStatusCode.Forbidden);

        // And it cannot ask for the members scope.
        (await ClientTokenAsync("webapi-impersonation", ImpersonationSecret, IdentityClaims.MembersScope)).ShouldBeNull();
        (await ClientTokenAsync("webapi-members", "wrong-secret", IdentityClaims.MembersScope)).ShouldBeNull();
    }
}
