using System.Security.Claims;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using soft.square.net.ModularBlazor.Abstractions.Auth;

namespace soft.square.net.ModularBlazor.BlzWebClient.Auth.Acting;

/// <summary>What the switch needs from the outside world (HTTP and the person's own token); faked in tests.</summary>
public interface IActingBackend
{
    /// <summary>The signed-in person's own access token (never an impersonated one), or null.</summary>
    Task<string?> OwnTokenAsync();

    /// <summary>
    /// A ticket from the module, asked with the person's own token (and <paramref name="tenant"/> as <c>X-Tenant</c>
    /// when given); null when the session is not active.
    /// </summary>
    Task<ImpersonationTicket?> TicketAsync(string sessionId, string? tenant);

    /// <summary>Ends the session on the module, with the person's own token (best effort).</summary>
    Task EndAsync(string sessionId, string? tenant);

    /// <summary>The RFC 8693 token exchange at the identity service; null when refused.</summary>
    Task<ExchangedToken?> ExchangeAsync(string ownToken, string ticket);
}

/// <summary>Where the session survives a reload (sessionStorage in the browser).</summary>
public interface IActingStorage
{
    Task<KeptSession?> GetAsync();

    Task SetAsync(KeptSession session);

    Task RemoveAsync();
}

/// <summary>What a reload needs to resume: the session, and its tenant when the person's own token has none.</summary>
public sealed record KeptSession(string SessionId, string? Tenant = null);

public sealed record ExchangedToken(string AccessToken, DateTimeOffset ExpiresAt);

/// <summary>What <see cref="IdentitySwitch.TokenAsync"/> hands the token provider.</summary>
public readonly record struct ActingToken(bool Acting, string? Value, DateTimeOffset ExpiresAt)
{
    public static ActingToken NotActing => new(false, null, default);

    /// <summary>Acting was meant but no token could be had: the call must fail, never go out with the person's own token.</summary>
    public static ActingToken Failed => new(true, null, default);
}

/// <summary>
/// The host's <see cref="IIdentitySwitch"/>. A singleton on purpose: HttpClient message handlers are resolved in scopes
/// of their own, and every token provider in every scope must see the same switch. The impersonated token lives only
/// here, in memory; the session id goes to <see cref="IActingStorage"/> so a reload can resume.
/// </summary>
public sealed class IdentitySwitch(IActingBackend backend, IActingStorage storage, TimeProvider clock, ILogger<IdentitySwitch> log)
    : IIdentitySwitch
{
    /// <summary>A token is renewed when it has less than this left.</summary>
    internal static readonly TimeSpan RenewBefore = TimeSpan.FromSeconds(30);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private State? _state;
    private bool _resumed;

    private sealed record State(ActingIdentity Identity, ClaimsPrincipal Principal, string Token, DateTimeOffset TokenExpiresAt, string? Tenant);

    public ActingIdentity? Current => _state?.Identity;

    public ActingEndReason? LastEnd { get; private set; }

    /// <summary>The impersonated user as the app's authentication state shows them, or null.</summary>
    public ClaimsPrincipal? Principal => _state?.Principal;

    public event Action? Changed;

    /// <summary>Resumes a session kept from before a reload, once.</summary>
    public async Task EnsureResumedAsync()
    {
        if (_resumed) return;
        bool started;
        await _gate.WaitAsync();
        try
        {
            if (_resumed) return;
            _resumed = true;
            KeptSession? kept;
            try { kept = await storage.GetAsync(); }
            catch (Exception e) { log.LogDebug(e, "The kept impersonation session could not be read"); return; }
            if (kept is null) return;
            var result = await StartLockedAsync(kept.SessionId, kept.Tenant);
            started = result == IdentitySwitchResult.Started;
            if (!started)
            {
                log.LogInformation("The kept impersonation session {Session} was not resumed: {Result}", kept.SessionId, result);
                await ForgetStorageAsync();
            }
        }
        finally { _gate.Release(); }
        if (started) Raise();
    }

    public Task<IdentitySwitchResult> StartAsync(string sessionId, CancellationToken ct = default) => StartAsync(sessionId, null, ct);

    public async Task<IdentitySwitchResult> StartAsync(string sessionId, string? tenant, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        tenant = string.IsNullOrWhiteSpace(tenant) ? null : tenant.Trim();
        await EnsureResumedAsync();
        IdentitySwitchResult result;
        await _gate.WaitAsync(ct);
        try { result = await StartLockedAsync(sessionId, tenant); }
        finally { _gate.Release(); }
        if (result == IdentitySwitchResult.Started) Raise();
        return result;
    }

    public async Task ReturnAsync(CancellationToken ct = default)
    {
        State? ended;
        await _gate.WaitAsync(ct);
        try
        {
            ended = _state;
            _state = null;
            if (ended is not null) LastEnd = ActingEndReason.Returned;
            await ForgetStorageAsync();
        }
        finally { _gate.Release(); }
        if (ended is null) return;
        var sessionId = ended.Identity.SessionId;
        Raise();
        try { await backend.EndAsync(sessionId, ended.Tenant); }
        catch (Exception e) { log.LogWarning(e, "Ending impersonation session {Session} on the server failed; it ends at its expiry", sessionId); }
    }

    /// <summary>Stops acting without telling the server (the person signed out; their token is gone).</summary>
    public async Task ForgetAsync()
    {
        bool had;
        await _gate.WaitAsync();
        try
        {
            had = _state is not null;
            _state = null;
            if (had) LastEnd = ActingEndReason.SignedOut;
            await ForgetStorageAsync();
        }
        finally { _gate.Release(); }
        if (had) Raise();
    }

    /// <summary>
    /// The token every request gets: <see cref="ActingToken.NotActing"/> (use the person's own), the impersonated token
    /// (renewed when close to expiry), or <see cref="ActingToken.Failed"/> when renewing failed. Acting has then stopped.
    /// </summary>
    public async Task<ActingToken> TokenAsync()
    {
        await EnsureResumedAsync();
        if (_state is { } fresh && fresh.TokenExpiresAt - clock.GetUtcNow() > RenewBefore)
            return new(true, fresh.Token, fresh.TokenExpiresAt);
        if (_state is null) return ActingToken.NotActing;

        bool ended;
        ActingToken answer;
        await _gate.WaitAsync();
        try
        {
            if (_state is null) return ActingToken.NotActing;
            if (_state.TokenExpiresAt - clock.GetUtcNow() > RenewBefore) return new(true, _state.Token, _state.TokenExpiresAt);
            var sessionId = _state.Identity.SessionId;
            var expired = _state.Identity.SessionExpiresAt <= clock.GetUtcNow();
            var result = expired ? IdentitySwitchResult.SessionNotActive : await StartLockedAsync(sessionId, _state.Tenant);
            ended = result != IdentitySwitchResult.Started;
            if (ended)
            {
                log.LogInformation("Impersonation session {Session} could not be renewed ({Result}); back to the signed-in person", sessionId, result);
                LastEnd = expired ? ActingEndReason.Expired : ActingEndReason.Ended;
                _state = null;
                await ForgetStorageAsync();
                answer = ActingToken.Failed;
            }
            else answer = new(true, _state!.Token, _state.TokenExpiresAt);
        }
        finally { _gate.Release(); }
        // A renewal changes nothing anyone shows; only stopping does.
        if (ended) Raise();
        return answer;
    }

    private async Task<IdentitySwitchResult> StartLockedAsync(string sessionId, string? tenant)
    {
        var own = await backend.OwnTokenAsync();
        if (own is null) return IdentitySwitchResult.NotSignedIn;
        var ticket = await backend.TicketAsync(sessionId, tenant);
        if (ticket is null) return IdentitySwitchResult.SessionNotActive;
        var exchanged = await backend.ExchangeAsync(own, ticket.Ticket);
        if (exchanged is null) return IdentitySwitchResult.ExchangeRefused;
        if (Read(exchanged.AccessToken, sessionId, ticket.SessionExpiresAt) is not { } read)
        {
            log.LogWarning("The identity service answered the exchange for session {Session} with a token that is not for it", sessionId);
            return IdentitySwitchResult.ExchangeRefused;
        }
        var expires = exchanged.ExpiresAt < ticket.SessionExpiresAt ? exchanged.ExpiresAt : ticket.SessionExpiresAt;
        _state = new State(read.Identity, read.Principal, exchanged.AccessToken, expires, tenant);
        try { await storage.SetAsync(new KeptSession(sessionId, tenant)); }
        catch (Exception e) { log.LogDebug(e, "The impersonation session could not be kept for a reload"); }
        return IdentitySwitchResult.Started;
    }

    private async Task ForgetStorageAsync()
    {
        try { await storage.RemoveAsync(); }
        catch (Exception e) { log.LogDebug(e, "The kept impersonation session could not be removed"); }
    }

    private void Raise()
    {
        try { Changed?.Invoke(); }
        catch (Exception e) { log.LogError(e, "A listener of the identity switch failed"); }
    }

    /// <summary>
    /// Reads the exchanged token's claims (display only: the WebApi validates the token). It must name an actor other than
    /// its subject and belong to <paramref name="sessionId"/>.
    /// </summary>
    internal static (ActingIdentity Identity, ClaimsPrincipal Principal)? Read(string jwt, string sessionId, DateTimeOffset sessionExpiresAt)
    {
        var parts = jwt.Split('.');
        if (parts.Length < 2) return null;
        try
        {
            using var json = JsonDocument.Parse(Base64Url(parts[1]));
            var root = json.RootElement;
            string? Text(JsonElement e, string name) =>
                e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

            var sub = Text(root, "sub");
            var session = Text(root, "imp_sid");
            if (!root.TryGetProperty("act", out var act) || act.ValueKind != JsonValueKind.Object) return null;
            var actor = Text(act, "sub");
            if (string.IsNullOrEmpty(sub) || string.IsNullOrEmpty(actor) || actor == sub || session != sessionId) return null;

            var name = Text(root, "name");
            var email = Text(root, "email");
            var tenant = Text(root, "tenant");
            var roles = root.TryGetProperty("role", out var role)
                ? role.ValueKind switch
                {
                    JsonValueKind.String => [role.GetString()!],
                    JsonValueKind.Array => role.EnumerateArray().Where(r => r.ValueKind == JsonValueKind.String).Select(r => r.GetString()!).ToArray(),
                    _ => Array.Empty<string>(),
                }
                : [];

            var identity = new ClaimsIdentity("acting", UserInfo.NameClaimType, UserInfo.RoleClaimType);
            identity.AddClaim(new Claim(UserInfo.UserIdClaimType, sub));
            if (name is not null) identity.AddClaim(new Claim(UserInfo.NameClaimType, name));
            if (email is not null) identity.AddClaim(new Claim("email", email));
            if (tenant is not null) identity.AddClaim(new Claim(UserInfo.TenantClaimType, tenant));
            foreach (var r in roles) identity.AddClaim(new Claim(UserInfo.RoleClaimType, r));
            identity.AddClaim(new Claim("act", act.GetRawText()));
            identity.AddClaim(new Claim("imp_sid", sessionId));

            return (new ActingIdentity(sessionId, sub, name, email, tenant, actor, Text(act, "name"), sessionExpiresAt), new ClaimsPrincipal(identity));
        }
        catch (Exception e) when (e is JsonException or FormatException)
        {
            return null;
        }
    }

    private static byte[] Base64Url(string text)
    {
        var s = text.Replace('-', '+').Replace('_', '/');
        s = s.PadRight(s.Length + (4 - s.Length % 4) % 4, '=');
        return Convert.FromBase64String(s);
    }
}
