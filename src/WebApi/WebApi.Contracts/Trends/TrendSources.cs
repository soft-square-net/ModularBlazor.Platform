using soft.square.net.WebApi.Contracts.Providers;

namespace soft.square.net.WebApi.Contracts.Trends;

/// <summary>
/// A source of rising topics for topic research: the tenant's Search Console, Wikipedia page views, Google Trends, a
/// paid SEO tool. Any module may provide one: declare it as <c>new ModuleProvider(ProviderContracts.TrendSource,
/// "seo.wikipedia")</c> in the manifest and register it in the module's services (scoped). It runs in a scope of the
/// asking tenant, as the asking user when there is one.
/// </summary>
public interface ITrendSource
{
    /// <summary>The key declared in the manifest: <c>seo.search-console</c>, <c>seo.wikipedia</c>.</summary>
    string Key { get; }

    Task<IReadOnlyList<Trend>> TrendsAsync(TrendRequest request, CancellationToken ct);
}

/// <summary>What to look for. The tenant is the scope's.</summary>
/// <param name="Cultures">The languages to look in; empty means the tenant's.</param>
public sealed record TrendRequest(IReadOnlyList<string> Cultures)
{
    public const int MaxConcepts = 500;
    public const int MaxTake = 200;

    /// <summary>Only what rose since then (default: the source's own window, typically a day).</summary>
    public DateTimeOffset? Since { get; init; }

    /// <summary>Narrow to these concepts of the tenant (a source that works per concept, such as Wikipedia, asks only these).</summary>
    public IReadOnlyList<string> ConceptIds { get; init; } = [];

    /// <summary>The most topics wanted from each source.</summary>
    public int Take { get; init; } = 50;

    public bool IsValid() =>
        Cultures is { Count: <= 32 } && Cultures.All(c => c is { Length: > 0 and <= 16 } && !c.Any(char.IsWhiteSpace))
        && ConceptIds is { Count: <= MaxConcepts } && Take is > 0 and <= MaxTake;
}

/// <summary>What kind of signal a trend is.</summary>
public static class TrendSignals
{
    /// <summary>Searches for it are rising.</summary>
    public const string Rising = "rising";

    /// <summary>Many searches, and no good post of ours for them.</summary>
    public const string Gap = "gap";

    /// <summary>A sudden spike (a concept's Wikipedia page, say).</summary>
    public const string Spike = "spike";
}

/// <summary>One rising topic.</summary>
/// <param name="Topic">The topic or query, as people search for it.</param>
/// <param name="Score">How strong, from 0 to 1, comparable within one source.</param>
public sealed record Trend(string Topic, double Score)
{
    /// <summary>One of <see cref="TrendSignals"/>.</summary>
    public string Signal { get; init; } = TrendSignals.Rising;

    /// <summary>The tenant's concept it is about, when the source knows.</summary>
    public string? ConceptId { get; init; }

    public string? Culture { get; init; }

    /// <summary>Why, in words for the newsroom: "Page views ×6 since yesterday".</summary>
    public IReadOnlyList<string> Reasons { get; init; } = [];

    /// <summary>Where to see it at the source, when there is such a page.</summary>
    public string? Url { get; init; }

    public bool IsValid() => !string.IsNullOrWhiteSpace(Topic) && Score is >= 0 and <= 1;
}

/// <summary>
/// The host service that asks every trend source an active module declares (scoped; the current scope's tenant and
/// caller), at the same time. Each source's answer comes back on its own; topics that are not valid are dropped, and at
/// most <see cref="TrendRequest.Take"/> are kept per source.
/// </summary>
public interface ITrendSources
{
    /// <exception cref="ArgumentException">The request is not valid.</exception>
    Task<IReadOnlyList<ProviderAnswer<IReadOnlyList<Trend>>>> TrendsAsync(TrendRequest request, CancellationToken ct = default);
}
