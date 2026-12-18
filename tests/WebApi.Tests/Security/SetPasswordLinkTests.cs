extern alias identity;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using identity::soft.square.net.WebApi.Identity.Server.Account;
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
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using OpenIddict.EntityFrameworkCore.Models;
using OpenIddict.Server.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;
using SetPasswordModel = identity::soft.square.net.WebApi.Identity.Server.Pages.Account.SetPasswordModel;

namespace soft.square.net.WebApi.Tests.Security;

/// <summary>
/// The identity service's own admin and account routes and Razor pages on a test host (SQLite, ephemeral keys), with
/// the tokens of a password grant the host adds (the real service has none). Seeded: a platform admin and "boss", the
/// tenant admin of acme.
/// </summary>
public abstract class IdentityHostTest : IAsyncLifetime
{
    private const string MembersSecret = "members-test-secret";
    protected const string ImpersonationSecret = "impersonation-test-secret";
    private const string AdminSecret = "admin-test-secret";
    protected const string Password = "Pa55word!";
    protected const string NewPassword = "N3w-Passw0rd!";

    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    protected WebApplication _app = null!;
    protected HttpClient _http = null!;

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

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
            ["Identity:AdminClient:ClientSecret"] = AdminSecret,
            ["Localization:DefaultCulture"] = "en",
        });
        builder.Services.Configure<IdentityServerOptions>(builder.Configuration.GetSection("Identity"));

        builder.Services.AddDbContext<IdentityDb>(db => db.UseSqlite(_connection).UseOpenIddict());
        builder.Services.AddIdentity<ApplicationUser, IdentityRole>(o =>
            {
                o.User.RequireUniqueEmail = true;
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
                 .AllowPasswordFlow(); // test only: the admins' own tokens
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
        builder.Services.AddScoped<PlatformAdmin>();
        builder.Services.AddMembershipAdmin();
        builder.Services.AddServiceAdmin();
        builder.Services.AddImpersonation(builder.Configuration);
        builder.Services.AddAccountSelfService();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddIdentityLocalization(builder.Configuration);
        builder.Services.AddRazorPages().AddApplicationPart(typeof(SetPasswordModel).Assembly);
        ConfigureHost(builder);

        _app = builder.Build();
        _app.UseIdentityLocalization();
        _app.UseRouting();
        _app.UseAuthentication();
        _app.UseAuthorization();
        _app.MapPost("/connect/token", TokenAsync);
        _app.MapMembershipAdmin();
        _app.MapServiceAdmin();
        _app.MapImpersonation();
        _app.MapAccountSelfService();
        _app.MapAvatars();
        _app.MapMemberNames();
        _app.MapRazorPages();

        await SeedAsync();
        await _app.StartAsync(Ct);
        var address = _app.Services.GetRequiredService<IServer>().Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.First();
        _http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = new Uri(address) };
    }

    /// <summary>More services for a derived test (mail).</summary>
    protected virtual void ConfigureHost(WebApplicationBuilder builder) { }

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
        var options = sp.GetRequiredService<IOptions<IdentityServerOptions>>().Value;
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
        db.Tenants.Add(new TenantSettings { TenantId = "globex", DisplayName = "Globex" });
        db.TenantMemberships.Add(new TenantMembership
            { UserId = boss.Id, TenantId = "acme", Status = MembershipStatus.Active, Role = MembershipRoles.Admin, JoinedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(Ct);
    }

    // ------------------------------------------------------------------------------------------------ helpers

    protected sealed record Link(string Url, DateTimeOffset ExpiresAt, bool EmailQueued = false);
    protected sealed record Invited(string UserId, string Status, bool NewAccount, Link? SetPasswordLink, bool EmailQueued = false);

    protected static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    protected async Task<string> OwnTokenAsync(string user, string? tenant, string password = Password)
    {
        var form = new Dictionary<string, string>
        {
            ["grant_type"] = GrantTypes.Password, ["client_id"] = "blazor-client", ["username"] = user.Contains('@') ? user : $"{user}@test",
            ["password"] = password, ["scope"] = "api profile email",
        };
        if (tenant is not null) form["tenant"] = tenant;
        using var response = await _http.PostAsync("connect/token", new FormUrlEncodedContent(form), Ct);
        var text = await response.Content.ReadAsStringAsync(Ct);
        response.IsSuccessStatusCode.ShouldBeTrue(text);
        return JsonDocument.Parse(text).RootElement.GetProperty("access_token").GetString()!;
    }

    protected async Task<string> AdminClientTokenAsync()
    {
        using var response = await _http.PostAsync("connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = GrantTypes.ClientCredentials, ["client_id"] = "webapi-identity-admin", ["client_secret"] = AdminSecret,
            ["scope"] = IdentityClaims.AdminScope,
        }), Ct);
        var text = await response.Content.ReadAsStringAsync(Ct);
        response.IsSuccessStatusCode.ShouldBeTrue(text);
        return JsonDocument.Parse(text).RootElement.GetProperty("access_token").GetString()!;
    }

    protected async Task<(HttpStatusCode Status, T? Body, string Text)> PostAsync<T>(string token, string url, object? body = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await _http.SendAsync(request, Ct);
        var text = await response.Content.ReadAsStringAsync(Ct);
        return (response.StatusCode, response.IsSuccessStatusCode ? JsonSerializer.Deserialize<T>(text, Json) : default, text);
    }

    protected Task<(HttpStatusCode Status, Invited? Body, string Text)> InviteAsync(string token, string tenant, string email) =>
        PostAsync<Invited>(token, $"api/admin/tenants/{tenant}/members", new { email, role = MembershipRoles.Member, displayName = "New Member" });

    protected async Task<string> UserIdAsync(string email)
    {
        await using var scope = _app.Services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByEmailAsync(email))!.Id;
    }

    /// <summary>The page at a link (path and query; the host in the link is the issuer or this host).</summary>
    protected static string PageOf(Link link) => PageOf(link.Url);
    protected static string PageOf(string url) => new Uri(url).PathAndQuery;

    protected async Task<string> GetPageAsync(string pathAndQuery)
    {
        using var response = await _http.GetAsync(pathAndQuery, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.TryGetValues("Referrer-Policy", out var referrer).ShouldBeTrue();
        referrer!.ShouldContain("no-referrer");
        return await response.Content.ReadAsStringAsync(Ct);
    }

    /// <summary>Posts the page's form (its antiforgery token, the link's user and token) with these passwords; the handler keeps the cookies.</summary>
    protected Task<HttpResponseMessage> SubmitAsync(Link link, string password, string confirm) => SubmitAsync(link.Url, password, confirm);

    protected async Task<HttpResponseMessage> SubmitAsync(string url, string password, string confirm)
    {
        var page = PageOf(url);
        using var get = await _http.GetAsync(page, Ct);
        var html = await get.Content.ReadAsStringAsync(Ct);
        string Field(string name) => WebUtility.HtmlDecode(
            Regex.Match(html, $"name=\"{name}\"[^>]*value=\"([^\"]*)\"|value=\"([^\"]*)\"[^>]*name=\"{name}\"") is { Success: true } m
                ? (m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value)
                : throw new ShouldAssertException($"No {name} field in:\n{html}"));
        var form = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = Field("__RequestVerificationToken"),
            ["UserId"] = Field("UserId"), ["Token"] = Field("Token"),
            ["Password"] = password, ["ConfirmPassword"] = confirm,
        };
        if (html.Contains("name=\"Reset\"")) form["Reset"] = Field("Reset");
        var request = new HttpRequestMessage(HttpMethod.Post, page) { Content = new FormUrlEncodedContent(form) };
        return await _http.SendAsync(request, Ct);
    }

}

/// <summary>
/// Set-password links of the identity service: an invitation that creates an account answers with one, an admin can ask
/// for a fresh one (Administration > Members, "New set-password link"), and /Account/SetPassword sets the password once.
/// The host runs the service's own admin routes and Razor pages; tokens for the admins come from a password grant this
/// test host adds (the real service has none).
/// </summary>
public class SetPasswordLinkTests : IdentityHostTest
{
    // ------------------------------------------------------------------------------------------------ tests

    [Fact]
    public async Task An_invitation_that_creates_an_account_answers_with_a_set_password_link()
    {
        var token = await OwnTokenAsync("boss", "acme");

        var (status, invited, text) = await InviteAsync(token, "acme", "new@test");

        status.ShouldBe(HttpStatusCode.Created, text);
        invited!.NewAccount.ShouldBeTrue();
        var link = invited.SetPasswordLink.ShouldNotBeNull();
        link.Url.ShouldContain("/Account/SetPassword?userId=");
        link.Url.ShouldContain("&token=");
        link.ExpiresAt.ShouldBe(DateTimeOffset.UtcNow + IdentityServerOptions.DefaultSetPasswordLinkLifetime, TimeSpan.FromMinutes(1));

        // An account that exists already gets no link: someone may own it.
        var (again, existing, _) = await InviteAsync(token, "acme", "platform@test");
        again.ShouldBe(HttpStatusCode.Created);
        existing!.NewAccount.ShouldBeFalse();
        existing.SetPasswordLink.ShouldBeNull();
    }

    [Fact]
    public async Task The_link_sets_the_password_once_and_signs_the_user_in_to_their_invitations()
    {
        var (_, invited, _) = await InviteAsync(await OwnTokenAsync("boss", "acme"), "acme", "new@test");
        var link = invited!.SetPasswordLink!;

        var page = await GetPageAsync(PageOf(link));
        page.ShouldContain("new@test");
        page.ShouldContain("name=\"Password\"");

        using (var mismatch = await SubmitAsync(link, NewPassword, NewPassword + "x"))
        {
            mismatch.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await mismatch.Content.ReadAsStringAsync(Ct)).ShouldContain("The two passwords are not the same.");
        }
        using (var weak = await SubmitAsync(link, "short", "short"))
            (await weak.Content.ReadAsStringAsync(Ct)).ShouldContain("Use at least 6 characters.");

        using (var done = await SubmitAsync(link, NewPassword, NewPassword))
        {
            done.StatusCode.ShouldBe(HttpStatusCode.Redirect);
            done.Headers.Location!.ToString().ShouldBe("/Account/Invitations");
            done.Headers.GetValues("Set-Cookie").ShouldContain(c => c.StartsWith(".AspNetCore.Identity.Application="));
        }

        // The new password works; the link does not any more.
        (await OwnTokenAsync("new@test", null, NewPassword)).ShouldNotBeNullOrEmpty();
        (await GetPageAsync(PageOf(link))).ShouldContain("This account has a password already.");
    }

    [Fact]
    public async Task A_new_link_replaces_the_earlier_one()
    {
        var token = await OwnTokenAsync("boss", "acme");
        var (_, invited, _) = await InviteAsync(token, "acme", "new@test");
        var first = invited!.SetPasswordLink!;

        var (status, second, text) = await PostAsync<Link>(token, $"api/admin/tenants/acme/members/{invited.UserId}/set-password-link");

        status.ShouldBe(HttpStatusCode.OK, text);
        second!.Url.ShouldNotBe(first.Url);
        (await GetPageAsync(PageOf(first))).ShouldContain("a newer link replaced it");
        (await GetPageAsync(PageOf(second))).ShouldContain("name=\"Password\"");
    }

    [Fact]
    public async Task An_expired_link_is_refused()
    {
        _app.Services.GetRequiredService<IOptions<SetPasswordTokenProviderOptions>>().Value.TokenLifespan = TimeSpan.Zero;
        var (_, invited, _) = await InviteAsync(await OwnTokenAsync("boss", "acme"), "acme", "new@test");
        await Task.Delay(50, Ct);

        var page = await GetPageAsync(PageOf(invited!.SetPasswordLink!));
        page.ShouldContain("This link has expired");
        page.ShouldNotContain("name=\"Password\"");
    }

    [Fact]
    public async Task A_broken_link_shows_a_message_not_the_form()
    {
        (await GetPageAsync("/Account/SetPassword")).ShouldContain("This link is not complete.");
        (await GetPageAsync("/Account/SetPassword?userId=nobody&token=abc")).ShouldContain("This link is not complete.");
    }

    [Fact]
    public async Task The_page_speaks_arabic_right_to_left()
    {
        var (_, invited, _) = await InviteAsync(await OwnTokenAsync("boss", "acme"), "acme", "new@test");

        // Razor writes non-Latin text as character references.
        var page = WebUtility.HtmlDecode(await GetPageAsync(PageOf(invited!.SetPasswordLink!) + "&culture=ar"));

        page.ShouldContain("dir=\"rtl\"");
        page.ShouldContain("تعيين كلمة المرور");
        page.ShouldContain("كلمة المرور الجديدة");
    }

    [Fact]
    public async Task A_tenant_admin_gets_a_link_only_for_a_passwordless_account_of_their_tenant_alone()
    {
        var boss = await OwnTokenAsync("boss", "acme");
        var platform = await OwnTokenAsync("platform", null);
        var (_, invited, _) = await InviteAsync(boss, "acme", "shared@test");
        string Url(string tenant, string userId) => $"api/admin/tenants/{tenant}/members/{userId}/set-password-link";

        // An account with a password: never, not even for a platform admin.
        var bossId = await UserIdAsync("boss@test");
        var (hasPassword, _, text) = await PostAsync<Link>(boss, Url("acme", bossId));
        hasPassword.ShouldBe(HttpStatusCode.Conflict);
        text.ShouldContain("has_password");
        (await PostAsync<Link>(platform, Url("acme", bossId))).Status.ShouldBe(HttpStatusCode.Conflict);

        // Not a member of the tenant: not found.
        (await PostAsync<Link>(boss, Url("acme", await UserIdAsync("platform@test")))).Status.ShouldBe(HttpStatusCode.NotFound);

        // Another tenant invites the same account: whoever sets its password would own both invitations, so only a
        // platform admin may issue its link now.
        (await InviteAsync(platform, "globex", "shared@test")).Status.ShouldBe(HttpStatusCode.Created);
        var (otherTenants, _, conflict) = await PostAsync<Link>(boss, Url("acme", invited!.UserId));
        otherTenants.ShouldBe(HttpStatusCode.Conflict);
        conflict.ShouldContain("other_tenants");
        (await PostAsync<Link>(platform, Url("acme", invited.UserId))).Status.ShouldBe(HttpStatusCode.OK);

        // A tenant admin of acme can not ask in another tenant.
        (await PostAsync<Link>(boss, Url("globex", invited.UserId))).Status.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task The_service_api_answers_with_links_too()
    {
        var service = await AdminClientTokenAsync();

        var (status, invited, text) = await PostAsync<Invited>(service, "api/service/tenants/akhbar/members",
            new { email = "editor@test", role = MembershipRoles.Member, displayName = "Editor" });
        status.ShouldBe(HttpStatusCode.Created, text);
        invited!.SetPasswordLink.ShouldNotBeNull();

        (await PostAsync<Link>(service, $"api/service/tenants/akhbar/members/{invited.UserId}/set-password-link")).Status.ShouldBe(HttpStatusCode.OK);
        (await PostAsync<Link>(service, $"api/service/platform/accounts/{invited.UserId}/set-password-link")).Status.ShouldBe(HttpStatusCode.OK);
        (await PostAsync<Link>(service, $"api/service/platform/accounts/{await UserIdAsync("boss@test")}/set-password-link")).Status
            .ShouldBe(HttpStatusCode.Conflict);
    }
}
