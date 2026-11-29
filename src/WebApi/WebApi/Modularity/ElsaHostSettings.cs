namespace soft.square.net.WebApi.Modularity;

/// <summary>
/// The settings of module <c>elsa</c> that only the host's own configuration decides. The host injects them into the
/// module's private configuration, over anything in the catalog.
/// <para>
/// The two addresses are host-controlled for the same reason as the secrets: the module sends its OAuth client secret
/// to <c>Elsa:IdentityAuthority</c> and its access token to <c>Elsa:PlatformApiBaseUrl</c>, so an address an admin can
/// edit through the module settings API could send either one elsewhere.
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

    public static readonly IReadOnlyList<string> Keys = [Connection, ClientId, ClientSecret, IdentityAuthority, PlatformApiBaseUrl];

    // The client id has a default in the module, so a host may leave it out.
    private static readonly string[] Required = [Connection, ClientSecret, IdentityAuthority, PlatformApiBaseUrl];

    private static readonly string[] Addresses = [IdentityAuthority, PlatformApiBaseUrl];

    public static bool Applies(string moduleId) => moduleId.Equals(ModuleId, StringComparison.OrdinalIgnoreCase);

    /// <summary>Puts the host's values into the module's private settings, over whatever the catalog holds.</summary>
    public static void Inject(IDictionary<string, string?> moduleSettings, IConfiguration host)
    {
        foreach (var key in Keys) moduleSettings[key] = Value(host, key);
    }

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
    /// is not an http(s) address, and a saved module setting that the host does not use. No value is ever repeated.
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

        // Saved before the settings API refused them (or written into the catalog by hand).
        foreach (var (name, value) in catalog)
            if (HostKey(name) is { } key && !string.IsNullOrWhiteSpace(value) && !RepeatsTheHost(key, value, host))
                problems.Add(new(pool, key, ModuleSetupProblem.IgnoredSetting,
                    $"The saved module setting '{key}' is not used: only the host's configuration sets it. Remove it from the module's settings."));
        return problems;
    }

    // An empty value in the host's configuration reaches the module as it is, as before.
    private static string? Value(IConfiguration host, string key) => host[key];

    /// <summary>The host-only key a setting name means, also when typed like an environment variable.</summary>
    private static string? HostKey(string name)
    {
        var normalized = name.Trim().Replace("__", ":");
        return Keys.FirstOrDefault(k => k.Equals(normalized, StringComparison.OrdinalIgnoreCase));
    }

    private static bool RepeatsTheHost(string key, string value, IConfiguration host) =>
        Addresses.Contains(key) && Address(value) is { } saved && saved == Address(Value(host, key));

    private static string? Address(string? text) =>
        Uri.TryCreate(text?.Trim(), UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            ? uri.AbsoluteUri.TrimEnd('/')
            : null;

    private static string Variable(string key) => key.Replace(":", "__");
}
