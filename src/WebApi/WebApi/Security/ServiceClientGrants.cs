using System.Collections.Concurrent;
using soft.square.net.WebApi.Contracts;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;

namespace soft.square.net.WebApi.Security;

/// <summary>A module's service client as this replica loaded it: plain strings only, nothing of the module.</summary>
/// <param name="ClientId">Null when the module's client-id setting is empty: nothing is granted.</param>
internal sealed record ModuleServiceClient(string ModuleId, string? ClientId, IReadOnlyList<string> Permissions, string Scope)
{
    /// <summary>From the manifest's declaration and the module's effective settings; null when the module declares none.</summary>
    public static ModuleServiceClient? From(string moduleId, ServiceClientRights? rights, Func<string, string?> setting)
    {
        if (rights is null) return null;
        var clientId = setting(rights.ClientIdSetting)?.Trim();
        return new ModuleServiceClient(moduleId, string.IsNullOrEmpty(clientId) ? null : clientId,
            rights.Permissions.Select(p => p.Trim()).Distinct(StringComparer.Ordinal).ToArray(), rights.Scope.Trim());
    }

    /// <summary>Refuses a declaration the host could not grant (checked at install and when the module loads).</summary>
    public static void Validate(ServiceClientRights? rights)
    {
        if (rights is null) return;
        if (string.IsNullOrWhiteSpace(rights.ClientIdSetting))
            throw new ArgumentException("ServiceClient.ClientIdSetting names the module setting that holds the client id; it is blank.");
        if (rights.Permissions is null || rights.Permissions.Count == 0 || rights.Permissions.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException("ServiceClient.Permissions needs at least one permission, and no blank ones.");
        if (rights.Permissions.FirstOrDefault(PlatformPermissions.IsPlatform) is { } platform)
            throw new ArgumentException($"ServiceClient.Permissions: '{platform}' is a platform permission; it is never granted to a service client.");
        if (string.IsNullOrWhiteSpace(rights.Scope))
            throw new ArgumentException("ServiceClient.Scope is blank; leave it out for tenant-wide grants.");
    }
}

/// <summary>
/// Grants each loaded module's service client (<see cref="ModuleManifest.ServiceClient"/>) its rights per tenant, and takes
/// them away again. The grants are ordinary ones with the source <c>module:{id}</c>, so they show in the grant list; each
/// write makes the tenant's grants of that source exactly the declared set (missing ones added, others revoked), so
/// running it again, on every replica or after a settings change, is safe.
/// </summary>
internal sealed class ServiceClientGrants(IServiceProvider services, ILogger<ServiceClientGrants> log)
{
    private readonly ConcurrentDictionary<string, ModuleServiceClient> _clients = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Called when a copy of the module is loaded on this replica, before its tenants are initialized.</summary>
    public void Loaded(ModuleServiceClient? client, string moduleId)
    {
        if (client is null) _clients.TryRemove(moduleId, out _);
        else _clients[moduleId] = client;
    }

    /// <summary>
    /// Makes the module's grants in <paramref name="tenant"/> what it declares now. A module that declares no client has
    /// none, and grants left from an earlier version are revoked.
    /// </summary>
    public async Task ApplyAsync(string moduleId, TenantInfo tenant, CancellationToken ct)
    {
        _clients.TryGetValue(moduleId, out var client);
        IReadOnlyList<NewGrant> wanted = client?.ClientId is { } clientId
            ? [.. client.Permissions.Select(p => new NewGrant(clientId, p, client.Scope))]
            : [];
        await SyncAsync(moduleId, tenant, wanted, ct);
    }

    /// <summary>Revokes the module's grants in every tenant (deactivated, unloaded or uninstalled everywhere).</summary>
    public async Task RemoveAsync(string moduleId, CancellationToken ct)
    {
        _clients.TryRemove(moduleId, out _);
        var directory = services.GetService<ITenantDirectory>();
        if (directory is null) return;
        foreach (var tenant in directory.All)
        {
            try { await SyncAsync(moduleId, tenant, [], ct); }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                log.LogWarning(e, "The service-client grants of module {Module} in tenant {Tenant} could not be revoked", moduleId, tenant.Id);
            }
        }
    }

    private async Task SyncAsync(string moduleId, TenantInfo tenant, IReadOnlyList<NewGrant> wanted, CancellationToken ct)
    {
        var source = GrantSources.Module(moduleId);
        await using var scope = services.CreateTenantScope(tenant);
        var store = scope.ServiceProvider.GetRequiredService<IGrantStore>();
        var held = await store.ListAsync(source: source, ct: ct);
        var kept = new HashSet<(string, string, string)>();
        foreach (var grant in held.OrderBy(g => g.CreatedAt)) // the oldest copy is the one kept
        {
            var key = (grant.UserId, grant.Permission, grant.Scope);
            // Wanted and not seen yet: keep it. A second copy (two replicas at once), or one no longer wanted: revoke.
            if (grant.ValidFrom is null && grant.ValidTo is null && wanted.Any(w => (w.UserId, w.Permission, w.Scope) == key) && kept.Add(key))
                continue;
            await store.RevokeAsync(grant.Id, ct);
            log.LogInformation("Revoked {Permission} ({Scope}) of {Client}, service client of module {Module}, in {Tenant}.",
                grant.Permission, grant.Scope, grant.UserId, moduleId, tenant.Id);
        }
        foreach (var grant in wanted.Where(w => !kept.Contains((w.UserId, w.Permission, w.Scope))))
        {
            await store.AddAsync(grant, source, ct);
            log.LogInformation("Granted {Permission} ({Scope}) to {Client}, service client of module {Module}, in {Tenant}.",
                grant.Permission, grant.Scope, grant.UserId, moduleId, tenant.Id);
        }
    }
}
