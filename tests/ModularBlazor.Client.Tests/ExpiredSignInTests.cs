using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.WebAssembly.Authentication;
using Microsoft.Extensions.Logging.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.Auth;
using soft.square.net.ModularBlazor.BlzWebClient.Auth;
using soft.square.net.ModularBlazor.BlzWebClient.Auth.Acting;

namespace soft.square.net.ModularBlazor.Client.Tests;

/// <summary>
/// A sign-in whose token expired and cannot be renewed: the OIDC library still answers with the old user, the app counts
/// them as signed out, so they are asked to sign in again and come back.
/// </summary>
public sealed class ExpiredSignInTests
{
    private readonly Library _library = new();

    private ActingAuthenticationStateProvider NewProvider(IActingBackend? backend = null, IActingStorage? storage = null) =>
        new(_library, _library, new IdentitySwitch(backend ?? new NoActing(), storage ?? new NothingKept(), TimeProvider.System, NullLogger<IdentitySwitch>.Instance));

    private static async Task<string?> UserAsync(AuthenticationStateProvider provider) =>
        (await provider.GetAuthenticationStateAsync()).User is { Identity.IsAuthenticated: true } user ? user.FindFirst("sub")!.Value : null;

    [Fact]
    public async Task A_page_loaded_with_an_expired_sign_in_starts_signed_out_and_asks_for_a_token_once()
    {
        _library.HasToken = false;
        using var provider = NewProvider();

        (await Task.WhenAll(UserAsync(provider), UserAsync(provider), UserAsync(provider))).ShouldAllBe(u => u == null);
        (await provider.EndExpiredSignInAsync()).ShouldBeFalse(); // already signed out: nothing to end, no renewal again
        _library.Asked.ShouldBe(1);
    }

    [Fact]
    public async Task Signing_in_again_ends_it()
    {
        _library.HasToken = false;
        using var provider = NewProvider();
        (await UserAsync(provider)).ShouldBeNull();

        Task<AuthenticationState>? told = null;
        provider.AuthenticationStateChanged += state => told = state;
        _library.HasToken = true;
        _library.Raise(); // the login callback

        (await told!).User.FindFirst("sub")!.Value.ShouldBe("ahmed");
        (await UserAsync(provider)).ShouldBe("ahmed");
        (await provider.EndExpiredSignInAsync()).ShouldBeFalse();
    }

    [Fact]
    public async Task A_sign_in_that_expires_while_a_page_is_open_ends_on_the_next_page_and_tells_everyone()
    {
        using var provider = NewProvider();
        var told = new List<Task<AuthenticationState>>();
        provider.AuthenticationStateChanged += told.Add;
        (await UserAsync(provider)).ShouldBe("ahmed");
        (await provider.EndExpiredSignInAsync()).ShouldBeFalse();

        _library.HasToken = false;
        (await UserAsync(provider)).ShouldBe("ahmed"); // the open page keeps its user, and its module
        told.ShouldBeEmpty();

        (await provider.EndExpiredSignInAsync()).ShouldBeTrue();
        (await told.ShouldHaveSingleItem()).User.Identity!.IsAuthenticated.ShouldBeFalse();
        (await UserAsync(provider)).ShouldBeNull();
        (await provider.EndExpiredSignInAsync()).ShouldBeFalse(); // once: no loop
    }

    [Fact]
    public async Task A_signed_out_visitor_is_never_asked_for_a_token()
    {
        _library.SignedIn = false;
        using var provider = NewProvider();
        (await UserAsync(provider)).ShouldBeNull();
        (await provider.EndExpiredSignInAsync()).ShouldBeFalse();
        _library.Asked.ShouldBe(0);
    }

    [Fact]
    public async Task Acting_as_someone_goes_on_with_its_own_token()
    {
        var backend = new Acting();
        using var provider = NewProvider(backend, new Kept());
        _library.HasToken = false;
        (await UserAsync(provider)).ShouldBe("editor");
        (await provider.EndExpiredSignInAsync()).ShouldBeFalse();
        (await UserAsync(provider)).ShouldBe("editor");
    }

    [Theory]
    [InlineData(false, false, false, true)]  // signed out, unknown: maybe a page of a module they get after signing in
    [InlineData(false, true, true, true)]
    [InlineData(false, true, false, false)]  // a page open to visitors
    [InlineData(true, false, false, false)]  // signed in, unknown: 404
    [InlineData(true, true, true, false)]
    public void Only_a_signed_out_visitor_is_sent_to_sign_in(bool signedIn, bool known, bool requiresAuth, bool expected) =>
        ReturnAddress.NeedsSignIn(signedIn, known, requiresAuth).ShouldBe(expected);

    [Theory]
    [InlineData("sitetemplates")]
    [InlineData("sitetemplates/edit?id=7&tab=a b")]
    [InlineData("posts?from=10:00&back=http://localhost/x#top")]
    public void The_sign_in_page_is_told_the_whole_address(string address)
    {
        var login = ReturnAddress.LoginFor(address);
        login.ShouldStartWith("login?returnUrl=");
        ReturnAddress.Safe(Uri.UnescapeDataString(login["login?returnUrl=".Length..])).ShouldBe(address);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("http://evil.test/x")]
    [InlineData("//evil.test/x")]
    [InlineData("\\\\evil.test/x")]
    [InlineData("javascript:alert(1)")]
    public void Another_site_is_never_returned_to(string? returnUrl) => ReturnAddress.Safe(returnUrl).ShouldBe("");

    /// <summary>The OIDC library: it keeps answering with the stored user whether or not there is still a token.</summary>
    private sealed class Library : AuthenticationStateProvider, IAccessTokenProvider
    {
        public bool SignedIn { get; set; } = true;
        public bool HasToken { get; set; } = true;
        public int Asked { get; private set; }

        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(new ClaimsPrincipal(
            SignedIn ? new ClaimsIdentity([new Claim("sub", "ahmed")], "oidc") : new ClaimsIdentity())));

        public void Raise() => NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());

        public async ValueTask<AccessTokenResult> RequestAccessToken()
        {
            Asked++;
            await Task.Yield();
            return HasToken
                ? new(AccessTokenResultStatus.Success, new AccessToken { Value = "t", Expires = DateTimeOffset.MaxValue, GrantedScopes = ["api"] }, null, null)
                : new(AccessTokenResultStatus.RequiresRedirect, null!, "authentication/login", null);
        }

        public ValueTask<AccessTokenResult> RequestAccessToken(AccessTokenRequestOptions options) => RequestAccessToken();
    }

    private class NoActing : IActingBackend
    {
        public Task<string?> OwnTokenAsync() => Task.FromResult<string?>("own");
        public virtual Task<ImpersonationTicket?> TicketAsync(string sessionId, string? tenant) => Task.FromResult<ImpersonationTicket?>(null);
        public Task EndAsync(string sessionId, string? tenant) => Task.CompletedTask;
        public virtual Task<ExchangedToken?> ExchangeAsync(string ownToken, string ticket) => Task.FromResult<ExchangedToken?>(null);
    }

    private sealed class Acting : NoActing
    {
        public override Task<ImpersonationTicket?> TicketAsync(string sessionId, string? tenant) =>
            Task.FromResult<ImpersonationTicket?>(new("ticket", DateTimeOffset.UtcNow.AddMinutes(30)));

        public override Task<ExchangedToken?> ExchangeAsync(string ownToken, string ticket) =>
            Task.FromResult<ExchangedToken?>(new(IdentitySwitchTests.Jwt(new Dictionary<string, object>
            {
                ["sub"] = "editor", ["imp_sid"] = "s1", ["act"] = new Dictionary<string, string> { ["sub"] = "ahmed" },
            }), DateTimeOffset.UtcNow.AddMinutes(5)));
    }

    private class NothingKept : IActingStorage
    {
        public virtual Task<KeptSession?> GetAsync() => Task.FromResult<KeptSession?>(null);
        public Task SetAsync(KeptSession session) => Task.CompletedTask;
        public Task RemoveAsync() => Task.CompletedTask;
    }

    private sealed class Kept : NothingKept
    {
        public override Task<KeptSession?> GetAsync() => Task.FromResult<KeptSession?>(new("s1"));
    }
}
