namespace soft.square.net.WebApi.Contracts.WorkItems;

/// <summary>
/// What a module declares about one type of its work items (<see cref="ModuleManifest.WorkItemTypes"/>), for lists such
/// as "My work": only the owner knows which of its states are closed and where an item's page is. A type that is not
/// declared (an older module) is still listed, with no page and every state open.
/// </summary>
/// <param name="Type"><see cref="WorkItemRef.Type"/>; the module is the manifest's own id, which is also the
/// <see cref="WorkItemRef.Module"/> of the module's events.</param>
public sealed record WorkItemTypeDefinition(string Type)
{
    /// <summary>What <see cref="PagePattern"/> puts the item's id in.</summary>
    public const string IdPlaceholder = "{id}";

    /// <summary>
    /// The item's page in the client app, relative and without a leading '/', with <c>{id}</c> where
    /// <see cref="WorkItemRef.Id"/> goes (URL-escaped), e.g. <c>newsroom/projects/{id}</c>. Null: the type has no page.
    /// </summary>
    public string? PagePattern { get; init; }

    /// <summary>
    /// The states, exactly as the events name them, in which an item needs no more work (done, cancelled). Lists leave
    /// such items out unless asked. Applied when a list is read, so a new version of the module covers old items too.
    /// </summary>
    public IReadOnlyList<string> ClosedStates { get; init; } = [];

    /// <summary>The type's name by language (<c>en</c>, <c>ar</c>), for lists. Null: lists make a name from <see cref="Type"/>.</summary>
    public IReadOnlyDictionary<string, string>? Titles { get; init; }

    /// <summary>
    /// The names of states by language, keyed by the state exactly as the events name it, e.g.
    /// <c>["InProduction"] = { ["en"] = "In production", ["ar"] = "قيد الإنتاج" }</c>. For a state (or language) left out,
    /// lists make a readable name from the state's own.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? StateTitles { get; init; }

    /// <summary>The page of one item, or null when the type has none.</summary>
    public string? PageOf(string id) => PagePattern?.Replace(IdPlaceholder, Uri.EscapeDataString(id), StringComparison.Ordinal);

    /// <summary>
    /// A page of the app only: no leading '/' (so never <c>//host</c>), no scheme, no '\', no white space or control
    /// characters, no <c>..</c> segment, and <c>{id}</c> as the only placeholder, not in the first segment.
    /// </summary>
    public static bool IsValidPagePattern(string pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern) || pattern.Length > 500) return false;
        if (pattern[0] == '/' || pattern.Contains('\\') || pattern.Any(c => char.IsControl(c) || char.IsWhiteSpace(c))) return false;
        if (!pattern.Contains(IdPlaceholder, StringComparison.Ordinal)) return false;
        var bare = pattern.Replace(IdPlaceholder, "", StringComparison.Ordinal);
        if (bare.Contains('{') || bare.Contains('}')) return false;
        var segments = pattern.Split('?', '#')[0].Split('/');
        return !segments[0].Contains(':') && !segments[0].Contains(IdPlaceholder, StringComparison.Ordinal) && !segments.Contains("..");
    }
}

/// <summary>One module's declared work-item types.</summary>
public sealed record ModuleWorkItemTypes(string ModuleId, IReadOnlyList<WorkItemTypeDefinition> Types);

/// <summary>
/// Every installed module's work-item types (a host service). It reads the module catalog of the pool it runs in, so a
/// module installed only in another pool's catalog is not in it.
/// </summary>
public interface IWorkItemTypeCatalog
{
    Task<IReadOnlyList<ModuleWorkItemTypes>> ListAsync(CancellationToken ct = default);
}
