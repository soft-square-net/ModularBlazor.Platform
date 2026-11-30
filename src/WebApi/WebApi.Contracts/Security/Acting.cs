using System.Security.Claims;
using System.Text.Json;

namespace soft.square.net.WebApi.Contracts.Security;

/// <summary>
/// Impersonation ("acting as"): an admin works as another member for a limited time. The identity service issues a
/// short access token whose <c>sub</c> is the impersonated user (their rights apply everywhere) and whose
/// <see cref="Actor"/> names the person really acting (RFC 8693 §4.1), with the session in <see cref="Session"/>.
/// The host refuses such a token unless the session is active (<see cref="IActingSessionSource"/>), never lets it use a
/// blocked permission (<see cref="PermissionDefinition.BlockedWhileActing"/>), and audits every write made with it.
/// </summary>
public static class ActingClaims
{
    /// <summary>The actor claim: a JSON object, <c>{"sub":"…","name":"…"}</c>.</summary>
    public const string Actor = "act";

    /// <summary>The impersonation session the token belongs to.</summary>
    public const string Session = "imp_sid";

    /// <summary>Every permission of the impersonation module starts with this; all of them are blocked while acting.</summary>
    public const string ModulePermissionPrefix = "impersonation.";

    /// <summary>
    /// The person really acting, from the token's <see cref="Actor"/> claim; null when the caller is not impersonated.
    /// A claim that is present but unreadable gives an actor with an empty id, so it is never mistaken for "not acting".
    /// </summary>
    public static ActingActor? ActorOf(ClaimsPrincipal? user)
    {
        if (user?.FindFirst(Actor) is not { } claim) return null;
        try
        {
            using var json = JsonDocument.Parse(claim.Value);
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return new("", null);
            var sub = root.TryGetProperty("sub", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() : null;
            var name = root.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null;
            return new(sub ?? "", name);
        }
        catch (JsonException)
        {
            return new("", null);
        }
    }

    /// <summary>The token's impersonation session, or null.</summary>
    public static string? SessionOf(ClaimsPrincipal? user) => user?.FindFirst(Session)?.Value is { Length: > 0 } id ? id : null;
}

/// <summary>The person really acting behind an impersonated caller.</summary>
public sealed record ActingActor(string UserId, string? Name);

/// <summary>Is this impersonation session still active for this actor, target and tenant?</summary>
public sealed record ActingSessionQuery(string TenantId, string SessionId, string ActorId, string TargetUserId);

/// <summary>The answer: active (until <paramref name="ExpiresAt"/>) or not.</summary>
public sealed record ActingSessionStatus(bool Active, DateTimeOffset? ExpiresAt = null)
{
    public static ActingSessionStatus Inactive { get; } = new(false);
}

/// <summary>
/// One write made while acting (any request but GET, HEAD and OPTIONS), after it ran. The path never has the query
/// string; <paramref name="Endpoint"/> is the matched route's display name, if any.
/// </summary>
public sealed record ActingWrite(
    string TenantId,
    string SessionId,
    string ActorId,
    string TargetUserId,
    string Method,
    string Path,
    string? Endpoint,
    int StatusCode,
    string CorrelationId,
    DateTimeOffset At);

/// <summary>
/// Implemented by the one module that owns impersonation sessions (Module.Impersonation) and registered in its
/// container; the host finds it there, like <c>IUnitMembershipSource</c>, and asks it in a tenant scope of the module.
/// Without exactly one loaded source, every impersonated token is refused (fail closed).
/// </summary>
public interface IActingSessionSource
{
    Task<ActingSessionStatus> CheckAsync(ActingSessionQuery query, CancellationToken ct);

    Task RecordWriteAsync(ActingWrite write, CancellationToken ct);
}
