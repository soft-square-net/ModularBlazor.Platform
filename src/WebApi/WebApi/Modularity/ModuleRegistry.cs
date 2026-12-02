using System.Text.Json;
using System.Text.Json.Serialization;

namespace soft.square.net.WebApi.Modularity;

[JsonConverter(typeof(JsonStringEnumConverter<ModuleState>))]
public enum ModuleState
{
    /// <summary>Package stored and manifest registered; nothing loaded.</summary>
    Installed,
    /// <summary>Desired state: loaded, services built, routes live. Restored on startup.</summary>
    Active,
    /// <summary>Routes removed; the assembly may still be loaded until it is unloaded.</summary>
    Inactive
}

/// <summary>One row of the module store. Stand-in for the modules schema table (Catalog) in the real host.</summary>
public sealed class ModuleRecord
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Version { get; init; }
    public required string RoutePrefix { get; init; }
    public string? Description { get; init; }

    /// <summary>File name of the assembly that holds the IRuntimeModule, relative to the package folder.</summary>
    public required string EntryAssembly { get; init; }

    public Dictionary<string, string?> Settings { get; set; } = new();
    public ModuleState DesiredState { get; set; }
    public DateTimeOffset InstalledAt { get; init; }

    /// <summary>
    /// Core module: shipped with the WebApi release (CoreModules folder) and seeded into the catalog on startup.
    /// It can be deactivated, unloaded and configured, but not uninstalled or replaced by an upload.
    /// </summary>
    public bool Core { get; init; }

    /// <summary>Content hash of the shipped core package; a different hash on startup re-seeds the module.</summary>
    public string? PackageHash { get; init; }

    /// <summary>Permissions the manifest declares (the permission catalog).</summary>
    public List<Contracts.Security.PermissionDefinition> Permissions { get; init; } = [];

    /// <summary>The live topic kinds the manifest declares: the live hub authorizes subscriptions from them.</summary>
    public List<Contracts.Live.LiveTopic> LiveTopics { get; init; } = [];

    /// <summary>The manifest's work-item types (pages and closed states), for <c>IWorkItemTypeCatalog</c>.</summary>
    public List<Contracts.WorkItems.WorkItemTypeDefinition> WorkItemTypes { get; init; } = [];

    /// <summary>From the manifest: false refuses unload/uninstall (409) and defers swaps to the next restart.</summary>
    public bool HotUnload { get; init; } = true;

    /// <summary>The module's lookups (metadata only), read when it was installed: the lookup catalog.</summary>
    public List<Contracts.Lookups.LookupDescriptor> Lookups { get; init; } = [];

    /// <summary>The providers the manifest declares (publish checks, keyword suggesters, trend sources): who to ask.</summary>
    public List<Contracts.Providers.ModuleProvider> Providers { get; init; } = [];

    /// <summary>Integration event patterns the manifest subscribes to; the pool's queue is bound to them.</summary>
    public List<string> Subscriptions { get; init; } = [];

    /// <summary>
    /// The manifest's workflow declaration, checked at install; a copy made of host types only. Null: the module offers
    /// nothing to workflows (also for a module installed before the catalog kept this, until it is installed again).
    /// </summary>
    public Contracts.Workflows.ModuleWorkflows? Workflows { get; init; }

    /// <summary>
    /// What the pools that run the module found wrong with their configuration of it (module <c>elsa</c>: its host-only
    /// keys). Written by those pools, so every pool's admin API shows it; empty when there is nothing to fix.
    /// </summary>
    public List<ModuleSetupProblem> SetupProblems { get; set; } = [];
}

/// <summary>One thing an operator must fix before the module works in <paramref name="Pool"/>. Never holds a value.</summary>
/// <param name="Key">The configuration key, as in <c>Elsa:IdentityAuthority</c>.</param>
/// <param name="Code"><see cref="Missing"/>, <see cref="Invalid"/> or <see cref="IgnoredSetting"/>, for a client's own wording.</param>
public sealed record ModuleSetupProblem(string Pool, string Key, string Code, string Message)
{
    public const string Missing = "host-key-missing";
    public const string Invalid = "host-key-invalid";
    public const string IgnoredSetting = "setting-ignored";
}

/// <summary>A module as seen by the replica that answered.</summary>
public sealed record ModuleStatus(ModuleRecord Module, string Pool, string Instance, bool EnabledInPool, bool Loaded, IReadOnlyList<string> Routes)
{
    /// <summary>Version of the copy loaded on this replica; differs from Module.Version while a restart is pending.</summary>
    public string? LoadedVersion { get; init; }

    /// <summary>HotUnload = false and the catalog asks for a change this replica only applies on its next restart.</summary>
    public bool RestartRequired { get; init; }

    /// <summary>The loaded copy's hosted services: state and last error.</summary>
    public IReadOnlyList<HostedServiceStatus> HostedServices { get; init; } = [];
}

/// <summary>What a sync did on this replica.</summary>
public sealed class SyncResult
{
    public Dictionary<string, UnloadResult> Unloaded { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, Exception> Errors { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Copies released by the sync whose load contexts are waited on after it (see ModuleRuntime.SyncAsync).</summary>
    internal List<ReleasedCopy> Released { get; } = [];

    /// <summary>The catalog as the sync saw it (for <see cref="IModuleCatalogObserver"/>s).</summary>
    internal List<ModuleRecord> Catalog { get; } = [];
}

/// <summary>A released module copy: only a weak reference to its load context, so holding this never keeps it alive.</summary>
internal sealed record ReleasedCopy(string Id, string Version, WeakReference Context, string? StopNote);

public sealed record UnloadResult(string Id, bool Unloaded, int GcPasses, string? Note);

/// <summary>
/// Persists the module records as JSON next to the packages. Shared by every replica of every pool (stand-in for the
/// modules table), so reads and writes happen under <see cref="LockAsync"/>, a cross-process lock file.
/// </summary>
internal sealed class ModuleRegistryStore(string path)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public async Task<IDisposable> LockAsync(CancellationToken ct)
    {
        var lockPath = path + ".lock";
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            }
            catch (IOException) when (attempt < 400) // ~10 s
            {
                await Task.Delay(25, ct);
            }
            catch (UnauthorizedAccessException) when (attempt < 400) // the previous holder is deleting the file
            {
                await Task.Delay(25, ct);
            }
        }
    }

    public IEnumerable<ModuleRecord> Load() =>
        File.Exists(path) ? JsonSerializer.Deserialize<List<ModuleRecord>>(File.ReadAllText(path), Json) ?? [] : [];

    public void Save(IEnumerable<ModuleRecord> records)
    {
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(records.OrderBy(r => r.Id).ToList(), Json));
        File.Move(temp, path, overwrite: true);
    }
}

public sealed class ModuleException(string message, int statusCode = StatusCodes.Status400BadRequest) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}
