using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.WebAssembly.Authentication;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using soft.square.net.ModularBlazor.Abstractions.Auth;

namespace soft.square.net.ModularBlazor.BlzWebClient.Auth.Acting;

/// <summary>
/// Every <see cref="IAccessTokenProvider"/> the app hands out: the impersonated token while acting, else the person's own
/// (the OIDC library's). When acting was meant and no token can be had, the request fails rather than go out as the
/// person themself.
/// </summary>
public sealed class ActingAccessTokenProvider(IAccessTokenProvider own, IdentitySwitch identitySwitch) : IAccessTokenProvider
{
    public async ValueTask<AccessTokenResult> RequestAccessToken() => await ActingOrOwnAsync(() => own.RequestAccessToken());

    public async ValueTask<AccessTokenResult> RequestAccessToken(AccessTokenRequestOptions options) =>
        await ActingOrOwnAsync(() => own.RequestAccessToken(options));

    private async ValueTask<AccessTokenResult> ActingOrOwnAsync(Func<ValueTask<AccessTokenResult>> ownToken)
    {
        var acting = await identitySwitch.TokenAsync();
        if (!acting.Acting) return await ownToken();
        return acting.Value is { } value
            ? new AccessTokenResult(AccessTokenResultStatus.Success,
                new AccessToken { Value = value, Expires = acting.ExpiresAt, GrantedScopes = ["api"] }, null, null)
            : new AccessTokenResult(AccessTokenResultStatus.RequiresRedirect, null!, "authentication/login", null);
    }
}

/// <summary>
/// The app's <see cref="AuthenticationStateProvider"/>: the impersonated user while acting (claims of the exchanged token,
/// with <c>act</c>), else the signed-in person. Raises a change on every switch, so permissions, menus, the current user
/// and the live channel follow. Signing out stops acting.
/// <para>
/// The OIDC library answers with the user it kept in the browser even when their token has expired and cannot be renewed.
/// Such a sign-in is over: every call would fail, so the app would show the old user with none of their modules. It counts
/// as signed out here. That is found out when the app starts and when the user moves to another page
/// (<see cref="EndExpiredSignInAsync"/>), never in the middle of a page, whose module would be unloaded with the user's
/// unsaved work in it.
/// </para>
/// </summary>
public sealed class ActingAuthenticationStateProvider : AuthenticationStateProvider, IDisposable
{
    private static readonly AuthenticationState SignedOut = new(new ClaimsPrincipal(new ClaimsIdentity()));

    private readonly AuthenticationStateProvider _own;
    private readonly IAccessTokenProvider _ownTokens;
    private readonly IdentitySwitch _switch;
    private Task<bool>? _hasToken; // the person's own sign-in still gives a token; null: not asked since it last changed

    public ActingAuthenticationStateProvider(AuthenticationStateProvider own, IAccessTokenProvider ownTokens, IdentitySwitch identitySwitch)
    {
        _own = own;
        _ownTokens = ownTokens;
        _switch = identitySwitch;
        _own.AuthenticationStateChanged += OnOwnChanged;
        _switch.Changed += OnSwitched;
    }

    public override async Task<AuthenticationState> GetAuthenticationStateAsync()
    {
        var own = await _own.GetAuthenticationStateAsync();
        if (own.User.Identity?.IsAuthenticated != true) return own;
        await _switch.EnsureResumedAsync();
        if (_switch.Principal is { } acting) return new AuthenticationState(acting);
        return await (_hasToken ??= HasTokenAsync()) ? own : SignedOut;
    }

    /// <summary>
    /// Signs the person out of the app (not of the identity service) when their token has expired and the silent renewal is
    /// refused. True when that just happened; everyone listening has then been told.
    /// </summary>
    public async Task<bool> EndExpiredSignInAsync()
    {
        var state = await GetAuthenticationStateAsync();
        if (state.User.Identity?.IsAuthenticated != true || _switch.Principal is not null) return false;
        var asked = _hasToken;
        if (await HasTokenAsync() || _hasToken != asked) return false; // still good, or signed in or out meanwhile
        _hasToken = Task.FromResult(false);
        NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());
        return true;
    }

    /// <summary>The library renews an expired token silently here; no token means the user has to sign in again.</summary>
    private async Task<bool> HasTokenAsync() => (await _ownTokens.RequestAccessToken()).TryGetToken(out _);

    private void OnOwnChanged(Task<AuthenticationState> state)
    {
        _hasToken = null;
        _ = FollowOwnAsync(state);
    }

    private async Task FollowOwnAsync(Task<AuthenticationState> state)
    {
        try
        {
            if ((await state).User.Identity?.IsAuthenticated != true && _switch.Current is not null)
            {
                await _switch.ForgetAsync(); // raises the switch's change, which notifies below
                return;
            }
        }
        catch (Exception) { /* the own provider reports its own failures */ }
        NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());
    }

    private void OnSwitched() => NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());

    public void Dispose()
    {
        _own.AuthenticationStateChanged -= OnOwnChanged;
        _switch.Changed -= OnSwitched;
    }
}

/// <summary>
/// The real HTTP side: tickets and session end on the gateway with the person's own token, the token exchange at the
/// identity service. The person's own token comes from the OIDC library in a scope of this singleton's own (the library
/// keeps its tokens in the browser, so any scope sees the same ones).
/// </summary>
public sealed class HttpActingBackend(IServiceScopeFactory scopes, IHttpClientFactory http, ActingOptions options, ILogger<HttpActingBackend> log)
    : IActingBackend, IDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly Lazy<AsyncServiceScope> _scope = new(() => scopes.CreateAsyncScope());

    public async Task<string?> OwnTokenAsync()
    {
        var provider = (IAccessTokenProvider)_scope.Value.ServiceProvider.GetRequiredService(options.OwnProviderType);
        return (await provider.RequestAccessToken()).TryGetToken(out var token) ? token.Value : null;
    }

    public async Task<ImpersonationTicket?> TicketAsync(string sessionId, string? tenant)
    {
        try
        {
            using var response = await SelfAsync(ImpersonationRoutes.Ticket(sessionId), tenant);
            if (!response.IsSuccessStatusCode)
            {
                log.LogInformation("No ticket for impersonation session {Session}: {Status}", sessionId, (int)response.StatusCode);
                return null;
            }
            return await response.Content.ReadFromJsonAsync<ImpersonationTicket>(Json) is { Ticket.Length: > 0 } ticket ? ticket : null;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException)
        {
            log.LogWarning(e, "Asking a ticket for impersonation session {Session} failed", sessionId);
            return null;
        }
    }

    public async Task EndAsync(string sessionId, string? tenant)
    {
        using var _ = await SelfAsync(ImpersonationRoutes.End(sessionId), tenant);
    }

    public async Task<ExchangedToken?> ExchangeAsync(string ownToken, string ticket)
    {
        var form = new Dictionary<string, string>
        {
            ["grant_type"] = "urn:ietf:params:oauth:grant-type:token-exchange",
            ["client_id"] = options.ClientId,
            ["subject_token"] = ownToken,
            ["subject_token_type"] = "urn:ietf:params:oauth:token-type:access_token",
            ["requested_token_type"] = "urn:ietf:params:oauth:token-type:access_token",
            ["scope"] = options.Scope,
            [ImpersonationRoutes.TicketParameter] = ticket,
        };
        try
        {
            using var response = await http.CreateClient(ActingOptions.ExchangeClient).PostAsync("connect/token", new FormUrlEncodedContent(form));
            if (!response.IsSuccessStatusCode)
            {
                log.LogWarning("The identity service refused the impersonation token exchange: {Status} {Body}",
                    (int)response.StatusCode, await response.Content.ReadAsStringAsync());
                return null;
            }
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = json.RootElement;
            if (!root.TryGetProperty("access_token", out var token) || token.GetString() is not { Length: > 0 } value) return null;
            var seconds = root.TryGetProperty("expires_in", out var e) && e.TryGetInt32(out var s) ? s : 300;
            return new ExchangedToken(value, DateTimeOffset.UtcNow.AddSeconds(seconds));
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException or InvalidOperationException)
        {
            log.LogWarning(e, "The impersonation token exchange failed");
            return null;
        }
    }

    private async Task<HttpResponseMessage> SelfAsync(string route, string? tenant)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, route);
        if (await OwnTokenAsync() is { } own) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", own);
        if (tenant is not null) request.Headers.TryAddWithoutValidation(ImpersonationRoutes.TenantHeader, tenant);
        return await http.CreateClient(ActingOptions.SelfClient).SendAsync(request);
    }

    public void Dispose()
    {
        if (_scope.IsValueCreated) _scope.Value.Dispose();
    }
}

/// <summary>
/// The session in sessionStorage (this tab only; gone when the tab closes): its id, or <c>{tenant}/{id}</c> when it has
/// a tenant of its own (a tenant id has no '/').
/// </summary>
public sealed class SessionStorageActingStorage(IJSRuntime js) : IActingStorage
{
    public const string Key = "modular.acting.session";

    public async Task<KeptSession?> GetAsync() => Parse(await js.InvokeAsync<string?>("sessionStorage.getItem", Key));

    public async Task SetAsync(KeptSession session) => await js.InvokeVoidAsync("sessionStorage.setItem", Key, Format(session));

    internal static string Format(KeptSession session) =>
        session.Tenant is { Length: > 0 } tenant ? $"{tenant}/{session.SessionId}" : session.SessionId;

    internal static KeptSession? Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var slash = value.IndexOf('/');
        return slash > 0 && slash < value.Length - 1 ? new KeptSession(value[(slash + 1)..], value[..slash]) : new KeptSession(value);
    }

    public async Task RemoveAsync() => await js.InvokeVoidAsync("sessionStorage.removeItem", Key);
}

/// <summary>Settings of the identity switch (from the Oidc section) and its HttpClient names.</summary>
public sealed class ActingOptions
{
    /// <summary>The gateway without the token handler: the switch adds the person's own token itself.</summary>
    public const string SelfClient = "WebApi.Acting";

    /// <summary>The identity service without a token (the exchange sends the token in the form).</summary>
    public const string ExchangeClient = "Identity.Exchange";

    public string ClientId { get; init; } = "blazor-client";

    public string Scope { get; init; } = "api";

    /// <summary>The OIDC library's own provider type (registered as itself; see AuthServiceExtensions).</summary>
    public Type OwnProviderType { get; init; } = typeof(object);
}
