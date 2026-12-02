namespace soft.square.net.WebApi.Contracts.Indexing;

/// <summary>
/// Whether this environment's sites may be indexed by search engines: the host setting <c>Indexing:Indexable</c>, off
/// by default except in the Production environment. A host service (singleton) that modules resolve.
/// <para>
/// Off (staging, test, a developer's machine), a site marks every page <c>noindex</c>, serves a robots.txt that disallows
/// everything, sends no IndexNow pings, submits no sitemaps and shows a "staging" ribbon. Only the flag lives here; each
/// module applies it to what it serves.
/// </para>
/// </summary>
public interface IEnvironmentIndexing
{
    /// <summary>The configuration key that sets the flag (<c>true</c> or <c>false</c>).</summary>
    public const string SettingKey = "Indexing:Indexable";

    bool Indexable { get; }
}
