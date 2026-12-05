using soft.square.net.WebApi.Contracts.Providers;

namespace soft.square.net.WebApi.Contracts.Keywords;

/// <summary>
/// A source of keyword suggestions: concepts a post should carry, or new names for concepts that do not exist yet. Any
/// module may provide one: declare it as <c>new ModuleProvider(ProviderContracts.KeywordSuggester, "seo.text")</c> in
/// the manifest and register it in the module's services (scoped). It runs in a scope of the asking tenant, as the
/// asking user when there is one, and checks that they may read the post (and anything else it needs, such as
/// <c>ai.use</c>).
/// <para>It only suggests; nothing is ever added to a post without the editor.</para>
/// </summary>
public interface IKeywordSuggester
{
    /// <summary>The key declared in the manifest: <c>seo.text</c>, <c>seo.together</c>, <c>ai</c>.</summary>
    string Key { get; }

    /// <summary>
    /// True for a costly source (AI): it is asked only when the editor asks (<see cref="KeywordSuggestionRequest.OnRequest"/>),
    /// never on save.
    /// </summary>
    bool OnRequestOnly { get; }

    Task<IReadOnlyList<KeywordSuggestion>> SuggestAsync(KeywordSuggestionRequest request, CancellationToken ct);
}

/// <summary>The post to suggest for. The tenant is the scope's.</summary>
/// <param name="PostId">The post's id, as Content writes it.</param>
/// <param name="Version">
/// The post version the suggestions are for. 0 is a new draft that was never saved again (Content's first version), and
/// the SEO panel asks for it as for any other.
/// </param>
/// <param name="Culture">The language to suggest in.</param>
public sealed record KeywordSuggestionRequest(string PostId, int Version, string Culture)
{
    public const int MaxConcepts = 500;
    public const int MaxTake = 50;

    /// <summary>The editor asked ("Suggest with AI"): sources that run only on request run too.</summary>
    public bool OnRequest { get; init; }

    /// <summary>Concepts already on the post: a source may leave them out (the merge does anyway).</summary>
    public IReadOnlyList<string> Chosen { get; init; } = [];

    /// <summary>Concepts the editor dismissed on this post.</summary>
    public IReadOnlyList<string> Dismissed { get; init; } = [];

    /// <summary>The most suggestions wanted from each source.</summary>
    public int Take { get; init; } = 20;

    public bool IsValid() =>
        PostId is { Length: > 0 and <= 128 } && !PostId.Any(char.IsControl) && Version >= 0
        && Culture is { Length: > 0 and <= 16 } && !Culture.Any(char.IsWhiteSpace)
        && Take is > 0 and <= MaxTake
        && Chosen is { Count: <= MaxConcepts } && Dismissed is { Count: <= MaxConcepts };
}

/// <summary>Which of a post's concept values a suggestion fits.</summary>
public static class KeywordFits
{
    public const string About = "about";
    public const string Mentions = "mentions";
    public const string Keywords = "keywords";

    public static IReadOnlyList<string> All { get; } = [About, Mentions, Keywords];
}

/// <summary>
/// One suggestion: an existing concept (<see cref="ConceptId"/>) or a new name (<see cref="Name"/>, offered as "new").
/// </summary>
/// <param name="Score">How strong it is, from 0 to 1.</param>
public sealed record KeywordSuggestion(double Score)
{
    /// <summary>The tenant's concept, when the suggestion is one.</summary>
    public string? ConceptId { get; init; }

    /// <summary>For a new concept: the name to create it with. With a concept, its label as the source saw it.</summary>
    public string? Name { get; init; }

    /// <summary>For a new concept: the type the source guesses (<c>Person</c>, <c>Place</c>, <c>Organization</c>).</summary>
    public string? Type { get; init; }

    /// <summary>Why, in words for the editor: "In the headline", "Often used with Cairo".</summary>
    public IReadOnlyList<string> Reasons { get; init; } = [];

    /// <summary>The values it fits (<see cref="KeywordFits"/>), best first.</summary>
    public IReadOnlyList<string> Fits { get; init; } = [];

    public bool IsNew => ConceptId is null;

    /// <summary>A concept or a name, and a score from 0 to 1.</summary>
    public bool IsValid() =>
        (!string.IsNullOrWhiteSpace(ConceptId) || !string.IsNullOrWhiteSpace(Name)) && Score is >= 0 and <= 1;
}

/// <summary>
/// The host service that asks every keyword suggester an active module declares (scoped; the current scope's tenant and
/// caller), at the same time. Each source's answer comes back on its own, unmerged: merging and ranking belong to the
/// caller (Module.Seo). Suggestions that are not valid (<see cref="KeywordSuggestion.IsValid"/>) are dropped, and at
/// most <see cref="KeywordSuggestionRequest.Take"/> are kept per source.
/// </summary>
public interface IKeywordSuggesters
{
    /// <exception cref="ArgumentException">The request is not valid.</exception>
    Task<IReadOnlyList<ProviderAnswer<IReadOnlyList<KeywordSuggestion>>>> SuggestAsync(KeywordSuggestionRequest request, CancellationToken ct = default);
}
