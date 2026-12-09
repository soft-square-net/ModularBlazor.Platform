using System.Text.Json;

namespace soft.square.net.WebApi.Identity.Server.Auth;

/// <summary>
/// Tenant-bound service tokens. A service client's token has no tenant (each call names one with X-Tenant, and only the
/// grants the client holds in that tenant apply). A background job of tenant B that has to call a <em>cross-tenant</em>
/// endpoint of tenant A (see CrossTenantMetadata in the host) needs a token that says it comes from B, and only a token
/// with a <c>tenant</c> claim does. This is how a client asks for one, and why it is not wider than the plain token:
/// <list type="bullet">
/// <item>The client asks with the <c>tenant</c> parameter on the client-credentials request. Without it nothing changes.</item>
/// <item>The tenant must be listed in the client's own <c>BoundTenants</c> (<c>Identity:ServiceClients</c>, stored as the
/// application property <see cref="Property"/>), a list of exact tenant ids: never "*", and never set for a client made in
/// the admin UI. A client with no list is refused, so no client gets this by accident.</item>
/// <item>The token is then <em>narrower</em> than the plain one: the host refuses a token for tenant B on any other tenant
/// except through a cross-tenant endpoint, and that needs a grant (<c>Tenancy:CrossTenant:Grants</c>) from B to the server tenant,
/// and in the server tenant the caller holds no permissions at all (it is authorized by the module's own data).</item>
/// <item>Only with the <c>api</c> scope: the admin, impersonation and members tokens are for their one service.</item>
/// </list>
/// </summary>
public static class ServiceTenantBinding
{
    /// <summary>The application property that holds the client's allowed tenants (a JSON array of ids).</summary>
    public const string Property = "bound_tenants";

    public static JsonElement ToProperty(IEnumerable<string> tenants) =>
        JsonSerializer.SerializeToElement(Normalize(tenants));

    public static IReadOnlyList<string> Allowed(IReadOnlyDictionary<string, JsonElement> properties) =>
        properties.TryGetValue(Property, out var value) && value.ValueKind == JsonValueKind.Array
            ? [.. value.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!.Trim().ToLowerInvariant()).Where(t => t.Length > 0).Distinct()]
            : [];

    /// <summary>The ids as stored: trimmed, lower case, each once, and no wildcard.</summary>
    public static IReadOnlyList<string> Normalize(IEnumerable<string>? tenants) =>
        [.. (tenants ?? []).Select(t => t?.Trim().ToLowerInvariant() ?? "").Where(t => t.Length > 0 && t != "*").Distinct()];

    /// <summary>Null when the client may have a token for <paramref name="tenant"/>; else why not.</summary>
    public static string? Refusal(string tenant, IReadOnlyList<string> allowed, IReadOnlyCollection<string> scopes)
    {
        if (scopes.Any(s => s != IdentityClaims.ApiScope)) return $"A tenant-bound token is only issued for the '{IdentityClaims.ApiScope}' scope.";
        if (allowed.Count == 0) return "This client may not ask for a tenant-bound token.";
        return allowed.Contains(tenant.Trim().ToLowerInvariant(), StringComparer.Ordinal)
            ? null
            : $"This client may not ask for a token bound to tenant '{tenant}'.";
    }
}
