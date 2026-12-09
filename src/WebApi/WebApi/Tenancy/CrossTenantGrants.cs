using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Tenancy;

namespace soft.square.net.WebApi.Tenancy;

/// <summary>One grant: <see cref="Caller"/> may call <see cref="Capability"/> on <see cref="Server"/>. A "*" matches any tenant.</summary>
public sealed class CrossTenantGrant
{
    public string Caller { get; set; } = "";
    public string Server { get; set; } = "";
    public string Capability { get; set; } = "";
}

public sealed class CrossTenantOptions
{
    public const string Section = "Tenancy:CrossTenant";

    /// <summary>Empty by default: no tenant may call another, whatever an endpoint is marked with.</summary>
    public List<CrossTenantGrant> Grants { get; set; } = [];
}

/// <summary>The host's default <see cref="ICrossTenantGrants"/>: the <c>Tenancy:CrossTenant:Grants</c> list (empty by default).</summary>
internal sealed class ConfiguredCrossTenantGrants(IOptionsMonitor<CrossTenantOptions> options) : ICrossTenantGrants
{
    public ValueTask<bool> AllowsAsync(string callerTenantId, string serverTenantId, string capability, CancellationToken ct) =>
        ValueTask.FromResult(options.CurrentValue.Grants.Any(g =>
            Matches(g.Caller, callerTenantId) && Matches(g.Server, serverTenantId)
            && string.Equals(g.Capability, capability, StringComparison.OrdinalIgnoreCase)));

    private static bool Matches(string pattern, string id) =>
        pattern == "*" || string.Equals(pattern, id, StringComparison.OrdinalIgnoreCase);
}
