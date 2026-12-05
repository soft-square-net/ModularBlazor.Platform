using System.Text.Json.Serialization;
using soft.square.net.WebApi.Contracts.Providers;

namespace soft.square.net.WebApi.Contracts.Publishing;

/// <summary>
/// A check asked before a post version is published (SEO, readability, a legal review). Any module may provide one:
/// declare it as <c>new ModuleProvider(ProviderContracts.PublishCheck, "seo")</c> in the manifest and register it in the
/// module's services (scoped). It runs in a scope of the asking tenant, as the asking user when there is one.
/// <para>
/// A check reads what it needs itself (the post, its rendered page, its own policy) and checks that the caller may read
/// the post. It should answer quickly: from a result it stored for this exact version when it has one.
/// </para>
/// </summary>
public interface IPublishCheck
{
    /// <summary>The key declared in the manifest: <c>seo</c>, <c>ai.readability</c>, <c>legal</c>.</summary>
    string Key { get; }

    Task<PublishCheckResult> CheckAsync(PublishCheckRequest request, CancellationToken ct);
}

/// <summary>The post version about to be published. The tenant is the scope's (the caller's), never part of the body.</summary>
/// <param name="PostId">The post's id, as its owner (Content) writes it.</param>
/// <param name="Version">The version to publish.</param>
/// <param name="Cultures">The languages being published (<c>ar</c>, <c>en</c>); empty means every language of the version.</param>
public sealed record PublishCheckRequest(string PostId, int Version, IReadOnlyList<string> Cultures)
{
    public const int MaxCultures = 32;

    /// <summary>Whether the request can be asked: a post id of 1 to 128 characters, a positive version, sane cultures.</summary>
    public bool IsValid() =>
        PostId is { Length: > 0 and <= 128 } && !PostId.Any(char.IsControl) && Version > 0
        && Cultures is { Count: <= MaxCultures } && Cultures.All(c => c is { Length: > 0 and <= 16 } && !c.Any(char.IsWhiteSpace));
}

/// <summary>A check's answer: its findings. It passes when no finding is at <see cref="PublishCheckLevel.Blocks"/>.</summary>
public sealed record PublishCheckResult(IReadOnlyList<PublishFinding> Findings)
{
    public static PublishCheckResult Pass { get; } = new([]);

    /// <summary>No finding blocks publishing. Derived, so it can never disagree with the findings.</summary>
    public bool Passed => Findings.All(f => f.Level != PublishCheckLevel.Blocks);
}

/// <summary>How much a finding matters.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PublishCheckLevel>))]
public enum PublishCheckLevel
{
    /// <summary>Shown to the editor; publishing goes on.</summary>
    [JsonStringEnumMemberName("warning")] Warning,

    /// <summary>Stops publishing until it is fixed, or the desk overrides it.</summary>
    [JsonStringEnumMemberName("blocks")] Blocks
}

/// <summary>One thing a check found.</summary>
/// <param name="Rule">The provider's rule: <c>image-alt</c>, <c>headline-length</c>.</param>
/// <param name="Level">Whether it blocks publishing.</param>
/// <param name="Message">What is wrong, for the editor, in the request's language.</param>
public sealed record PublishFinding(string Rule, PublishCheckLevel Level, string Message)
{
    /// <summary>How to fix it, when the check can say.</summary>
    public string? Fix { get; init; }

    /// <summary>Where in the post, when it is one place.</summary>
    public PublishFindingWhere? Where { get; init; }
}

/// <summary>Where a finding is. Every part is optional; a client highlights what it can.</summary>
/// <param name="Content">A block or nested content's id inside the post.</param>
/// <param name="Property">A property of the post or of that block: <c>headline</c>, <c>image</c>.</param>
/// <param name="Culture">The language it was found in.</param>
public sealed record PublishFindingWhere(string? Content = null, string? Property = null, string? Culture = null);

/// <summary>Every publish check's answer for one post version.</summary>
public sealed record PublishCheckOutcome(IReadOnlyList<ProviderAnswer<PublishCheckResult>> Answers)
{
    /// <summary>The checks that did not answer: publishing waits for them (or is overridden).</summary>
    public IReadOnlyList<ProviderAnswer<PublishCheckResult>> Missing => [.. Answers.Where(a => !a.Answered)];

    /// <summary>The findings that block, from the checks that answered.</summary>
    public IReadOnlyList<PublishFinding> Blocking =>
        [.. Answers.SelectMany(a => a.Result?.Findings ?? []).Where(f => f.Level == PublishCheckLevel.Blocks)];

    /// <summary>
    /// Every check answered and none blocks. With no check provided at all this is true: nothing is checked, nothing
    /// blocked.
    /// </summary>
    public bool CanPublish => Answers.All(a => a.Answered && a.Result!.Passed);
}

/// <summary>
/// The host service a publisher (Content) asks before publishing (scoped; the current scope's tenant and caller). It
/// asks every publish check that an active module declares, at the same time, and never throws for a provider's sake: a
/// provider that cannot be reached, fails or is too slow is in <see cref="PublishCheckOutcome.Missing"/>.
/// </summary>
public interface IPublishChecks
{
    /// <exception cref="ArgumentException">The request is not valid (<see cref="PublishCheckRequest.IsValid"/>).</exception>
    Task<PublishCheckOutcome> CheckAsync(PublishCheckRequest request, CancellationToken ct = default);
}
