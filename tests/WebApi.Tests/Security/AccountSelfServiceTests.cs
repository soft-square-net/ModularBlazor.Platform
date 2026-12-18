extern alias identity;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using identity::soft.square.net.WebApi.Identity.Server.Auth;
using identity::soft.square.net.WebApi.Identity.Server.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace soft.square.net.WebApi.Tests.Security;

/// <summary>
/// The self-service account API (<c>/api/account/me</c>), the tenant admin's member edits and name switch, and
/// /Account/ChangePassword. "mona" is a member of acme and globex.
/// </summary>
public sealed class AccountSelfServiceTests : IdentityHostTest
{
    private const string Me = "api/account/me";
    private const string Acme = "api/account/me/tenants/acme";

    protected override void ConfigureHost(WebApplicationBuilder builder) =>
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Identity:BlazorClient:RedirectUris:0"] = "http://localhost:5070/authentication/login-callback",
        });

    private async Task<string> AddMonaAsync()
    {
        await using var scope = _app.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDb>();
        var mona = new ApplicationUser { UserName = "mona@test", Email = "mona@test", DisplayName = "Mona", EmailConfirmed = true };
        (await users.CreateAsync(mona, Password)).Succeeded.ShouldBeTrue();
        foreach (var tenant in new[] { "acme", "globex" })
            db.TenantMemberships.Add(new TenantMembership
                { UserId = mona.Id, TenantId = tenant, Status = MembershipStatus.Active, Role = MembershipRoles.Member, JoinedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(Ct);
        return mona.Id;
    }

    private async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(HttpMethod method, string token, string url, object? body = null)
    {
        using var request = new HttpRequestMessage(method, url) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await _http.SendAsync(request, Ct);
        var text = await response.Content.ReadAsStringAsync(Ct);
        return (response.StatusCode, text.StartsWith('{') || text.StartsWith('[') ? JsonDocument.Parse(text).RootElement.Clone() : default);
    }

    private static string? Text(JsonElement body, string name) =>
        body.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private async Task<JsonElement> MemberRowAsync(string adminToken, string userId)
    {
        var (status, list) = await SendAsync(HttpMethod.Get, adminToken, "api/admin/tenants/acme/members");
        status.ShouldBe(HttpStatusCode.OK);
        return list.EnumerateArray().Single(m => Text(m, "userId") == userId);
    }

    [Fact]
    public async Task A_user_reads_and_changes_their_own_account_and_no_one_elses()
    {
        var id = await AddMonaAsync();
        var token = await OwnTokenAsync("mona", "acme");

        var (status, saved) = await SendAsync(HttpMethod.Put, token, Me, new { displayName = " Mona Adel ", language = "EN", userId = "someone-else" });

        status.ShouldBe(HttpStatusCode.OK);
        Text(saved, "userId").ShouldBe(id);
        Text(saved, "displayName").ShouldBe("Mona Adel");
        Text(saved, "language").ShouldBe("en");
        // null leaves a value as it is.
        var (_, again) = await SendAsync(HttpMethod.Put, token, Me, new { language = "ar" });
        Text(again, "displayName").ShouldBe("Mona Adel");
        Text((await SendAsync(HttpMethod.Get, token, Me)).Body, "language").ShouldBe("ar");
    }

    [Theory]
    [InlineData("""{"displayName":""}""")]
    [InlineData("""{"displayName":"mona@test"}""")]
    [InlineData("""{"displayName":"a\u202Eb"}""")]
    [InlineData("""{"language":"fr"}""")]
    public async Task A_bad_account_value_is_refused(string json)
    {
        await AddMonaAsync();
        var token = await OwnTokenAsync("mona", "acme");

        var (status, _) = await SendAsync(HttpMethod.Put, token, Me, JsonDocument.Parse(json).RootElement);

        status.ShouldBe(HttpStatusCode.BadRequest);
        Text((await SendAsync(HttpMethod.Get, token, Me)).Body, "displayName").ShouldBe("Mona");
    }

    [Fact]
    public async Task A_phone_number_reaches_others_only_when_it_is_shared()
    {
        var id = await AddMonaAsync();
        var mona = await OwnTokenAsync("mona", "acme");
        var boss = await OwnTokenAsync("boss", "acme");

        var (status, saved) = await SendAsync(HttpMethod.Put, mona, Acme, new { phoneNumber = "+20 100 123-4567" });
        status.ShouldBe(HttpStatusCode.OK);
        saved.GetProperty("sharePhone").GetBoolean().ShouldBeFalse();
        Text(await MemberRowAsync(boss, id), "phone").ShouldBeNull();

        await SendAsync(HttpMethod.Put, mona, Acme, new { sharePhone = true });
        Text(await MemberRowAsync(boss, id), "phone").ShouldBe("+20 100 123-4567");

        (await SendAsync(HttpMethod.Put, mona, Acme, new { phoneNumber = "call me" })).Status.ShouldBe(HttpStatusCode.BadRequest);
        var (_, cleared) = await SendAsync(HttpMethod.Put, mona, Acme, new { phoneNumber = "" });
        Text(cleared, "phoneNumber").ShouldBeNull();
    }

    [Fact]
    public async Task A_tenants_profile_needs_a_token_for_that_tenant()
    {
        await AddMonaAsync();
        var mona = await OwnTokenAsync("mona", "globex");

        (await SendAsync(HttpMethod.Get, mona, Acme)).Status.ShouldBe(HttpStatusCode.Forbidden);
        (await SendAsync(HttpMethod.Put, mona, Acme, new { phoneNumber = "123" })).Status.ShouldBe(HttpStatusCode.Forbidden);
        (await SendAsync(HttpMethod.Get, await OwnTokenAsync("platform", null), Acme)).Status.ShouldBe(HttpStatusCode.Forbidden);
        // A service's token for this service's own APIs is no user.
        (await SendAsync(HttpMethod.Get, await AdminClientTokenAsync(), Me)).Status.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_tenant_can_switch_self_editing_of_names_off()
    {
        var id = await AddMonaAsync();
        var mona = await OwnTokenAsync("mona", "acme");
        var boss = await OwnTokenAsync("boss", "acme");
        const string policy = "api/admin/tenants/acme/profile-policy";

        (await SendAsync(HttpMethod.Get, boss, policy)).Body.GetProperty("allowSelfNameEdit").GetBoolean().ShouldBeTrue();
        (await SendAsync(HttpMethod.Put, mona, policy, new { allowSelfNameEdit = false })).Status.ShouldBe(HttpStatusCode.Forbidden);
        (await SendAsync(HttpMethod.Put, boss, policy, new { allowSelfNameEdit = false })).Status.ShouldBe(HttpStatusCode.OK);

        (await SendAsync(HttpMethod.Get, mona, Acme)).Body.GetProperty("canEditName").GetBoolean().ShouldBeFalse();
        (await SendAsync(HttpMethod.Put, mona, Acme, new { displayName = "Other" })).Status.ShouldBe(HttpStatusCode.Forbidden);
        (await SendAsync(HttpMethod.Put, mona, Acme, new { phoneNumber = "123" })).Status.ShouldBe(HttpStatusCode.OK);

        // The account's name is still the user's, but the tenant that manages names keeps the one it showed.
        (await SendAsync(HttpMethod.Put, mona, Me, new { displayName = "Renamed" })).Status.ShouldBe(HttpStatusCode.OK);
        Text((await SendAsync(HttpMethod.Get, mona, Acme)).Body, "effectiveName").ShouldBe("Mona");
        Text((await SendAsync(HttpMethod.Get, await OwnTokenAsync("mona", "globex"), "api/account/me/tenants/globex")).Body, "effectiveName")
            .ShouldBe("Renamed");
        Text(await MemberRowAsync(boss, id), "displayName").ShouldBe("Mona");
    }

    [Fact]
    public async Task A_tenant_admin_edits_a_members_name_and_job_title()
    {
        var id = await AddMonaAsync();
        var mona = await OwnTokenAsync("mona", "acme");
        var boss = await OwnTokenAsync("boss", "acme");
        var url = $"api/admin/tenants/acme/members/{id}";
        // What an app asks to know whether to show the members page: the token itself names no tenant role.
        (await SendAsync(HttpMethod.Get, boss, Acme)).Body.GetProperty("isTenantAdmin").GetBoolean().ShouldBeTrue();
        (await SendAsync(HttpMethod.Get, mona, Acme)).Body.GetProperty("isTenantAdmin").GetBoolean().ShouldBeFalse();

        var (status, row) = await SendAsync(HttpMethod.Put, boss, url, new { displayName = "Mona (News)", jobTitle = "Editor" });

        status.ShouldBe(HttpStatusCode.OK);
        Text(row, "jobTitle").ShouldBe("Editor");
        var (_, own) = await SendAsync(HttpMethod.Get, mona, Acme);
        Text(own, "effectiveName").ShouldBe("Mona (News)");
        Text(own, "jobTitle").ShouldBe("Editor");
        // "" clears: the account's name again.
        await SendAsync(HttpMethod.Put, boss, url, new { displayName = "" });
        Text((await SendAsync(HttpMethod.Get, mona, Acme)).Body, "effectiveName").ShouldBe("Mona");

        (await SendAsync(HttpMethod.Put, mona, url, new { jobTitle = "Chief" })).Status.ShouldBe(HttpStatusCode.Forbidden);
        (await SendAsync(HttpMethod.Put, boss, "api/admin/tenants/globex/members/" + id, new { jobTitle = "Chief" })).Status
            .ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task While_acting_as_a_member_nothing_can_be_changed_and_a_private_phone_is_hidden()
    {
        var id = await AddMonaAsync();
        await SendAsync(HttpMethod.Put, await OwnTokenAsync("mona", "acme"), Acme, new { phoneNumber = "12345" });
        var acting = await ActingTokenAsync("boss", id);

        (await SendAsync(HttpMethod.Put, acting, Me, new { displayName = "Taken" })).Status.ShouldBe(HttpStatusCode.Forbidden);
        (await SendAsync(HttpMethod.Put, acting, Me, new { language = "en" })).Status.ShouldBe(HttpStatusCode.Forbidden);
        (await SendAsync(HttpMethod.Put, acting, Acme, new { sharePhone = true })).Status.ShouldBe(HttpStatusCode.Forbidden);

        Text((await SendAsync(HttpMethod.Get, acting, Me)).Body, "displayName").ShouldBe("Mona");
        var (status, profile) = await SendAsync(HttpMethod.Get, acting, Acme);
        status.ShouldBe(HttpStatusCode.OK);
        Text(profile, "phoneNumber").ShouldBeNull();
    }

    /// <summary>A token of <paramref name="actor"/> acting as a member of acme (ticket, then token exchange).</summary>
    private async Task<string> ActingTokenAsync(string actor, string targetId)
    {
        using var client = await _http.PostAsync("connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = GrantTypes.ClientCredentials, ["client_id"] = "webapi-impersonation",
            ["client_secret"] = ImpersonationSecret, ["scope"] = ImpersonationNames.Scope,
        }), Ct);
        var clientToken = JsonDocument.Parse(await client.Content.ReadAsStringAsync(Ct)).RootElement.GetProperty("access_token").GetString()!;
        var (status, ticket) = await SendAsync(HttpMethod.Post, clientToken, "api/service/impersonation/tickets", new
        {
            tenant = "acme", actorUserId = await UserIdAsync($"{actor}@test"), targetUserId = targetId, sessionId = "s1",
            sessionExpiresAt = DateTimeOffset.UtcNow.AddMinutes(10),
        });
        status.ShouldBe(HttpStatusCode.OK);

        using var exchange = await _http.PostAsync("connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = GrantTypes.TokenExchange, ["client_id"] = "blazor-client",
            ["subject_token"] = await OwnTokenAsync(actor, "acme"), ["subject_token_type"] = TokenTypeIdentifiers.AccessToken,
            ["impersonation_ticket"] = Text(ticket, "ticket")!,
        }), Ct);
        var text = await exchange.Content.ReadAsStringAsync(Ct);
        exchange.IsSuccessStatusCode.ShouldBeTrue(text);
        return JsonDocument.Parse(text).RootElement.GetProperty("access_token").GetString()!;
    }

    // ------------------------------------------------------------------------------------------------ change password

    /// <summary>Posts a page's form with its antiforgery token; the handler keeps the cookies.</summary>
    private async Task<HttpResponseMessage> PostFormAsync(string page, Dictionary<string, string> fields)
    {
        using var get = await _http.GetAsync(page, Ct);
        get.StatusCode.ShouldBe(HttpStatusCode.OK);
        var html = await get.Content.ReadAsStringAsync(Ct);
        fields["__RequestVerificationToken"] = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]*)\"").Groups[1].Value;
        return await _http.PostAsync(page, new FormUrlEncodedContent(fields), Ct);
    }

    private static Dictionary<string, string> Passwords(string current, string next) => new()
    {
        ["CurrentPassword"] = current, ["NewPassword"] = next, ["ConfirmPassword"] = next,
    };

    [Fact]
    public async Task The_password_page_needs_a_sign_in()
    {
        using var response = await _http.GetAsync("/Account/ChangePassword", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        response.Headers.Location!.ToString().ShouldContain("/Account/Login");
    }

    [Fact]
    public async Task A_signed_in_user_changes_their_password_with_the_current_one()
    {
        var id = await AddMonaAsync();
        using (var login = await PostFormAsync("/Account/Login", new() { ["Email"] = "mona@test", ["Password"] = Password }))
            login.StatusCode.ShouldBe(HttpStatusCode.Redirect);

        using (var wrong = await PostFormAsync("/Account/ChangePassword", Passwords("Wrong-1!", NewPassword)))
            (await wrong.Content.ReadAsStringAsync(Ct)).ShouldContain("The current password is not right.");
        await using (var scope = _app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDb>();
            (await db.Users.AsNoTracking().SingleAsync(u => u.Id == id, Ct)).AccessFailedCount.ShouldBe(1);
        }

        var back = "http://localhost:5070/account";
        using (var done = await PostFormAsync($"/Account/ChangePassword?returnUrl={Uri.EscapeDataString(back)}", Passwords(Password, NewPassword)))
        {
            var html = await done.Content.ReadAsStringAsync(Ct);
            html.ShouldContain("Your password was changed.");
            html.ShouldContain($"href=\"{back}\"");
        }
        (await OwnTokenAsync("mona", "acme", NewPassword)).ShouldNotBeNullOrEmpty();
        // Still signed in, and a way back is only ever to the app.
        using var after = await _http.GetAsync("/Account/ChangePassword?returnUrl=https%3A%2F%2Fevil.example%2F", Ct);
        after.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await after.Content.ReadAsStringAsync(Ct)).ShouldNotContain("href=\"https://evil.example");
    }
}
