using soft.square.net.WebApi.Contracts.Workflows;
using soft.square.net.WebApi.Workflows;

namespace soft.square.net.WebApi.Modularity;

/// <summary>
/// The settings of module <c>elsa</c> that only the host's own configuration decides. The host injects them into the
/// module's private configuration, over anything in the catalog.
/// <para>
/// The two addresses are host-controlled for the same reason as the secrets: the module sends its OAuth client secret
/// to <c>Elsa:IdentityAuthority</c> and its access token to <c>Elsa:PlatformApiBaseUrl</c>, so an address an admin can
/// edit through the module settings API could send either one elsewhere.
/// </para>
/// <para>
/// The identities of other business domains are host-only too, so that the engine can pick one by a run's domain:
/// <c>Workflows:Domains:{domain}:ClientId</c> and <c>:ClientSecret</c> for each domain but the newsroom (which keeps
/// <c>Identity:ElsaClient</c>), and <c>Workflows:CatalogReader:ClientId</c> and <c>:ClientSecret</c> for the client that
/// reads the provider catalog. The module gets a domain's pair only when the host's own checks give that client to the
/// domain (<see cref="ConfiguredWorkflowIdentities"/>) and its secret is set; nothing else under these two sections
/// ever reaches it.
/// </para>
/// </summary>
internal static class ElsaHostSettings
{
    public const string ModuleId = "elsa";

    private const string Connection = "ConnectionStrings:elsa";
    private const string PerTenantDatabases = "Elsa:PerTenantDatabases";
    private const string ClientId = "Identity:ElsaClient:ClientId";
    private const string ClientSecret = "Identity:ElsaClient:ClientSecret";
    private const string IdentityAuthority = "Elsa:IdentityAuthority";
    private const string PlatformApiBaseUrl = "Elsa:PlatformApiBaseUrl";

    private const string Domains = ConfiguredWorkflowIdentities.Domains;
    private const string CatalogReader = "Workflows:CatalogReader";
    private const string CatalogReaderId = CatalogReader + ":ClientId";
    private const string CatalogReaderSecret = CatalogReader + ":ClientSecret";

    public static readonly IReadOnlyList<string> Keys = [Connection, ClientId, ClientSecret, IdentityAuthority, PlatformApiBaseUrl];

    /// <summary>Sections of which every setting is the host's, whatever its name.</summary>
    private static readonly string[] Sections = [Domains, CatalogReader];

    // The client id has a default in the module, so a host may leave it out.
    private static readonly string[] Required = [Connection, ClientSecret, IdentityAuthority, PlatformApiBaseUrl];

    private static readonly string[] Addresses = [IdentityAuthority, PlatformApiBaseUrl];

    public static bool Applies(string moduleId) => moduleId.Equals(ModuleId, StringComparison.OrdinalIgnoreCase);

    /// <summary>Puts the host's values into the module's private settings, over whatever the catalog holds.</summary>
    public static void Inject(IDictionary<string, string?> moduleSettings, IConfiguration host)
    {
        foreach (var key in Keys) moduleSettings[key] = Value(host, key);

        // Whatever the catalog or a host override put there goes first: a domain the host does not set has no identity.
        foreach (var name in moduleSettings.Keys.Where(InSection).ToList()) moduleSettings.Remove(name);
        foreach (var (key, value) in WorkflowIdentities(host)) moduleSettings[key] = value;
    }

    /// <summary>Each complete pair of client id and secret: the other domains', and the catalog reader's.</summary>
    private static IEnumerable<(string Key, string Value)> WorkflowIdentities(IConfiguration host)
    {
        var identities = new ConfiguredWorkflowIdentities(host);
        foreach (var domain in OtherDomains(host))
        {
            if (identities.ClientIdOf(domain) is not { } client) continue;
            if (host[$"{Domains}:{domain}:ClientSecret"] is not { } secret || string.IsNullOrWhiteSpace(secret)) continue;
            yield return ($"{Domains}:{domain}:ClientId", client);
            yield return ($"{Domains}:{domain}:ClientSecret", secret);
        }

        if (host[CatalogReaderId]?.Trim() is { Length: > 0 } reader
            && host[CatalogReaderSecret] is { } readerSecret && !string.IsNullOrWhiteSpace(readerSecret))
        {
            yield return (CatalogReaderId, reader);
            yield return (CatalogReaderSecret, readerSecret);
        }
    }

    private static IEnumerable<string> OtherDomains(IConfiguration host) =>
        host.GetSection(Domains).GetChildren().Select(c => c.Key)
            .Where(d => !d.Equals(WorkflowDomain.Newsroom, StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// What <c>PUT /api/admin/modules/elsa/settings</c> may store. A host-only key is never stored: left blank, or an
    /// address that says what the answering host already has, it is dropped (so a script that repeats the host's values
    /// keeps working); anything else is refused, because it would be saved and never used. A secret is refused without
    /// being compared, so the answer says nothing about the host's value.
    /// </summary>
    /// <exception cref="ModuleException">400, naming each refused setting and the host key to set instead.</exception>
    public static Dictionary<string, string?> Accept(IReadOnlyDictionary<string, string?> submitted, IConfiguration host)
    {
        var stored = new Dictionary<string, string?>();
        var refused = new List<string>();
        foreach (var (name, value) in submitted)
        {
            if (HostKey(name) is not { } key) stored[name] = value;
            else if (!string.IsNullOrWhiteSpace(value) && !RepeatsTheHost(key, value, host)) refused.Add(key);
        }

        if (refused.Count == 0) return stored;
        throw new ModuleException(
            $"{string.Join(", ", refused.Distinct().Select(k => $"'{k}'"))} cannot be saved as module settings: only the host's configuration " +
            $"sets {(refused.Count == 1 ? "it" : "them")}. Remove {(refused.Count == 1 ? "that line" : "those lines")}, set " +
            $"{string.Join(", ", refused.Distinct().Select(k => $"{k} (environment variable {Variable(k)})"))} on every host that runs " +
            "module 'elsa', and restart those hosts. No settings were changed.");
    }

    /// <summary>
    /// What is wrong with <paramref name="pool"/>'s configuration of the module: a required host value that is missing or
    /// is not an http(s) address, a domain or catalog reader that is only half set up or names a client it may not use,
    /// and a saved module setting that the host does not use. No value is ever repeated.
    /// </summary>
    public static List<ModuleSetupProblem> Problems(string pool, IReadOnlyDictionary<string, string?> catalog, IConfiguration host)
    {
        var problems = new List<ModuleSetupProblem>();
        // Trial: with a database per tenant the module needs no database of its own.
        var perTenant = bool.TryParse(
            host[$"Modules:Settings:{ModuleId}:{PerTenantDatabases}"] ??
            catalog.FirstOrDefault(s => s.Key.Equals(PerTenantDatabases, StringComparison.OrdinalIgnoreCase)).Value,
            out var on) && on;
        foreach (var key in Required)
        {
            if (perTenant && key == Connection) continue;
            var value = Value(host, key);
            if (string.IsNullOrWhiteSpace(value))
                problems.Add(new(pool, key, ModuleSetupProblem.Missing,
                    $"The host does not set {key} (environment variable {Variable(key)}). Set it on every host of pool '{pool}' and restart them; " +
                    "a module setting cannot replace it."));
            else if (Addresses.Contains(key) && Address(value) is null)
                problems.Add(new(pool, key, ModuleSetupProblem.Invalid,
                    $"The host's {key} (environment variable {Variable(key)}) is not an absolute http or https address. " +
                    $"Correct it on every host of pool '{pool}' and restart them."));
        }

        AddIdentityProblems(problems, pool, host);

        // Saved before the settings API refused them (or written into the catalog by hand).
        foreach (var (name, value) in catalog)
            if (HostKey(name) is { } key && !string.IsNullOrWhiteSpace(value) && !RepeatsTheHost(key, value, host))
                problems.Add(new(pool, key, ModuleSetupProblem.IgnoredSetting,
                    $"The saved module setting '{key}' is not used: only the host's configuration sets it. Remove it from the module's settings."));
        return problems;
    }

    private static void AddIdentityProblems(List<ModuleSetupProblem> problems, string pool, IConfiguration host)
    {
        var identities = new ConfiguredWorkflowIdentities(host);
        foreach (var domain in OtherDomains(host))
        {
            string id = $"{Domains}:{domain}:ClientId", secret = $"{Domains}:{domain}:ClientSecret";
            var named = !string.IsNullOrWhiteSpace(host[id]);
            if (named && identities.ClientIdOf(domain) is null)
                problems.Add(new(pool, id, ModuleSetupProblem.Invalid,
                    $"The host's {id} (environment variable {Variable(id)}) names a client that domain '{domain}' may not use: " +
                    "each domain needs a client of its own, and only the newsroom uses the engine's first client. " +
                    $"Correct it on every host of pool '{pool}' and restart them."));
            else if (!named || string.IsNullOrWhiteSpace(host[secret]))
                problems.Add(Half(pool, named ? secret : id, $"domain '{domain}'"));
        }

        var hasId = !string.IsNullOrWhiteSpace(host[CatalogReaderId]);
        if (hasId == string.IsNullOrWhiteSpace(host[CatalogReaderSecret])) // one of the two without the other
            problems.Add(Half(pool, hasId ? CatalogReaderSecret : CatalogReaderId, "reading the provider catalog"));
    }

    private static ModuleSetupProblem Half(string pool, string key, string what) =>
        new(pool, key, ModuleSetupProblem.Missing,
            $"The host does not set {key} (environment variable {Variable(key)}), so the engine has no identity for {what}. " +
            $"Set it on every host of pool '{pool}' and restart them; a module setting cannot replace it.");

    // An empty value in the host's configuration reaches the module as it is, as before.
    private static string? Value(IConfiguration host, string key) => host[key];

    /// <summary>The host-only key a setting name means, also when typed like an environment variable.</summary>
    private static string? HostKey(string name)
    {
        var normalized = name.Trim().Replace("__", ":");
        return Keys.FirstOrDefault(k => k.Equals(normalized, StringComparison.OrdinalIgnoreCase))
            ?? (InSection(normalized) ? normalized : null);
    }

    private static bool InSection(string name) => Sections.Any(section =>
        name.Equals(section, StringComparison.OrdinalIgnoreCase)
        || name.StartsWith(section + ":", StringComparison.OrdinalIgnoreCase));

    private static bool RepeatsTheHost(string key, string value, IConfiguration host) =>
        Addresses.Contains(key) && Address(value) is { } saved && saved == Address(Value(host, key));

    private static string? Address(string? text) =>
        Uri.TryCreate(text?.Trim(), UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            ? uri.AbsoluteUri.TrimEnd('/')
            : null;

    private static string Variable(string key) => key.Replace(":", "__");
}
