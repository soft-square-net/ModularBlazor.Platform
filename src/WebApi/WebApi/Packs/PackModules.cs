using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Packs;
using soft.square.net.WebApi.Contracts.Providers;
using soft.square.net.WebApi.Providers;

namespace soft.square.net.WebApi.Packs;

/// <summary>The modules that take part in configuration packs, as the orchestrator asks them.</summary>
internal interface IPackModules
{
    /// <summary>The ids of the active modules that declare a pack contributor.</summary>
    Task<IReadOnlyList<string>> ListAsync(CancellationToken ct);

    /// <summary>One operation of one module's contributor; the problem says why it did not answer.</summary>
    Task<(PackResponse? Response, string? Problem)> AskAsync(string module, PackOperation operation, CancellationToken ct);
}

/// <summary>The contributors through the platform's provider calls: in process, or over HTTP in another pool.</summary>
internal sealed class PackModules(ModuleProviders providers, IOptions<ProviderOptions> options) : IPackModules
{
    // The key of a pack contributor is its module id: a module declares one, for itself.
    private async Task<IReadOnlyList<DeclaredProvider>> DeclaredAsync(CancellationToken ct) =>
    [
        .. (await providers.DeclaredAsync(ProviderContracts.ConfigurationPack, ct))
            .Where(p => string.Equals(p.Key, p.ModuleId, StringComparison.OrdinalIgnoreCase))
    ];

    public async Task<IReadOnlyList<string>> ListAsync(CancellationToken ct) =>
        [.. (await DeclaredAsync(ct)).Select(p => p.ModuleId).Order(StringComparer.Ordinal)];

    public async Task<(PackResponse? Response, string? Problem)> AskAsync(string module, PackOperation operation, CancellationToken ct)
    {
        var declared = (await DeclaredAsync(ct)).FirstOrDefault(p => string.Equals(p.ModuleId, module, StringComparison.OrdinalIgnoreCase));
        if (declared is null) return (null, "It is not installed and active, or takes no part in configuration packs.");
        var answer = await providers.AskOneAsync(ProviderContract.ConfigurationPack, declared, operation, options.Value.PackTimeout, ct);
        return (answer.Result, answer.Problem);
    }
}
