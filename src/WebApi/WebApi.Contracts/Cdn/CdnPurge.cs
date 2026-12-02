namespace soft.square.net.WebApi.Contracts.Cdn;

/// <summary>
/// Purges a CDN's cache by cache tag (Cloudflare, Fastly, Azure Front Door). Implemented by a runtime module and
/// registered in that module's own services (scoped); the host resolves it from the module's container, in a tenant
/// scope, for each purge. Without one, nothing is purged: the platform's default is no CDN.
/// <para>
/// Unlike publish checks, a purger is never asked over HTTP: the module that provides it must be loaded in every pool
/// that purges (Site's). Several loaded purgers (two CDNs) are all asked.
/// </para>
/// </summary>
public interface ICdnPurger
{
    /// <summary>Purges every cached answer that carries one of the tags. Throws when the CDN refuses or fails.</summary>
    Task PurgeAsync(CdnPurgeRequest request, CancellationToken ct);
}

/// <summary>What to purge, for the scope's tenant.</summary>
/// <param name="Tags">Cache tags (<see cref="CdnTags.IsValid"/>): <c>post-42</c>, <c>section-sport</c>.</param>
public sealed record CdnPurgeRequest(IReadOnlyList<string> Tags)
{
    /// <summary>
    /// A hard purge (a takedown): the CDN must drop the copies, not mark them stale, so they are never served again, even
    /// when the origin fails.
    /// </summary>
    public bool Hard { get; init; }
}

public static class CdnTags
{
    public const int MaxTags = 500;
    public const int MaxLength = 128;

    /// <summary>1 to <see cref="MaxLength"/> visible ASCII characters, without spaces or commas (header-safe).</summary>
    public static bool IsValid(string? tag) =>
        tag is { Length: > 0 and <= MaxLength } && tag.All(c => c is > ' ' and < (char)127 && c != ',');
}

/// <summary>What became of a purge.</summary>
public enum CdnPurgeOutcome
{
    /// <summary>No purger is loaded here: there is no CDN to purge (the default).</summary>
    NoCdn,

    /// <summary>Every loaded purger purged.</summary>
    Purged,

    /// <summary>At least one purger failed or was too slow; the caller retries (a takedown must).</summary>
    Failed
}

/// <summary>
/// The host service over the loaded <see cref="ICdnPurger"/>s (scoped; the current scope's tenant). It never throws for
/// a purger's sake: failures are <see cref="CdnPurgeOutcome.Failed"/>, and without a purger it does nothing.
/// </summary>
public interface ICdnCache
{
    /// <exception cref="ArgumentException">No tags, more than <see cref="CdnTags.MaxTags"/>, or one that is not valid.</exception>
    Task<CdnPurgeOutcome> PurgeAsync(CdnPurgeRequest request, CancellationToken ct = default);
}
