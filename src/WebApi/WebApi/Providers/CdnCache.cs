using System.Collections.Concurrent;
using soft.square.net.WebApi.Contracts.Cdn;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modularity;
using soft.square.net.WebApi.Tenancy;

namespace soft.square.net.WebApi.Providers;

/// <summary>
/// The loaded modules that register an <see cref="ICdnPurger"/>. Like the unit membership sources, only their containers
/// are kept, and a module being released is forgotten before its container is disposed; each purge resolves the purger
/// in a tenant scope of the module.
/// </summary>
internal sealed class CdnPurgers(ILogger<CdnPurgers> log, IServiceProvider services) : IModuleLifecycleObserver
{
    private readonly ConcurrentDictionary<string, IServiceProvider> _modules = new(StringComparer.OrdinalIgnoreCase);

    public void Loaded(string moduleId, IServiceProvider moduleServices)
    {
        // Asked without creating anything. The host registers no purger, so only a module's own counts.
        if (moduleServices.GetService<IServiceProviderIsService>()?.IsService(typeof(ICdnPurger)) == true)
            _modules[moduleId] = moduleServices;
    }

    public Task ReleasingAsync(string moduleId, IServiceProvider moduleServices)
    {
        _modules.TryRemove(new KeyValuePair<string, IServiceProvider>(moduleId, moduleServices));
        return Task.CompletedTask;
    }

    /// <summary>How long one purger may take.</summary>
    internal TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(20);

    public async Task<CdnPurgeOutcome> PurgeAsync(TenantInfo tenant, CdnPurgeRequest request, CancellationToken ct)
    {
        var modules = _modules.ToArray();
        if (modules.Length == 0) return CdnPurgeOutcome.NoCdn;
        var done = await Task.WhenAll(modules.Select(m => PurgeOneAsync(m.Key, m.Value, tenant, request, ct)));
        return done.All(ok => ok) ? CdnPurgeOutcome.Purged : CdnPurgeOutcome.Failed;
    }

    private async Task<bool> PurgeOneAsync(string moduleId, IServiceProvider module, TenantInfo tenant, CdnPurgeRequest request, CancellationToken ct)
    {
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(Timeout);
            if (services.GetService<ModuleTenantInitializer>() is { } initializer)
                await initializer.ReadyAsync(moduleId, tenant).WaitAsync(limit.Token);
            await using var scope = module.CreateTenantScope(tenant);
            var purgers = scope.ServiceProvider.GetServices<ICdnPurger>().Where(p => p is not null).ToArray();
            foreach (var purger in purgers) await purger.PurgeAsync(request, limit.Token).WaitAsync(limit.Token);
            return true;
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            log.LogWarning(e, "Module {Module} could not purge the CDN (hard: {Hard}, {Count} tags)", moduleId, request.Hard, request.Tags.Count);
            return false;
        }
    }
}

/// <summary><see cref="ICdnCache"/> for the current scope's tenant.</summary>
internal sealed class CdnCache(CdnPurgers purgers, ITenantContext tenant) : ICdnCache
{
    public Task<CdnPurgeOutcome> PurgeAsync(CdnPurgeRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Tags is not { Count: > 0 and <= CdnTags.MaxTags })
            throw new ArgumentException($"Purge 1 to {CdnTags.MaxTags} tags at a time.", nameof(request));
        if (request.Tags.FirstOrDefault(t => !CdnTags.IsValid(t)) is { } wrong)
            throw new ArgumentException($"'{wrong}' is not a cache tag.", nameof(request));
        if (tenant.Tenant is not { } current)
            throw new InvalidOperationException("A CDN purge needs a tenant scope.");
        var clean = request with { Tags = [.. request.Tags.Distinct(StringComparer.Ordinal)] };
        return purgers.PurgeAsync(current, clean, ct);
    }
}
