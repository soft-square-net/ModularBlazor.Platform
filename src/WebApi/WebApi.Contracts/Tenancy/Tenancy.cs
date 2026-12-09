using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace soft.square.net.WebApi.Contracts.Tenancy;

/// <summary>Names shared by the host, the gateway, the identity service and the modules.</summary>
public static class TenancyNames
{
    /// <summary>Request header that names the tenant (API clients, the lab, service-to-service calls).</summary>
    public const string Header = "X-Tenant";

    /// <summary>Access-token claim holding the one tenant the token was issued for (see the auth design).</summary>
    public const string Claim = "tenant";

    /// <summary>Message header (broker) that carries the tenant of a message.</summary>
    public const string MessageHeader = "tenant";
}

[JsonConverter(typeof(JsonStringEnumConverter<TenantStatus>))]
public enum TenantStatus { Active, Suspended }

/// <summary>
/// A tenant as the platform sees it. The connection details name a server (a connection string name in the host's
/// configuration) and a database on it: no secrets are stored with the tenant.
/// </summary>
public sealed record TenantInfo(string Id, string Name, TenantStatus Status, IReadOnlyList<string> Hosts, string DatabaseServer, string DatabaseName)
{
    public bool IsActive => Status == TenantStatus.Active;
}

/// <summary>
/// The tenant of the current request (resolved by the host for every request) or of the current tenant scope
/// (<see cref="TenantScopeExtensions.CreateTenantScope"/>). Scoped; inject it into any module service.
/// </summary>
public interface ITenantContext
{
    TenantInfo? Tenant { get; }

    /// <summary>
    /// How the tenant was found: "header", "host", "claim" or "scope". With a <see cref="ForeignTenantId"/>, where that id
    /// came from: "claim" (the caller's token was issued for it) or "header" (the request only named it).
    /// </summary>
    string? ResolvedBy { get; }

    bool IsResolved => Tenant is not null;

    /// <summary>
    /// A tenant this deployment does not know, named by the caller's token or the <c>X-Tenant</c> header on an endpoint
    /// marked <see cref="TenantOptionalMetadata"/>: the caller comes from another deployment's tenant (for example a
    /// central service called through another deployment's gateway). <see cref="Tenant"/> is null and the request runs
    /// like a platform-level call, but it is not a plain no-tenant caller: <c>IAccessScopes</c> gives it no grants and no
    /// platform-role permissions here, so authorize it from the module's own data. Trust the id as the caller's tenant
    /// only when <see cref="ResolvedBy"/> is "claim". Null for every other request.
    /// </summary>
    string? ForeignTenantId => null;

    /// <summary>The caller comes from a tenant this deployment does not know (see <see cref="ForeignTenantId"/>).</summary>
    bool IsForeign => ForeignTenantId is not null;

    /// <summary>
    /// The tenant the caller's token was issued for, when it is a tenant this deployment knows, differs from
    /// <see cref="Tenant"/> (the tenant the request is for) and the endpoint is marked <see cref="CrossTenantMetadata"/> with
    /// a grant that allows it (<see cref="ICrossTenantGrants"/>). Null for every other request. The caller holds nothing in
    /// <see cref="Tenant"/>: <c>IAccessScopes</c> gives it no grants and no platform-role permissions, so the endpoint
    /// authorizes it from the module's own data (an agreement, a link) and from the grant's capability.
    /// </summary>
    string? CallerTenantId => null;

    /// <summary>The caller comes from another tenant of this deployment (see <see cref="CallerTenantId"/>).</summary>
    bool IsCrossTenant => CallerTenantId is not null;

    string? TenantId => Tenant?.Id;

    /// <summary>The tenant, or an exception for code that cannot run without one.</summary>
    TenantInfo Required => Tenant ?? throw new InvalidOperationException("This operation needs a tenant, and none was resolved for the current scope.");
}

/// <summary>Sets the tenant of a scope that is not a request (a message, a job). Used by <see cref="TenantScopeExtensions"/>.</summary>
public interface ITenantScopeInitializer
{
    void Use(TenantInfo tenant, string resolvedBy);
}

/// <summary>
/// The platform's tenants, as every replica sees them: read from the tenant store, cached in memory and refreshed when
/// any replica reports a change (broker topic "tenants.changed").
/// </summary>
/// <serves>Tenant resolution on every request, tenant scopes (<see cref="TenantScopeExtensions"/>), jobs that loop over all tenants and the tenant admin endpoints.</serves>
/// <note>Reads are served from memory and never hit the database; after writing to the tenant store call <see cref="NotifyChangedAsync"/>, or other replicas keep the old data.</note>
public interface ITenantDirectory
{
    /// <summary>Every tenant this deployment knows, active or suspended.</summary>
    /// <note>Check <see cref="TenantInfo.IsActive"/> before doing work for a tenant.</note>
    IReadOnlyCollection<TenantInfo> All { get; }

    /// <summary>The tenant with this id, or null when the deployment does not know it.</summary>
    /// <note>A null result on a request that names a tenant means a foreign tenant (see <see cref="ITenantContext.ForeignTenantId"/>).</note>
    TenantInfo? Find(string id);

    /// <summary>The tenant that owns this host name (one of its <see cref="TenantInfo.Hosts"/>), or null.</summary>
    /// <serves>Host-based tenant resolution: a request sent to one of a tenant's host names.</serves>
    TenantInfo? FindByHost(string host);

    /// <summary>Reloads this replica and tells every other one to do the same. Call after writing to the tenant store.</summary>
    Task NotifyChangedAsync(string tenantId, CancellationToken ct);
}

/// <summary>
/// Runs once for each active tenant after the module is loaded on a replica, and again whenever a tenant is added or
/// re-activated (database migrations, seeding). The host awaits it before the module serves that tenant.
/// </summary>
public interface ITenantInitializer
{
    Task InitializeAsync(TenantInfo tenant, CancellationToken ct);
}

/// <summary>Runs once after the module is loaded on a replica, before its tenant initializers (cancelled on unload).</summary>
public interface IModuleActivation
{
    Task ActivatedAsync(CancellationToken ct);
}

/// <summary>
/// Endpoint metadata: the endpoint also works without a tenant (platform-level endpoints). Runtime-module endpoints
/// require a tenant unless they carry this. A tenant named in the request that this deployment knows must be active
/// (403 otherwise); one it does not know is a foreign tenant: the request runs without a tenant and
/// <see cref="ITenantContext.ForeignTenantId"/> names it.
/// </summary>
public sealed class TenantOptionalMetadata
{
    public static TenantOptionalMetadata Instance { get; } = new();
}

/// <summary>
/// Endpoint metadata: a caller from <em>another</em> tenant of this deployment may call the endpoint, when a grant allows it.
/// The request's tenant (the <c>X-Tenant</c> header or host) is the tenant that serves it; the token's <c>tenant</c> claim
/// is the caller's tenant (<see cref="ITenantContext.CallerTenantId"/>). Without this metadata a token for one tenant is
/// refused (403) on another tenant's request, as always. With it, the call is accepted only when
/// <see cref="ICrossTenantGrants"/> allows <paramref name="Capability"/> from the caller's tenant to the request's tenant;
/// there are no grants by default, so marking an endpoint opens nothing until a deployment grants it.
/// </summary>
/// <param name="Capability">What the endpoint is for, for example <c>archive.deposit</c>: the grant names it.</param>
public sealed record CrossTenantMetadata(string Capability);

/// <summary>
/// Which tenants may call which cross-tenant capability of which tenant. The host's default reads
/// <c>Tenancy:CrossTenant:Grants</c> (empty: nothing is allowed); a module that knows the agreements (Organization's tenant
/// links) can register its own implementation before the host's.
/// </summary>
public interface ICrossTenantGrants
{
    /// <summary>Whether a token of <paramref name="callerTenantId"/> may call <paramref name="capability"/> on <paramref name="serverTenantId"/>.</summary>
    ValueTask<bool> AllowsAsync(string callerTenantId, string serverTenantId, string capability, CancellationToken ct);
}

public static class TenantEndpointExtensions
{
    /// <summary>Lets callers from other tenants of this deployment in, when a grant allows it (see <see cref="CrossTenantMetadata"/>).</summary>
    public static TBuilder CrossTenant<TBuilder>(this TBuilder builder, string capability) where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new CrossTenantMetadata(capability));

    /// <summary>Lets the endpoint run without a tenant (see <see cref="TenantOptionalMetadata"/>).</summary>
    public static TBuilder TenantOptional<TBuilder>(this TBuilder builder) where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(TenantOptionalMetadata.Instance);
}

public static class TenantScopeExtensions
{
    /// <summary>
    /// A service scope bound to <paramref name="tenant"/>, for work outside a request (a consumer handling a message
    /// with a tenant header, a job looping over <see cref="ITenantDirectory.All"/>). Called on a module's provider it
    /// is a module scope, so the module's own services resolve.
    /// </summary>
    public static AsyncServiceScope CreateTenantScope(this IServiceProvider services, TenantInfo tenant)
    {
        var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantScopeInitializer>().Use(tenant, "scope");
        return scope;
    }

    /// <inheritdoc cref="CreateTenantScope(IServiceProvider, TenantInfo)"/>
    public static AsyncServiceScope CreateTenantScope(this IServiceProvider services, string tenantId)
    {
        var tenant = services.GetRequiredService<ITenantDirectory>().Find(tenantId)
                     ?? throw new InvalidOperationException($"Unknown tenant '{tenantId}'.");
        return services.CreateTenantScope(tenant);
    }
}
