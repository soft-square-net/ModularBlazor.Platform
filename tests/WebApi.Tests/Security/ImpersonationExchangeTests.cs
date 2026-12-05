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
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.JsonWebTokens;
using OpenIddict.Abstractions;
using OpenIddict.EntityFrameworkCore.Models;
using OpenIddict.Server.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace soft.square.net.WebApi.Tests.Security;

/// <summary>
/// The identity service's impersonation, end to end on a real OpenIddict server (SQLite, ephemeral keys): tickets from
/// the module's client, the RFC 8693 exchange with the person's own token, and every refusal. The person's own token
/// comes from a password grant this test host adds; the real service has none.
/// </summary>
public sealed class ImpersonationExchangeTests : IAsyncLifetime
{
    private const string ModuleSecret = "impersonation-test-secret";
    private const string Password = "Pa55word!";

    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private WebApplication _app = null!;
    private HttpClient _http = null!;
    private readonly Dictionary<string, string> _ids = [];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _connection.OpenAsync(Ct);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Identity:ImpersonationClient:ClientSecret"] = ModuleSecret,
        });
        var section = builder.Configuration.GetSection("Identity");
        builder.Services.Configure<IdentityServerOptions>(section);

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
                 .AllowPasswordFlow(); // test only: the person's own token
                o.RegisterScopes(Scopes.OpenId, Scopes.Profile, Scopes.Email, Scopes.OfflineAccess, IdentityClaims.ApiScope,
                    IdentityClaims.AdminScope, ImpersonationNames.Scope);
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
        builder.Services.AddMemberSearch();
        builder.Services.AddImpersonation(builder.Configuration);
        builder.Services.AddSingleton(TimeProvider.System);

        _app = builder.Build();
        _app.UseRouting();
        _app.UseAuthentication();
        _app.UseAuthorization();
        _app.MapPost("/connect/token", TokenAsync);
        _app.MapMembershipAdmin();
        _app.MapMemberNames();
        _app.MapMemberSearch();
        _app.MapImpersonation();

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
        var tenant = (string?)request["tenant"];
        string[] amr = (string?)request["mfa"] == "1" ? ["pwd", "mfa"] : ["pwd"];
        var identity = await issuer.CreateIdentityAsync(user, tenant, amr, request.GetScopes(), context.RequestAborted);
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
        // This host's password grant, for the app's own client only.
        var blazor = (await applications.FindByClientIdAsync(options.BlazorClient.ClientId, Ct))!;
        var descriptor = new OpenIddictApplicationDescriptor();
        await applications.PopulateAsync(descriptor, blazor, Ct);
        descriptor.Permissions.Add(Permissions.GrantTypes.Password);
        await applications.UpdateAsync(blazor, descriptor, Ct);

        var roles = sp.GetRequiredService<RoleManager<IdentityRole>>();
        await roles.CreateAsync(new IdentityRole(IdentityClaims.PlatformAdmin));
        var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
        async Task UserAsync(string key, string? platformRole, params (string Tenant, MembershipStatus Status, string Role)[] memberships)
        {
            var user = new ApplicationUser { UserName = $"{key}@test", Email = $"{key}@test", DisplayName = key, EmailConfirmed = true };
            (await users.CreateAsync(user, Password)).Succeeded.ShouldBeTrue();
            if (platformRole is not null) await users.AddToRoleAsync(user, platformRole);
            foreach (var (tenant, status, role) in memberships)
                db.TenantMemberships.Add(new TenantMembership { UserId = user.Id, TenantId = tenant, Status = status, Role = role });
            _ids[key] = user.Id;
        }
        db.Tenants.Add(new TenantSettings { TenantId = "acme", DisplayName = "Acme" });
        db.Tenants.Add(new TenantSettings { TenantId = "secure", DisplayName = "Secure", RequireMfa = true });
        await UserAsync("platform", IdentityClaims.PlatformAdmin);
        await UserAsync("boss", null, ("acme", MembershipStatus.Active, MembershipRoles.Admin), ("secure", MembershipStatus.Active, MembershipRoles.Admin),
            ("globex", MembershipStatus.Active, MembershipRoles.Admin));
        await UserAsync("editor", null, ("acme", MembershipStatus.Active, MembershipRoles.Member), ("secure", MembershipStatus.Active, MembershipRoles.Member));
        await UserAsync("away", null, ("acme", MembershipStatus.Suspended, MembershipRoles.Member));
        await UserAsync("admin2", IdentityClaims.PlatformAdmin, ("acme", MembershipStatus.Active, MembershipRoles.Member));
        await db.SaveChangesAsync(Ct);
    }

    // ------------------------------------------------------------------------------------------------ helpers

    private async Task<JsonElement> PostTokenAsync(Dictionary<string, string> form, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var response = await _http.PostAsync("connect/token", new FormUrlEncodedContent(form), Ct);
        var body = await response.Content.ReadAsStringAsync(Ct);
        response.StatusCode.ShouldBe(expected, body);
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    private async Task<string> OwnTokenAsync(string user, string? tenant, bool mfa = false)
    {
        var form = new Dictionary<string, string>
        {
            ["grant_type"] = GrantTypes.Password, ["client_id"] = "blazor-client", ["username"] = $"{user}@test",
            ["password"] = Password, ["scope"] = "api profile email",
        };
        if (tenant is not null) form["tenant"] = tenant;
        if (mfa) form["mfa"] = "1";
        return (await PostTokenAsync(form)).GetProperty("access_token").GetString()!;
    }

    private async Task<string> ModuleTokenAsync() =>
        (await PostTokenAsync(new Dictionary<string, string>
        {
            ["grant_type"] = GrantTypes.ClientCredentials, ["client_id"] = "webapi-impersonation", ["client_secret"] = ModuleSecret,
            ["scope"] = ImpersonationNames.Scope,
        })).GetProperty("access_token").GetString()!;

    private async Task<HttpResponseMessage> TicketResponseAsync(string tenant, string actor, string target, string session = "s1",
        TimeSpan? lasts = null, string? token = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "api/service/impersonation/tickets")
        {
            Content = JsonContent.Create(new
            {
                tenant, actorUserId = _ids.GetValueOrDefault(actor, actor), targetUserId = _ids.GetValueOrDefault(target, target),
                sessionId = session, sessionExpiresAt = DateTimeOffset.UtcNow + (lasts ?? TimeSpan.FromMinutes(30)),
            }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token ?? await ModuleTokenAsync());
        return await _http.SendAsync(request, Ct);
    }

    private async Task<string> TicketAsync(string tenant, string actor, string target, string session = "s1", TimeSpan? lasts = null)
    {
        using var response = await TicketResponseAsync(tenant, actor, target, session, lasts);
        var body = await response.Content.ReadAsStringAsync(Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        return JsonDocument.Parse(body).RootElement.GetProperty("ticket").GetString()!;
    }

    private Task<JsonElement> ExchangeAsync(string ownToken, string ticket, HttpStatusCode expected = HttpStatusCode.OK, string client = "blazor-client") =>
        PostTokenAsync(new Dictionary<string, string>
        {
            ["grant_type"] = "urn:ietf:params:oauth:grant-type:token-exchange",
            ["client_id"] = client,
            ["subject_token"] = ownToken,
            ["subject_token_type"] = "urn:ietf:params:oauth:token-type:access_token",
            ["requested_token_type"] = "urn:ietf:params:oauth:token-type:access_token",
            ["scope"] = "api",
            [ImpersonationNames.TicketParameter] = ticket,
        }, expected);

    private static JsonWebToken Read(JsonElement response) => new(response.GetProperty("access_token").GetString()!);

    // ------------------------------------------------------------------------------------------------ tests

    [Fact]
    public async Task A_tenant_admin_gets_a_short_token_for_the_member_that_names_them_as_the_actor()
    {
        var own = await OwnTokenAsync("boss", "acme");
        var response = await ExchangeAsync(own, await TicketAsync("acme", "boss", "editor"));

        response.TryGetProperty("refresh_token", out _).ShouldBeFalse();
        var token = Read(response);
        token.Subject.ShouldBe(_ids["editor"]);
        token.GetClaim("tenant").Value.ShouldBe("acme");
        token.GetClaim("name").Value.ShouldBe("editor");
        token.GetClaim(ImpersonationNames.SessionClaim).Value.ShouldBe("s1");
        using var act = JsonDocument.Parse(token.GetClaim(ImpersonationNames.ActorClaim).Value);
        act.RootElement.GetProperty("sub").GetString().ShouldBe(_ids["boss"]);
        act.RootElement.GetProperty("name").GetString().ShouldBe("boss");
        token.Audiences.ShouldBe([IdentityClaims.Audience]);
        (token.ValidTo - token.IssuedAt).ShouldBeLessThanOrEqualTo(TimeSpan.FromMinutes(5).Add(TimeSpan.FromSeconds(1)));
        token.Claims.ShouldNotContain(c => c.Type == "role");
    }

    [Fact]
    public async Task The_token_never_outlives_its_session()
    {
        var response = await ExchangeAsync(await OwnTokenAsync("boss", "acme"), await TicketAsync("acme", "boss", "editor", lasts: TimeSpan.FromMinutes(2)));
        var token = Read(response);
        (token.ValidTo - token.IssuedAt).ShouldBeLessThanOrEqualTo(TimeSpan.FromMinutes(2).Add(TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public async Task A_platform_admin_acts_in_a_tenant_with_a_platform_token()
    {
        var token = Read(await ExchangeAsync(await OwnTokenAsync("platform", null), await TicketAsync("acme", "platform", "editor")));
        token.Subject.ShouldBe(_ids["editor"]);
        token.GetClaim("tenant").Value.ShouldBe("acme");
    }

    [Fact]
    public async Task A_ticket_is_used_once_and_only_by_its_actor()
    {
        var own = await OwnTokenAsync("boss", "acme");
        var ticket = await TicketAsync("acme", "boss", "editor");
        (await ExchangeAsync(await OwnTokenAsync("editor", "acme"), ticket, HttpStatusCode.BadRequest)).GetProperty("error").GetString()
            .ShouldBe(Errors.InvalidGrant); // someone else's token: the ticket is not theirs
        await ExchangeAsync(own, ticket);
        await ExchangeAsync(own, ticket, HttpStatusCode.BadRequest);
        await ExchangeAsync(own, "made-up", HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task An_impersonated_token_is_never_exchanged_again()
    {
        var acting = (await ExchangeAsync(await OwnTokenAsync("boss", "acme"), await TicketAsync("acme", "boss", "editor")))
            .GetProperty("access_token").GetString()!;
        var refused = await ExchangeAsync(acting, await TicketAsync("acme", "boss", "editor", "s2"), HttpStatusCode.BadRequest);
        refused.GetProperty("error_description").GetString()!.ShouldContain("never exchanged again");
    }

    [Fact]
    public async Task The_subject_token_must_be_for_the_tickets_tenant()
    {
        var refused = await ExchangeAsync(await OwnTokenAsync("boss", "globex"), await TicketAsync("acme", "boss", "editor"), HttpStatusCode.BadRequest);
        refused.GetProperty("error").GetString().ShouldBe(Errors.InvalidGrant);
    }

    [Fact]
    public async Task A_tenant_that_requires_mfa_needs_the_actor_to_have_used_it()
    {
        (await ExchangeAsync(await OwnTokenAsync("boss", "secure"), await TicketAsync("secure", "boss", "editor"), HttpStatusCode.BadRequest))
            .GetProperty("error").GetString().ShouldBe(Errors.AccessDenied);
        await ExchangeAsync(await OwnTokenAsync("boss", "secure", mfa: true), await TicketAsync("secure", "boss", "editor"));
    }

    [Theory]
    [InlineData("boss", "admin2", HttpStatusCode.Forbidden)]   // a platform admin is never impersonated
    [InlineData("boss", "away", HttpStatusCode.Forbidden)]     // suspended member
    [InlineData("boss", "boss", HttpStatusCode.BadRequest)]    // oneself
    [InlineData("editor", "boss", HttpStatusCode.OK)]          // a member may be an actor; the module decides who may
    [InlineData("platform", "nobody", HttpStatusCode.NotFound)]
    public async Task Tickets_keep_the_account_rules(string actor, string target, HttpStatusCode expected)
    {
        using var response = await TicketResponseAsync("acme", actor, target);
        response.StatusCode.ShouldBe(expected, await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task A_ticket_is_for_a_session_of_an_hour_at_most_and_an_actor_of_that_tenant()
    {
        using (var tooLong = await TicketResponseAsync("acme", "boss", "editor", lasts: TimeSpan.FromMinutes(90)))
            tooLong.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using (var outsider = await TicketResponseAsync("secure", "platform", "editor"))
            outsider.StatusCode.ShouldBe(HttpStatusCode.OK); // platform admins in any tenant
        using var foreign = await TicketResponseAsync("globex", "editor", "boss");
        foreign.StatusCode.ShouldBe(HttpStatusCode.Forbidden); // editor is no member of globex
    }

    [Fact]
    public async Task Only_the_modules_client_asks_for_tickets()
    {
        using var withUserToken = await TicketResponseAsync("acme", "boss", "editor", token: await OwnTokenAsync("boss", "acme"));
        withUserToken.StatusCode.ShouldBeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized);
        (await PostTokenAsync(new Dictionary<string, string>
        {
            ["grant_type"] = GrantTypes.ClientCredentials, ["client_id"] = "webapi-impersonation", ["client_secret"] = ModuleSecret,
            ["scope"] = $"{ImpersonationNames.Scope} api",
        }, HttpStatusCode.BadRequest)).GetProperty("error").GetString().ShouldBeOneOf(Errors.InvalidScope, Errors.InvalidRequest);
    }

    [Fact]
    public async Task An_impersonated_token_manages_no_members()
    {
        var acting = (await ExchangeAsync(await OwnTokenAsync("boss", "acme"), await TicketAsync("acme", "boss", "editor")))
            .GetProperty("access_token").GetString()!;
        var request = new HttpRequestMessage(HttpMethod.Get, "api/admin/tenants/acme/members");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", acting);
        using var response = await _http.SendAsync(request, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task An_impersonated_token_reads_the_names_its_member_may_read()
    {
        var acting = (await ExchangeAsync(await OwnTokenAsync("boss", "acme"), await TicketAsync("acme", "boss", "editor")))
            .GetProperty("access_token").GetString()!;
        var request = new HttpRequestMessage(HttpMethod.Post, "api/tenants/acme/user-names")
        {
            Content = JsonContent.Create(new { ids = new[] { _ids["boss"], _ids["editor"] } })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", acting);
        using var response = await _http.SendAsync(request, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var names = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        names.RootElement.EnumerateArray().Select(n => n.GetProperty("userId").GetString())
            .ShouldBe([_ids["boss"], _ids["editor"]], ignoreOrder: true);
    }

    [Fact]
    public async Task An_impersonated_token_searches_members_by_name_like_its_member()
    {
        var acting = (await ExchangeAsync(await OwnTokenAsync("boss", "acme"), await TicketAsync("acme", "boss", "editor")))
            .GetProperty("access_token").GetString()!;
        var request = new HttpRequestMessage(HttpMethod.Post, "api/tenants/acme/member-search")
        {
            Content = JsonContent.Create(new { q = "boss", includeEmails = true })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", acting);
        using var response = await _http.SendAsync(request, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var page = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        var item = page.RootElement.GetProperty("items").EnumerateArray().ShouldHaveSingleItem();
        item.GetProperty("userId").GetString().ShouldBe(_ids["boss"]);
        item.GetProperty("email").ValueKind.ShouldBe(JsonValueKind.Null); // names only, as for the member's own token
    }
}
