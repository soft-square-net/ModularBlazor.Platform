using System.Collections.Concurrent;
using soft.square.net.WebApi.Contracts.Files;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modularity;
using soft.square.net.WebApi.Tenancy;

namespace soft.square.net.WebApi.Providers;

/// <summary>
/// The loaded modules that register an <see cref="IFileIngestor"/>. Like <see cref="CdnPurgers"/>, only their containers are
/// kept, a module being released is forgotten first, and each call resolves the ingestor in a tenant scope of the module.
/// </summary>
internal sealed class FileIngestors(ILogger<FileIngestors> log, IServiceProvider services) : IModuleLifecycleObserver
{
    private readonly ConcurrentDictionary<string, IServiceProvider> _modules = new(StringComparer.OrdinalIgnoreCase);

    public void Loaded(string moduleId, IServiceProvider moduleServices)
    {
        if (moduleServices.GetService<IServiceProviderIsService>()?.IsService(typeof(IFileIngestor)) == true)
            _modules[moduleId] = moduleServices;
    }

    public Task ReleasingAsync(string moduleId, IServiceProvider moduleServices)
    {
        _modules.TryRemove(new KeyValuePair<string, IServiceProvider>(moduleId, moduleServices));
        return Task.CompletedTask;
    }

    /// <summary>How long one ingestor may take for one file.</summary>
    internal TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(60);

    public async Task<FileIngestResult> StoreAsync(TenantInfo tenant, FileIngestRequest request, CancellationToken ct)
    {
        var modules = _modules.OrderBy(m => m.Key, StringComparer.Ordinal).ToArray();
        if (modules.Length == 0) return new(FileIngestOutcome.NoStorage);
        FileIngestResult last = new(FileIngestOutcome.Failed);
        foreach (var (moduleId, module) in modules)
        {
            try
            {
                await using var scope = await OpenAsync(moduleId, module, tenant, ct);
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
                limit.CancelAfter(Timeout);
                var ingestor = scope.ServiceProvider.GetServices<IFileIngestor>().FirstOrDefault(i => i is not null);
                if (ingestor is null) continue;
                var file = await ingestor.StoreAsync(request, limit.Token).WaitAsync(limit.Token);
                return new(FileIngestOutcome.Done, file);
            }
            catch (FileIngestRejectedException e)
            {
                return new(FileIngestOutcome.Rejected, Problem: e.Message);
            }
            catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                log.LogWarning(e, "Module {Module} could not store a file for {Owner}", moduleId, request.Owner);
                last = new(FileIngestOutcome.Failed);
            }
        }
        return last;
    }

    public async Task<FileIngestOutcome> DeleteAsync(TenantInfo tenant, string assetId, CancellationToken ct)
    {
        var modules = _modules.ToArray();
        if (modules.Length == 0) return FileIngestOutcome.NoStorage;
        var done = await Task.WhenAll(modules.Select(async m =>
        {
            try
            {
                await using var scope = await OpenAsync(m.Key, m.Value, tenant, ct);
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
                limit.CancelAfter(Timeout);
                foreach (var ingestor in scope.ServiceProvider.GetServices<IFileIngestor>().Where(i => i is not null))
                    await ingestor.DeleteAsync(assetId, limit.Token).WaitAsync(limit.Token);
                return true;
            }
            catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                log.LogWarning(e, "Module {Module} could not delete a stored file", m.Key);
                return false;
            }
        }));
        return done.All(ok => ok) ? FileIngestOutcome.Done : FileIngestOutcome.Failed;
    }

    private async Task<AsyncServiceScope> OpenAsync(string moduleId, IServiceProvider module, TenantInfo tenant, CancellationToken ct)
    {
        if (services.GetService<ModuleTenantInitializer>() is { } initializer)
            await initializer.ReadyAsync(moduleId, tenant).WaitAsync(ct);
        return module.CreateTenantScope(tenant);
    }
}

/// <summary><see cref="IFileIngest"/> for the current scope's tenant.</summary>
internal sealed class FileIngest(FileIngestors ingestors, ITenantContext tenant) : IFileIngest
{
    public Task<FileIngestResult> StoreAsync(FileIngestRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!request.IsValid()) throw new ArgumentException("The file request is not valid.", nameof(request));
        return ingestors.StoreAsync(Current(), request, ct);
    }

    public Task<FileIngestOutcome> DeleteAsync(string assetId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(assetId) || assetId.Length > 200) throw new ArgumentException("The asset id is not valid.", nameof(assetId));
        return ingestors.DeleteAsync(Current(), assetId, ct);
    }

    private TenantInfo Current() => tenant.Tenant ?? throw new InvalidOperationException("Storing a file needs a tenant scope.");
}
