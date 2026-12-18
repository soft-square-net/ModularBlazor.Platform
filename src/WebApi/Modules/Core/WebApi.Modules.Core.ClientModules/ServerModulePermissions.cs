using Microsoft.Extensions.Logging;
using soft.square.net.WebApi.Contracts.Security;

namespace soft.square.net.WebApi.Modules.Core.ClientModules;

/// <summary>
/// The permissions each installed server module declares (the host's permission catalog): what says whether a client
/// module's menu is of any use to a user. The catalog reads the module store under its lock, so it is read at most every
/// half minute; a module installed since shows in the menus' rules by then.
/// </summary>
internal sealed class ServerModulePermissions(IPermissionCatalog catalog, TimeProvider clock, ILogger<ServerModulePermissions> log)
{
    private static readonly TimeSpan Refresh = TimeSpan.FromSeconds(30);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile Snapshot _last = new([], DateTimeOffset.MinValue);

    /// <summary>The installed modules' sets; the platform's own (the pseudo-module "platform") is no module's.</summary>
    public async Task<IReadOnlyList<ModulePermissionSet>> ListAsync(CancellationToken ct)
    {
        if (Fresh(_last)) return _last.Modules;
        await _gate.WaitAsync(ct);
        try
        {
            if (Fresh(_last)) return _last.Modules;
            try
            {
                _last = new([.. (await catalog.ListAsync(ct)).Where(s => s.ModuleId != "platform")], clock.GetUtcNow());
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // Keep the last list (at first none: the menus then follow only what they name) and read again next time.
                log.LogWarning(e, "The permission catalog could not be read for the client menus");
            }
            return _last.Modules;
        }
        finally { _gate.Release(); }
    }

    private bool Fresh(Snapshot last) => clock.GetUtcNow() - last.ReadAt < Refresh;

    private sealed record Snapshot(IReadOnlyList<ModulePermissionSet> Modules, DateTimeOffset ReadAt);
}
