extern alias identity;

using System.Buffers.Binary;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using identity::soft.square.net.WebApi.Identity.Server.Admin;
using identity::soft.square.net.WebApi.Identity.Server.Auth;
using identity::soft.square.net.WebApi.Identity.Server.Data;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace soft.square.net.WebApi.Tests.Security;

/// <summary>
/// Two-step sign-in (authenticator app and recovery codes) and the person's own sign-ins: the identity service's pages
/// on the test host, driven as a browser drives them.
/// </summary>
public sealed class TwoFactorTests : IdentityHostTest
{
    private const string AppCookie = ".AspNetCore.Identity.Application";

    protected override void ConfigureHost(WebApplicationBuilder builder) => builder.Services.AddLoginTime();

    // ------------------------------------------------------------------------------------------------ a browser

    private sealed class Browser(Uri address) : IDisposable
    {
        public CookieContainer Cookies { get; } = new();
        private HttpClient? _http;
        private HttpClient Http => _http ??= new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, CookieContainer = Cookies })
            { BaseAddress = address };

        public Task<HttpResponseMessage> GetAsync(string url) => Http.GetAsync(url, Ct);

        public async Task<string> HtmlAsync(string url)
        {
            using var response = await GetAsync(url);
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Ct));
        }

        /// <summary>Posts to <paramref name="action"/> with the antiforgery token of the page at <paramref name="page"/>.</summary>
        public async Task<(HttpStatusCode Status, string Html, string? Location)> PostAsync(string page, Dictionary<string, string> fields, string? action = null)
        {
            using var get = await GetAsync(page);
            var html = await get.Content.ReadAsStringAsync(Ct);
            fields["__RequestVerificationToken"] = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]*)\"").Groups[1].Value;
            using var response = await Http.PostAsync(action ?? page, new FormUrlEncodedContent(fields), Ct);
            return (response.StatusCode, WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Ct)), response.Headers.Location?.ToString());
        }

        public void Dispose() => _http?.Dispose();
    }

    private Browser NewBrowser() => new(_http.BaseAddress!);

    private Task<(HttpStatusCode Status, string Html, string? Location)> LoginAsync(Browser browser, string password = Password) =>
        browser.PostAsync("/Account/Login", new() { ["Email"] = "boss@test", ["Password"] = password });

    /// <summary>How the browser's sign-in cookie says they signed in.</summary>
    private string[] Amr(Browser browser)
    {
        var cookie = browser.Cookies.GetCookies(_http.BaseAddress!)[AppCookie]?.Value;
        if (cookie is null) return [];
        var ticket = _app.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(IdentityConstants.ApplicationScheme).TicketDataFormat.Unprotect(cookie)!;
        return [.. ticket.Principal.FindAll(IdentityClaims.Amr).Select(c => c.Value)];
    }

    /// <summary>The authenticator app: RFC 6238 (SHA-1, 30 seconds, 6 digits) from the base32 key on the page.</summary>
    private static string Totp(string key)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bytes = new List<byte>();
        int buffer = 0, bits = 0;
        foreach (var c in key.ToUpperInvariant().Where(c => c != ' '))
        {
            buffer = (buffer << 5) | alphabet.IndexOf(c);
            bits += 5;
            if (bits < 8) continue;
            bits -= 8;
            bytes.Add((byte)(buffer >> bits));
        }
        var counter = new byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counter, DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30);
        var hash = HMACSHA1.HashData(bytes.ToArray(), counter);
        var offset = hash[^1] & 0x0f;
        var number = BinaryPrimitives.ReadInt32BigEndian(hash.AsSpan(offset, 4)) & 0x7fffffff;
        return (number % 1_000_000).ToString("D6");
    }

    private static string KeyOn(string html) => Regex.Match(html, "class=\"id-key\"><code dir=\"ltr\">([a-z2-7 ]+)</code>").Groups[1].Value;

    private static List<string> CodesOn(string html) =>
        [.. Regex.Matches(html, "<li><code>([^<]+)</code></li>").Select(m => m.Groups[1].Value)];

    private async Task<T> WithUsersAsync<T>(Func<UserManager<ApplicationUser>, ApplicationUser, Task<T>> read)
    {
        await using var scope = _app.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        return await read(users, (await users.FindByEmailAsync("boss@test"))!);
    }

    private Task<bool> EnabledAsync() => WithUsersAsync((users, user) => users.GetTwoFactorEnabledAsync(user));

    /// <summary>Turns two-step sign-in on in a signed-in browser; the authenticator key and the recovery codes.</summary>
    private async Task<(string Key, List<string> Codes)> EnrolAsync(Browser browser)
    {
        (await LoginAsync(browser)).Status.ShouldBe(HttpStatusCode.Redirect);
        var key = KeyOn(await browser.HtmlAsync("/Account/TwoFactor"));
        key.ShouldNotBeEmpty();
        var (status, html, _) = await browser.PostAsync("/Account/TwoFactor",
            new() { ["Code"] = Totp(key), ["Password"] = Password }, "/Account/TwoFactor?handler=Enable");
        status.ShouldBe(HttpStatusCode.OK);
        return (key, CodesOn(html));
    }

    // ------------------------------------------------------------------------------------------------ tests

    [Fact]
    public async Task Turning_it_on_needs_the_password_and_a_code_from_the_app()
    {
        using var browser = NewBrowser();
        (await LoginAsync(browser)).Status.ShouldBe(HttpStatusCode.Redirect);
        var page = await browser.HtmlAsync("/Account/TwoFactor");
        page.ShouldContain("<svg");
        var key = KeyOn(page);

        var wrongPassword = await browser.PostAsync("/Account/TwoFactor",
            new() { ["Code"] = Totp(key), ["Password"] = "Wrong-1!" }, "/Account/TwoFactor?handler=Enable");
        wrongPassword.Html.ShouldContain("The current password is not right.");
        var wrongCode = await browser.PostAsync("/Account/TwoFactor",
            new() { ["Code"] = "000000x", ["Password"] = Password }, "/Account/TwoFactor?handler=Enable");
        wrongCode.Html.ShouldContain("That code is not right.");
        (await EnabledAsync()).ShouldBeFalse();
        Amr(browser).ShouldNotContain("mfa");

        var done = await browser.PostAsync("/Account/TwoFactor",
            new() { ["Code"] = Totp(key), ["Password"] = Password }, "/Account/TwoFactor?handler=Enable");

        CodesOn(done.Html).Count.ShouldBe(10);
        (await EnabledAsync()).ShouldBeTrue();
        Amr(browser).ShouldBe(["mfa"]);
        // The key is never shown again.
        (await browser.HtmlAsync("/Account/TwoFactor")).ShouldNotContain("class=\"id-key\"");
    }

    [Fact]
    public async Task A_sign_in_then_asks_for_a_code_and_counts_wrong_ones()
    {
        using var first = NewBrowser();
        var (key, _) = await EnrolAsync(first);
        using var browser = NewBrowser();

        var password = await LoginAsync(browser);
        password.Location.ShouldNotBeNull().ShouldContain("/Account/LoginTwoFactor");
        Amr(browser).ShouldBeEmpty();

        var wrong = await browser.PostAsync("/Account/LoginTwoFactor", new() { ["Code"] = "12345" });
        wrong.Html.ShouldContain("That code is not right.");
        (await WithUsersAsync((users, user) => users.GetAccessFailedCountAsync(user))).ShouldBe(1);

        var right = await browser.PostAsync("/Account/LoginTwoFactor", new() { ["Code"] = Totp(key) });
        right.Status.ShouldBe(HttpStatusCode.Redirect);
        Amr(browser).ShouldBe(["mfa"]);
    }

    [Fact]
    public async Task A_recovery_code_signs_in_once()
    {
        using var first = NewBrowser();
        var (_, codes) = await EnrolAsync(first);

        using (var browser = NewBrowser())
        {
            await LoginAsync(browser);
            var done = await browser.PostAsync("/Account/LoginTwoFactor?recovery=true", new() { ["Code"] = codes[0], ["Recovery"] = "true" });
            done.Status.ShouldBe(HttpStatusCode.Redirect);
            Amr(browser).ShouldContain("mfa");
        }

        using var again = NewBrowser();
        await LoginAsync(again);
        var used = await again.PostAsync("/Account/LoginTwoFactor?recovery=true", new() { ["Code"] = codes[0], ["Recovery"] = "true" });
        used.Html.ShouldContain("That recovery code is not right");
        Amr(again).ShouldBeEmpty();
        (await WithUsersAsync((users, user) => users.CountRecoveryCodesAsync(user))).ShouldBe(9);
    }

    [Fact]
    public async Task Turning_it_off_needs_the_password()
    {
        using var browser = NewBrowser();
        await EnrolAsync(browser);

        await browser.PostAsync("/Account/TwoFactor", new() { ["Password"] = "Wrong-1!" }, "/Account/TwoFactor?handler=Disable");
        (await EnabledAsync()).ShouldBeTrue();
        await browser.PostAsync("/Account/TwoFactor", new() { ["Password"] = Password }, "/Account/TwoFactor?handler=Disable");
        (await EnabledAsync()).ShouldBeFalse();

        using var after = NewBrowser();
        (await LoginAsync(after)).Location.ShouldNotBeNull().ShouldNotContain("LoginTwoFactor");
    }

    [Fact]
    public async Task A_reset_link_does_not_skip_the_second_step()
    {
        using var first = NewBrowser();
        await EnrolAsync(first);
        var url = await WithUsersAsync(async (users, user) => QueryHelpers.AddQueryString("/Account/SetPassword", new Dictionary<string, string?>
        {
            ["userId"] = user.Id,
            ["token"] = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(
                await users.GenerateUserTokenAsync(user, ForgotPasswordTokenProvider.ProviderName, ForgotPasswordTokenProvider.Purpose))),
            ["reset"] = "true",
        }));
        using var browser = NewBrowser();
        var page = await browser.HtmlAsync(url);
        string Field(string name) => Regex.Match(page, $"name=\"{name}\"[^>]*value=\"([^\"]*)\"").Groups[1].Value;

        var done = await browser.PostAsync(url, new()
        {
            ["UserId"] = Field("UserId"), ["Token"] = Field("Token"), ["Reset"] = Field("Reset"),
            ["Password"] = NewPassword, ["ConfirmPassword"] = NewPassword,
        });

        done.Location.ShouldNotBeNull().ShouldContain("/Account/Login");
        Amr(browser).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_tenant_that_requires_mfa_says_what_the_person_must_do()
    {
        await using var scope = _app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDb>();
        (await db.Tenants.SingleAsync(t => t.TenantId == "acme", Ct)).RequireMfa = true;
        await db.SaveChangesAsync(Ct);
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var issuer = scope.ServiceProvider.GetRequiredService<TokenIssuer>();
        var boss = (await users.FindByEmailAsync("boss@test"))!;

        (await issuer.CheckAsync(boss, "acme", ["pwd"], Ct))!.Mfa.ShouldBe(MfaStep.Enrol);
        await users.SetTwoFactorEnabledAsync(boss, true);
        (await issuer.CheckAsync(boss, "acme", ["pwd"], Ct))!.Mfa.ShouldBe(MfaStep.SignIn);
        (await issuer.CheckAsync(boss, "acme", ["mfa"], Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task A_platform_admin_can_reset_a_lost_authenticator()
    {
        using var browser = NewBrowser();
        await EnrolAsync(browser);
        var id = await UserIdAsync("boss@test");

        var reset = await PostAsync<object>(await AdminClientTokenAsync(), $"api/service/platform/accounts/{id}/reset-two-factor");

        reset.Status.ShouldBe(HttpStatusCode.OK, reset.Text);
        (await EnabledAsync()).ShouldBeFalse();
        (await WithUsersAsync((users, user) => users.CountRecoveryCodesAsync(user))).ShouldBe(0);
    }

    [Fact]
    public async Task A_person_sees_their_sign_ins_and_ends_one()
    {
        await using var scope = _app.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var authorizations = services.GetRequiredService<TenantAuthorizations>();
        var tokens = services.GetRequiredService<IOpenIddictTokenManager>();
        var applications = services.GetRequiredService<IOpenIddictApplicationManager>();
        var application = (await applications.GetIdAsync((await applications.FindByClientIdAsync("blazor-client", Ct))!, Ct))!;
        var boss = await UserIdAsync("boss@test");

        async Task SignInAsync(string userId, long login)
        {
            var id = await authorizations.CreateAsync(new System.Security.Claims.ClaimsIdentity(), application, userId, "acme", Ct, login);
            await tokens.CreateAsync(new OpenIddictTokenDescriptor
            {
                ApplicationId = application, AuthorizationId = id, Subject = userId, Status = Statuses.Valid,
                Type = TokenTypeIdentifiers.RefreshToken, CreationDate = DateTimeOffset.UtcNow, ExpirationDate = DateTimeOffset.UtcNow.AddDays(1),
            }, Ct);
        }

        var phone = DateTimeOffset.UtcNow.AddHours(-2).UtcTicks;
        var laptop = DateTimeOffset.UtcNow.AddHours(-1).UtcTicks;
        await SignInAsync(boss, phone);
        await SignInAsync(boss, laptop);
        var sessions = new OwnSessions(services.GetRequiredService<IdentityDb>(), services.GetRequiredService<UserManager<ApplicationUser>>(),
            services.GetRequiredService<IOpenIddictAuthorizationManager>(), tokens, authorizations, services.GetRequiredService<SessionEnds>());
        (await sessions.ListAsync(boss, Ct)).Select(s => s.LoginAt).ShouldBe([laptop, phone], ignoreOrder: true);

        // Someone else's key does nothing.
        await sessions.EndAsync(await UserIdAsync("platform@test"), phone.ToString(), Ct);
        (await sessions.ListAsync(boss, Ct)).Count.ShouldBe(2);

        await sessions.EndAsync(boss, phone.ToString(), Ct);

        (await sessions.ListAsync(boss, Ct)).Single().LoginAt.ShouldBe(laptop);
        var user = (await services.GetRequiredService<UserManager<ApplicationUser>>().FindByIdAsync(boss))!;
        var ends = services.GetRequiredService<SessionEnds>();
        (await ends.MustSignInAgainAsync(user, "acme", phone)).ShouldBeTrue();
        (await ends.MustSignInAgainAsync(user, "acme", laptop)).ShouldBeFalse();
    }
}
