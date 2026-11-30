namespace soft.square.net.ModularBlazor.Abstractions.Auth;

/// <summary>
/// Acting as another member (impersonation), owned by the host app. A module (Module.Impersonation) creates a session on
/// its own API, then calls <see cref="StartAsync"/> with its id. From then on every token the app hands out (the
/// <c>WebApi</c> and <c>Identity</c> clients, the live hub, <c>IAccessTokenProvider</c>) is a short token for the
/// impersonated user that also names the real actor, and the authentication state, <see cref="ICurrentUserService"/>,
/// permissions and menus are that user's. The host shows a banner with "Return to me" on every page.
/// <para>
/// Nothing of the other user is stored in the browser: the token lives in memory, and only the session id is kept (in
/// sessionStorage) so a reload resumes the session while the server says it is still active.
/// </para>
/// <para>
/// The host talks to the module over a fixed HTTP contract (<see cref="ImpersonationRoutes"/>), always with the signed-in
/// person's own token.
/// </para>
/// </summary>
public interface IIdentitySwitch
{
    /// <summary>The user being acted as, or null.</summary>
    ActingIdentity? Current { get; }

    /// <summary>Raised when acting starts or ends (Return, expiry, session ended elsewhere, sign-out); not on a token renewal.</summary>
    event Action? Changed;

    /// <summary>Starts acting in the session the module just created.</summary>
    Task<IdentitySwitchResult> StartAsync(string sessionId, CancellationToken ct = default);

    /// <summary>
    /// Starts acting in a session of <paramref name="tenant"/>, for a person whose own token has no tenant (a platform
    /// administrator): the host sends it as <c>X-Tenant</c> when it asks the module for tickets and ends the session.
    /// With a null tenant it is <see cref="StartAsync(string, CancellationToken)"/>. A host without tenants of its own
    /// keeps the default, which supports only that.
    /// </summary>
    Task<IdentitySwitchResult> StartAsync(string sessionId, string? tenant, CancellationToken ct = default) =>
        string.IsNullOrWhiteSpace(tenant)
            ? StartAsync(sessionId, ct)
            : throw new NotSupportedException("This host can not act in a tenant other than the signed-in person's own.");

    /// <summary>Why acting last stopped; null before it ever did. Read it in <see cref="Changed"/> once <see cref="Current"/> is null.</summary>
    ActingEndReason? LastEnd => null;

    /// <summary>Stops acting and ends the session on the server ("Return to me").</summary>
    Task ReturnAsync(CancellationToken ct = default);
}

/// <summary>The user being acted as, and who is really acting.</summary>
public sealed record ActingIdentity(
    string SessionId,
    string UserId,
    string? Name,
    string? Email,
    string? TenantId,
    string ActorId,
    string? ActorName,
    DateTimeOffset SessionExpiresAt);

/// <summary>Why acting stopped.</summary>
public enum ActingEndReason
{
    /// <summary>The person chose "Return to me".</summary>
    Returned,
    /// <summary>The session's time ran out.</summary>
    Expired,
    /// <summary>The session ended elsewhere (ended by an administrator, or refused on renewal).</summary>
    Ended,
    /// <summary>The person signed out.</summary>
    SignedOut,
}

public enum IdentitySwitchResult
{
    Started,
    /// <summary>Not signed in, or the person's own token is not available.</summary>
    NotSignedIn,
    /// <summary>The module refused a ticket: the session is unknown, ended or not this person's.</summary>
    SessionNotActive,
    /// <summary>The identity service refused the token exchange.</summary>
    ExchangeRefused,
}

/// <summary>
/// The routes the host calls on the impersonation module, through the gateway with the person's own token (never the
/// impersonated one). Versioned like an HTTP route: the module serves them as written.
/// </summary>
public static class ImpersonationRoutes
{
    /// <summary>
    /// <c>POST</c>: a one-time ticket for the token exchange, answered <c>200 {"ticket","sessionExpiresAt"}</c>; any
    /// 4xx means the session is not active for this person.
    /// </summary>
    public static string Ticket(string sessionId) => $"api/impersonation/sessions/{Uri.EscapeDataString(sessionId)}/ticket";

    /// <summary>
    /// The header naming the tenant of a session, sent on <see cref="Ticket"/> and <see cref="End"/> when the person's
    /// own token has no tenant (a platform administrator acting in a tenant).
    /// </summary>
    public const string TenantHeader = "X-Tenant";

    /// <summary><c>POST</c>: ends the session (204; 404 when it is already gone).</summary>
    public static string End(string sessionId) => $"api/impersonation/sessions/{Uri.EscapeDataString(sessionId)}/end";

    /// <summary>
    /// The extra token-request parameter that carries the ticket in the RFC 8693 exchange at the identity service's
    /// <c>connect/token</c> (subject token: the person's own access token).
    /// </summary>
    public const string TicketParameter = "impersonation_ticket";
}

/// <summary>Body of a <see cref="ImpersonationRoutes.Ticket"/> answer.</summary>
public sealed record ImpersonationTicket(string Ticket, DateTimeOffset SessionExpiresAt);
