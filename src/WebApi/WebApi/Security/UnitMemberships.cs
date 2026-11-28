using System.Collections.Concurrent;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Contracts.Units;
using soft.square.net.WebApi.Modularity;
using soft.square.net.WebApi.Tenancy;

namespace soft.square.net.WebApi.Security;

/// <summary>
/// The loaded modules that register an <see cref="IUnitMembershipSource"/>. Like the live scope resolvers, only their
/// containers are kept, and a module being released is forgotten before its container is disposed; each call resolves the
/// source in a tenant scope of the module, and only data comes back.
/// </summary>
internal sealed class UnitMembershipSources(ILogger<UnitMembershipSources> log, IServiceProvider services) : IModuleLifecycleObserver
{
    private readonly ConcurrentDictionary<string, IServiceProvider> _modules = new(StringComparer.OrdinalIgnoreCase);

    public void Loaded(string moduleId, IServiceProvider moduleServices)
    {
        // Asked without creating anything.
        if (moduleServices.GetService<IServiceProviderIsService>()?.IsService(typeof(IUnitMembershipSource)) != true) return;
        _modules[moduleId] = moduleServices;
        if (_modules.Count > 1)
            log.LogWarning("Modules {Modules} all answer who belongs to a unit; nobody is a unit member until only one does",
                string.Join(", ", _modules.Keys));
    }

    public Task ReleasingAsync(string moduleId, IServiceProvider moduleServices)
    {
        _modules.TryRemove(new KeyValuePair<string, IServiceProvider>(moduleId, moduleServices));
        return Task.CompletedTask;
    }

    /// <summary>How long one question may take, the module's initialization of the tenant included.</summary>
    internal TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <returns>The one source's answer, or <paramref name="none"/> when there is no single source, it fails or it is too slow.</returns>
    public async Task<T> AskAsync<T>(TenantInfo tenant, Func<IUnitMembershipSource, CancellationToken, Task<T>> ask, T none, CancellationToken ct)
    {
        var modules = _modules.ToArray();
        if (modules.Length != 1) return none; // none, or two that might disagree: refused rather than guessed
        var (moduleId, module) = modules[0];
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(Timeout);
            // The module's database must be migrated for the tenant before it is read.
            if (services.GetService<ModuleTenantInitializer>() is { } initializer)
                await initializer.ReadyAsync(moduleId, tenant).WaitAsync(limit.Token);
            await using var scope = module.CreateTenantScope(tenant);
            return scope.ServiceProvider.GetService<IUnitMembershipSource>() is { } source
                ? await ask(source, limit.Token).WaitAsync(limit.Token)
                : none;
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            log.LogWarning(e, "Module {Module} could not say who belongs to a unit; nobody does for this call", moduleId);
            return none;
        }
    }
}

/// <summary><see cref="IUnitMemberships"/> for the current scope's tenant.</summary>
internal sealed class UnitMemberships(UnitMembershipSources sources, ITenantContext tenant) : IUnitMemberships
{
    public async Task<IReadOnlyList<MemberUnit>> MemberOfAsync(string userId, IReadOnlyCollection<string> unitIds, CancellationToken ct = default)
    {
        if (tenant.Tenant is not { } current || string.IsNullOrEmpty(userId)) return [];
        var asked = unitIds.Where(id => !string.IsNullOrEmpty(id)).ToHashSet(StringComparer.Ordinal);
        if (asked.Count == 0) return [];
        var answer = await sources.AskAsync<IReadOnlyList<MemberUnit>>(current,
            async (source, token) => [.. await source.MemberOfAsync(userId, [.. asked], token)], [], ct);
        // Only what was asked for, once each, whatever the module answers.
        return [.. answer.Where(u => u is not null && asked.Contains(u.UnitId)).DistinctBy(u => u.UnitId, StringComparer.Ordinal)];
    }

    public async Task<IReadOnlyList<string>> MembersAsync(string unitId, CancellationToken ct = default)
    {
        if (tenant.Tenant is not { } current || string.IsNullOrEmpty(unitId)) return [];
        var answer = await sources.AskAsync<IReadOnlyList<string>>(current,
            async (source, token) => [.. await source.MembersAsync(unitId, token)], [], ct);
        return [.. answer.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal)];
    }
}
