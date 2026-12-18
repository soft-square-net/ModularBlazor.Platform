using System.Text.RegularExpressions;

namespace soft.square.net.WebApi.Contracts.Providers;

/// <summary>
/// One provider a module offers for a platform contract that many modules may provide (<see cref="ProviderContracts"/>):
/// a publish check, a keyword suggester, a trend source. Declared in <see cref="ModuleManifest.Providers"/>, so the host
/// knows it from the catalog without loading the module, and every pool can ask it: in process when the module is
/// loaded on that replica, otherwise over HTTP.
/// <para>
/// The module also registers the implementation in its own services (scoped), e.g.
/// <c>services.AddScoped&lt;IPublishCheck, SeoPublishCheck&gt;()</c>; its <c>Key</c> must be this one. A provider that
/// is registered but not declared is never asked; one that is declared but not registered is reported as not answering.
/// </para>
/// </summary>
/// <param name="Contract">One of <see cref="ProviderContracts"/> (<c>publish-check</c>, ...).</param>
/// <param name="Key">The provider's key (<see cref="ProviderContracts.IsValidKey"/>), e.g. <c>seo</c> or <c>ai.readability</c>.</param>
public sealed record ModuleProvider(string Contract, string Key);

/// <summary>The contracts a module can provide through <see cref="ModuleProvider"/>, and their rules.</summary>
public static partial class ProviderContracts
{
    /// <summary><see cref="Publishing.IPublishCheck"/>: asked before a post is published.</summary>
    public const string PublishCheck = "publish-check";

    /// <summary><see cref="Keywords.IKeywordSuggester"/>: concepts a post should carry.</summary>
    public const string KeywordSuggester = "keyword-suggester";

    /// <summary><see cref="Trends.ITrendSource"/>: rising topics, for topic research.</summary>
    public const string TrendSource = "trend-source";

    /// <summary><see cref="Packs.IConfigurationPackContributor"/>: a module's part of configuration packs.</summary>
    public const string ConfigurationPack = "configuration-pack";

    /// <summary><see cref="Security.IModuleAccessCheck"/>: whether the caller has rights a module keeps in its own data.</summary>
    public const string ModuleAccess = "module-access";

    public static IReadOnlyList<string> All { get; } = [PublishCheck, KeywordSuggester, TrendSource, ConfigurationPack, ModuleAccess];

    public const int MaxKeyLength = 64;

    public static bool IsKnown(string? contract) => contract is not null && All.Contains(contract, StringComparer.Ordinal);

    /// <summary>1 to <see cref="MaxKeyLength"/> characters: lowercase words of a-z and 0-9, joined by '.' or '-'.</summary>
    public static bool IsValidKey(string? key) => key is { Length: > 0 and <= MaxKeyLength } && Key().IsMatch(key);

    /// <summary>The route a module's provider is served at, under the module's prefix: <c>providers/{contract}/{key}</c>.</summary>
    public static string Path(string contract, string key) => $"providers/{contract}/{key}";

    [GeneratedRegex("^[a-z0-9]+(?:[.-][a-z0-9]+)*$")]
    private static partial Regex Key();
}

/// <summary>
/// What one provider answered. Exactly one of <see cref="Result"/> and <see cref="Problem"/> is set: a provider that is
/// not loaded anywhere reachable, fails, refuses the caller or is too slow did not answer, and <see cref="Problem"/> says
/// why in words for people (the desk shows it).
/// </summary>
/// <param name="Module">The module that declares the provider.</param>
/// <param name="Key">The provider's key.</param>
public sealed record ProviderAnswer<T>(string Module, string Key) where T : class
{
    public T? Result { get; init; }

    public string? Problem { get; init; }

    public bool Answered => Result is not null;
}
