using soft.square.net.WebApi.Contracts.Packs;

namespace soft.square.net.WebApi.Packs;

/// <summary>The packs of a tenant seed, installed by the platform itself in the seeded tenant's scope.</summary>
internal interface ISeedPackInstaller
{
    /// <exception cref="InvalidOperationException">A pack was not installed; the message says why.</exception>
    Task InstallAsync(IReadOnlyList<ConfigurationPack> packs, CancellationToken ct);
}

/// <summary>
/// Installs each pack in order, replacing nothing: what the tenant has already is skipped and what it changed is kept.
/// The first pack that cannot be installed stops the rest (they may build on it).
/// </summary>
internal sealed class SeedPackInstaller(PackOrchestrator orchestrator, ILogger<SeedPackInstaller> log) : ISeedPackInstaller
{
    public async Task InstallAsync(IReadOnlyList<ConfigurationPack> packs, CancellationToken ct)
    {
        foreach (var pack in packs)
        {
            var report = await orchestrator.InstallAsync(pack, [], stamp: null, system: true, ct);
            if (!report.Installed)
                throw new InvalidOperationException($"Pack '{pack.Id}' v{pack.Version} was not installed: " + string.Join(" ",
                    report.Items.Where(i => i.Blocks).Take(5).Select(i => $"{i.Module} {i.Key}: {i.Detail}")));
            log.LogInformation("Installed pack {Pack} v{Version}: {Created} created, {Kept} kept", pack.Id, pack.Version,
                report.Items.Count(i => i.Action == PackActions.Create), report.Items.Count(i => i.Action == PackActions.Conflict));
        }
    }
}
