using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.WebAssembly.Authentication;
using Microsoft.AspNetCore.Components.WebAssembly.Authentication.Internal;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using Shouldly;
using soft.square.net.ModularBlazor.Abstractions.Auth;
using soft.square.net.ModularBlazor.BlzWebClient.Auth;
using soft.square.net.ModularBlazor.BlzWebClient.Auth.Acting;
using Xunit;

namespace soft.square.net.ModularBlazor.Client.Tests;

/// <summary>
/// The host's identity switch over a fake backend: start, the token every request gets, renewal, failure (never the
/// person's own token instead), return, resume after a reload, and the rewired OIDC services.
/// </summary>
public sealed class IdentitySwitchTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 30, 10, 0, 0, TimeSpan.Zero);

    private readonly Clock _clock = new(Start);
    private readonly FakeBackend _backend = new();
    private readonly MemoryStorage _storage = new();

    private IdentitySwitch NewSwitch() => new(_backend, _storage, _clock, NullLogger<IdentitySwitch>.Instance);

    internal static string Jwt(object payload)
    {
        static string B64(string s) => Convert.ToBase64String(Encoding.UTF8.GetBytes(s)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return $"{B64("{\"alg\":\"none\"}")}.{B64(JsonSerializer.Serialize(payload))}.sig";
    }

    private static object Payload(string session = "s1", string sub = "editor", string actor = "admin") => new Dictionary<string, object>
    {
        ["sub"] = sub, ["name"] = "Mona", ["email"] = "mona@acme.test", ["tenant"] = "acme", ["imp_sid"] = session,
        ["act"] = new Dictionary<string, string> { ["sub"] = actor, ["name"] = "Ahmed" },
    };

    [Fact]
    public async Task Starting_acts_as_the_target_and_every_token_is_the_exchanged_one()
    {
        var identitySwitch = NewSwitch();
        var changes = 0;
        identitySwitch.Changed += () => changes++;
        _backend.NextToken = Jwt(Payload());

        (await identitySwitch.StartAsync("s1")).ShouldBe(IdentitySwitchResult.Started);
        changes.ShouldBe(1);
        identitySwitch.Current.ShouldBe(new ActingIdentity("s1", "editor", "Mona", "mona@acme.test", "acme", "admin", "Ahmed", Start.AddMinutes(30)));
        identitySwitch.Principal!.FindFirst("sub")!.Value.ShouldBe("editor");
        identitySwitch.Principal.FindFirst("act")!.Value.ShouldContain("admin");
        _storage.Value.ShouldBe("s1");
        _backend.Exchanged.ShouldBe([("own-token", "ticket-1")]);

        var provider = new ActingAccessTokenProvider(new OwnTokens(), identitySwitch);
        (await provider.RequestAccessToken()).TryGetToken(out var token).ShouldBeTrue();
        token!.Value.ShouldBe(_backend.NextToken);
    }

    [Fact]
    public async Task Not_acting_hands_out_the_persons_own_token()
    {
        var provider = new ActingAccessTokenProvider(new OwnTokens(), NewSwitch());
        (await provider.RequestAccessToken()).TryGetToken(out var token).ShouldBeTrue();
        token!.Value.ShouldBe("own-token");
    }

    [Fact]
    public async Task A_token_close_to_expiry_is_renewed_with_a_new_ticket()
    {
        var identitySwitch = NewSwitch();
        _backend.NextToken = Jwt(Payload());
        await identitySwitch.StartAsync("s1");

        _clock.Now = Start.AddMinutes(4).AddSeconds(40); // the 5-minute token has 20 s left
        var renewed = await identitySwitch.TokenAsync();
        renewed.Acting.ShouldBeTrue();
        renewed.Value.ShouldNotBeNull();
        _backend.Tickets.ShouldBe(2);
    }

    [Fact]
    public async Task When_renewal_fails_acting_stops_and_the_request_fails_rather_than_go_out_as_the_person()
    {
        var identitySwitch = NewSwitch();
        _backend.NextToken = Jwt(Payload());
        await identitySwitch.StartAsync("s1");
        var changes = 0;
        identitySwitch.Changed += () => changes++;

        _backend.SessionActive = false;
        _clock.Now = Start.AddMinutes(6);
        (await identitySwitch.TokenAsync()).ShouldBe(ActingToken.Failed);
        identitySwitch.Current.ShouldBeNull();
        _storage.Value.ShouldBeNull();
        changes.ShouldBe(1);

        var provider = new ActingAccessTokenProvider(new OwnTokens(), identitySwitch);
        (await provider.RequestAccessToken()).TryGetToken(out var token).ShouldBeTrue(); // the next one is the person's own
        token!.Value.ShouldBe("own-token");
    }

    [Fact]
    public async Task A_failed_renewal_is_a_failed_token_request()
    {
        var identitySwitch = NewSwitch();
        _backend.NextToken = Jwt(Payload());
        await identitySwitch.StartAsync("s1");
        _backend.SessionActive = false;
        _clock.Now = Start.AddMinutes(6);

        var result = await new ActingAccessTokenProvider(new OwnTokens(), identitySwitch).RequestAccessToken();
        result.Status.ShouldBe(AccessTokenResultStatus.RequiresRedirect);
        result.TryGetToken(out _).ShouldBeFalse();
    }

    [Fact]
    public async Task The_session_end_stops_acting_without_asking_for_a_ticket()
    {
        var identitySwitch = NewSwitch();
        _backend.SessionExpiresAt = Start.AddMinutes(3);
        _backend.NextToken = Jwt(Payload());
        await identitySwitch.StartAsync("s1");
        _clock.Now = Start.AddMinutes(3);

        (await identitySwitch.TokenAsync()).ShouldBe(ActingToken.Failed);
        _backend.Tickets.ShouldBe(1);
        identitySwitch.LastEnd.ShouldBe(ActingEndReason.Expired);
    }

    [Fact]
    public async Task A_session_refused_on_renewal_ended_elsewhere()
    {
        var identitySwitch = NewSwitch();
        _backend.NextToken = Jwt(Payload());
        await identitySwitch.StartAsync("s1");
        _backend.SessionActive = false;
        _clock.Now = Start.AddMinutes(5);

        (await identitySwitch.TokenAsync()).ShouldBe(ActingToken.Failed);
        identitySwitch.LastEnd.ShouldBe(ActingEndReason.Ended);
    }

    [Fact]
    public async Task A_session_of_a_chosen_tenant_sends_it_on_every_ticket_and_the_end_and_a_reload_keeps_it()
    {
        var identitySwitch = NewSwitch();
        _backend.NextToken = Jwt(Payload());
        (await identitySwitch.StartAsync("s1", " acme ")).ShouldBe(IdentitySwitchResult.Started);
        _storage.Value.ShouldBe("acme/s1");

        _clock.Now = Start.AddMinutes(5); // the renewal asks in the same tenant
        (await identitySwitch.TokenAsync()).Acting.ShouldBeTrue();
        _backend.TicketTenants.ShouldBe(["acme", "acme"]);

        var resumed = NewSwitch(); // resumes (and, the fake token being due, renews) in the same tenant
        (await resumed.TokenAsync()).Acting.ShouldBeTrue();
        _backend.TicketTenants.Count.ShouldBeGreaterThan(2);
        _backend.TicketTenants.ShouldAllBe(t => t == "acme");

        await resumed.ReturnAsync();
        _backend.EndTenants.ShouldBe(["acme"]);
        resumed.LastEnd.ShouldBe(ActingEndReason.Returned);

        _backend.NextToken = Jwt(Payload("s2"));
        (await NewSwitch().StartAsync("s2")).ShouldBe(IdentitySwitchResult.Started); // a tenant member's own: no header
        _backend.TicketTenants[^1].ShouldBeNull();
        _storage.Value.ShouldBe("s2");
    }

    [Theory]
    [InlineData("s1", "s1", null)]
    [InlineData("acme/s1", "s1", "acme")]
    [InlineData("/s1", "/s1", null)]
    [InlineData("acme/", "acme/", null)]
    public void The_kept_session_reads_back_as_written(string kept, string session, string? tenant) =>
        SessionStorageActingStorage.Parse(kept).ShouldBe(new KeptSession(session, tenant));

    [Fact]
    public async Task Returning_ends_the_session_on_the_server_and_forgets_it_here()
    {
        var identitySwitch = NewSwitch();
        _backend.NextToken = Jwt(Payload());
        await identitySwitch.StartAsync("s1");

        await identitySwitch.ReturnAsync();
        identitySwitch.Current.ShouldBeNull();
        _storage.Value.ShouldBeNull();
        _backend.Ended.ShouldBe(["s1"]);
        (await identitySwitch.TokenAsync()).ShouldBe(ActingToken.NotActing);
    }

    [Fact]
    public async Task A_reload_resumes_the_kept_session_while_the_server_says_it_is_active()
    {
        _storage.Value = "s1";
        _backend.NextToken = Jwt(Payload());
        var resumed = NewSwitch();
        (await resumed.TokenAsync()).Acting.ShouldBeTrue();
        resumed.Current!.UserId.ShouldBe("editor");

        _backend.SessionActive = false;
        var gone = NewSwitch();
        (await gone.TokenAsync()).ShouldBe(ActingToken.NotActing);
        _storage.Value.ShouldBeNull();
    }

    [Theory]
    [InlineData("other-session", "editor", "admin")]
    [InlineData("s1", "admin", "admin")]
    public async Task A_token_that_is_not_for_the_session_or_acts_as_its_actor_is_refused(string session, string sub, string actor)
    {
        var identitySwitch = NewSwitch();
        _backend.NextToken = Jwt(Payload(session, sub, actor));
        (await identitySwitch.StartAsync("s1")).ShouldBe(IdentitySwitchResult.ExchangeRefused);
        identitySwitch.Current.ShouldBeNull();
        _storage.Value.ShouldBeNull();
    }

    [Fact]
    public async Task Not_signed_in_or_no_ticket_does_not_start()
    {
        _backend.OwnToken = null;
        (await NewSwitch().StartAsync("s1")).ShouldBe(IdentitySwitchResult.NotSignedIn);
        _backend.OwnToken = "own-token";
        _backend.SessionActive = false;
        (await NewSwitch().StartAsync("s1")).ShouldBe(IdentitySwitchResult.SessionNotActive);
    }

    [Fact]
    public async Task The_authentication_state_is_the_targets_while_acting()
    {
        var identitySwitch = NewSwitch();
        var own = new OwnState();
        using var state = new ActingAuthenticationStateProvider(own, new OwnTokens(), identitySwitch);
        var notified = 0;
        state.AuthenticationStateChanged += _ => notified++;

        (await state.GetAuthenticationStateAsync()).User.FindFirst("sub")!.Value.ShouldBe("admin");
        _backend.NextToken = Jwt(Payload());
        await identitySwitch.StartAsync("s1");
        notified.ShouldBe(1);
        (await state.GetAuthenticationStateAsync()).User.FindFirst("sub")!.Value.ShouldBe("editor");

        await identitySwitch.ReturnAsync();
        (await state.GetAuthenticationStateAsync()).User.FindFirst("sub")!.Value.ShouldBe("admin");
    }

    [Fact]
    public void The_oidc_services_are_rewired_and_sign_in_keeps_the_librarys_own()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IJSRuntime, NoJs>();
        services.AddSingleton<NavigationManager, TestNavigation>();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Oidc:Authority"] = "http://localhost:5090/",
            ["Oidc:ClientId"] = "blazor-client",
        }).Build();
        services.AddOpenIddictAuthentication(configuration);
        services.AddWebApiClient("http://localhost:5080/");

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var scope = provider.CreateScope();
        var sp = scope.ServiceProvider;
        sp.GetRequiredService<AuthenticationStateProvider>().ShouldBeOfType<ActingAuthenticationStateProvider>();
        sp.GetRequiredService<IAccessTokenProvider>().ShouldBeOfType<ActingAccessTokenProvider>();
        var remote = sp.GetRequiredService<IRemoteAuthenticationService<RemoteAuthenticationState>>();
        remote.ShouldNotBeOfType<ActingAuthenticationStateProvider>();
        remote.ShouldBeAssignableTo<IAccessTokenProvider>();
        sp.GetRequiredService<IAccessTokenProviderAccessor>().TokenProvider.ShouldBeOfType<ActingAccessTokenProvider>();
        sp.GetRequiredService<IIdentitySwitch>().ShouldBeSameAs(provider.GetRequiredService<IdentitySwitch>());
        sp.GetRequiredService<ICurrentUserService>().ShouldNotBeNull();
    }

    [Fact]
    public async Task The_token_handler_follows_the_switch_on_the_very_next_request()
    {
        var identitySwitch = NewSwitch();
        var sent = new Recorder();
        var handler = new AccessTokenHandler(new ActingAccessTokenProvider(new OwnTokens(), identitySwitch), new TestNavigation(),
            [new Uri("http://localhost:5080/")]) { InnerHandler = sent };
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5080/") };

        await client.GetAsync("api/menus");
        sent.Tokens[^1].ShouldBe("own-token");

        // The framework's handler kept the person's own token here, for up to two minutes after the switch.
        _backend.NextToken = Jwt(Payload());
        await identitySwitch.StartAsync("s1");
        await client.GetAsync("api/menus");
        sent.Tokens[^1].ShouldBe(_backend.NextToken);

        await identitySwitch.ReturnAsync();
        await client.GetAsync("api/menus");
        sent.Tokens[^1].ShouldBe("own-token");
    }

    [Fact]
    public async Task The_token_handler_sends_no_token_to_other_origins_and_fails_without_one()
    {
        var sent = new Recorder();
        var handler = new AccessTokenHandler(new OwnTokens(), new TestNavigation(), [new Uri("http://localhost:5080/")]) { InnerHandler = sent };
        using var client = new HttpClient(handler);

        await client.GetAsync("http://elsewhere.test/api/menus");
        sent.Tokens[^1].ShouldBeNull();

        var identitySwitch = NewSwitch();
        _backend.NextToken = Jwt(Payload());
        await identitySwitch.StartAsync("s1");
        _backend.SessionActive = false;
        _clock.Now = Start.AddMinutes(6); // the exchanged token is stale and the session is no longer active
        var failing = new AccessTokenHandler(new ActingAccessTokenProvider(new OwnTokens(), identitySwitch), new TestNavigation(),
            [new Uri("http://localhost:5080/")]) { InnerHandler = sent };
        using var acting = new HttpClient(failing);
        await Should.ThrowAsync<AccessTokenNotAvailableException>(() => acting.GetAsync("http://localhost:5080/api/menus"));
    }

    private sealed class Recorder : HttpMessageHandler
    {
        public List<string?> Tokens { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Tokens.Add(request.Headers.Authorization?.Parameter);
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK));
        }
    }

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeBackend : IActingBackend
    {
        public string? OwnToken { get; set; } = "own-token";
        public bool SessionActive { get; set; } = true;
        public DateTimeOffset SessionExpiresAt { get; set; } = Start.AddMinutes(30);
        public string NextToken { get; set; } = "";
        public int Tickets { get; private set; }
        public List<(string Own, string Ticket)> Exchanged { get; } = [];
        public List<string> Ended { get; } = [];
        public List<string?> TicketTenants { get; } = [];
        public List<string?> EndTenants { get; } = [];

        public Task<string?> OwnTokenAsync() => Task.FromResult(OwnToken);

        public Task<ImpersonationTicket?> TicketAsync(string sessionId, string? tenant)
        {
            TicketTenants.Add(tenant);
            if (!SessionActive) return Task.FromResult<ImpersonationTicket?>(null);
            Tickets++;
            return Task.FromResult<ImpersonationTicket?>(new($"ticket-{Tickets}", SessionExpiresAt));
        }

        public Task EndAsync(string sessionId, string? tenant)
        {
            Ended.Add(sessionId);
            EndTenants.Add(tenant);
            return Task.CompletedTask;
        }

        public Task<ExchangedToken?> ExchangeAsync(string ownToken, string ticket)
        {
            Exchanged.Add((ownToken, ticket));
            // Five minutes from the fake clock's start; the switch compares with its own clock.
            return Task.FromResult<ExchangedToken?>(new(NextToken, Start.AddMinutes(5)));
        }
    }

    private sealed class MemoryStorage : IActingStorage
    {
        /// <summary>As sessionStorage holds it.</summary>
        public string? Value { get; set; }

        public Task<KeptSession?> GetAsync() => Task.FromResult(SessionStorageActingStorage.Parse(Value));

        public Task SetAsync(KeptSession session)
        {
            Value = SessionStorageActingStorage.Format(session);
            return Task.CompletedTask;
        }

        public Task RemoveAsync()
        {
            Value = null;
            return Task.CompletedTask;
        }
    }

    private sealed class OwnTokens : IAccessTokenProvider
    {
        private static AccessTokenResult Own => new(AccessTokenResultStatus.Success,
            new AccessToken { Value = "own-token", Expires = DateTimeOffset.MaxValue, GrantedScopes = ["api"] }, null, null);

        public ValueTask<AccessTokenResult> RequestAccessToken() => ValueTask.FromResult(Own);

        public ValueTask<AccessTokenResult> RequestAccessToken(AccessTokenRequestOptions options) => ValueTask.FromResult(Own);
    }

    private sealed class OwnState : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() =>
            Task.FromResult(new AuthenticationState(new System.Security.Claims.ClaimsPrincipal(
                new System.Security.Claims.ClaimsIdentity([new System.Security.Claims.Claim("sub", "admin")], "oidc"))));
    }

    private sealed class NoJs : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => ValueTask.FromResult(default(TValue)!);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            ValueTask.FromResult(default(TValue)!);
    }

    private sealed class TestNavigation : NavigationManager
    {
        public TestNavigation() => Initialize("http://localhost/", "http://localhost/");
    }
}
