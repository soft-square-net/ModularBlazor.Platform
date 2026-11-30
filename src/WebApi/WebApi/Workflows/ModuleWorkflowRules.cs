using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing.Patterns;
using soft.square.net.WebApi.Contracts;
using soft.square.net.WebApi.Contracts.Decisions;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.Runs;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Workflows;
using soft.square.net.WebApi.Modularity;

namespace soft.square.net.WebApi.Workflows;

/// <summary>
/// The rules a manifest's workflow declaration (<see cref="ModuleManifest.Workflows"/>) must follow. The declaration
/// decides what the workflow engine calls, with the domain's identity, so anything unclear is refused: at upload what
/// the data and the package files say, and at activation that each action is a route the module itself maps.
/// </summary>
internal static partial class ModuleWorkflowRules
{
    public const int MaxRecordTypes = 20;
    public const int MaxActions = 50;
    public const int MaxEvents = 50;
    public const int MaxOutcomes = 20;
    public const int MaxDefaultWorkflows = 20;
    public const int MaxDefinitionBytes = 256 * 1024;
    public const int MaxDeclarationChars = 256 * 1024;
    private const int MaxTitle = 200;
    private const int MaxPath = 200;

    /// <summary>
    /// Checks the declaration and the package's workflow files, and returns a copy made of host types only (so keeping
    /// it never pins the module's assemblies). Null when the module declares nothing.
    /// </summary>
    /// <exception cref="ModuleException">400, naming everything that is wrong.</exception>
    public static ModuleWorkflows? Accept(ModuleManifest manifest, string packageFolder)
    {
        if (manifest.Workflows is null) return null;
        var workflows = Copy(manifest.Id, manifest.Workflows);

        var problems = new List<string>();
        Declaration(manifest, workflows, problems);
        if (problems.Count == 0)
            foreach (var path in workflows.DefaultWorkflows)
                if (!TryReadDefinition(packageFolder, path, out _, out var problem)) problems.Add(problem);

        return problems.Count == 0
            ? workflows
            : throw new ModuleException($"Invalid workflow declaration: {string.Join(" ", problems)}");
    }

    private static ModuleWorkflows Copy(string id, ModuleWorkflows declared)
    {
        try
        {
            var text = JsonSerializer.Serialize(declared, JsonSerializerOptions.Web);
            if (text.Length > MaxDeclarationChars)
                throw new ModuleException($"The workflow declaration of '{id}' is longer than {MaxDeclarationChars} characters.");
            return JsonSerializer.Deserialize<ModuleWorkflows>(text, JsonSerializerOptions.Web)!;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ObjectDisposedException or NotSupportedException)
        {
            throw new ModuleException($"The workflow declaration of '{id}' cannot be read: an input schema must be a " +
                                      "JsonElement that stays valid (use JsonElement.Clone()).");
        }
    }

    /// <summary>Everything the declaration's data says; files and routes are checked apart.</summary>
    internal static void Declaration(ModuleManifest manifest, ModuleWorkflows workflows, List<string> problems)
    {
        if (!string.Equals(manifest.RoutePrefix.Trim('/'), manifest.Id, StringComparison.Ordinal))
            problems.Add($"A module that declares workflows serves its API under its own id: the route prefix must be '{manifest.Id}'.");

        if (workflows.Domain is not { } domain || domain.Key is null || !DomainKey().IsMatch(domain.Key))
            problems.Add("The domain key is a lowercase letter, then at most 31 of a-z, 0-9 and '-'.");
        else if (domain.Key == WorkflowDomain.Newsroom)
            problems.Add($"The domain '{WorkflowDomain.Newsroom}' is not open to declarations yet.");
        Titles(workflows.Domain?.Titles, "the domain", problems);

        var own = manifest.Permissions.Select(p => p.Name).Where(p => !PlatformPermissions.IsPlatform(p))
            .ToHashSet(StringComparer.Ordinal);
        if (workflows.CommandPermission is null || !own.Contains(workflows.CommandPermission))
            problems.Add("commandPermission must be a permission the module's own manifest declares.");

        if (workflows.RecordTypes is null || workflows.Actions is null || workflows.Events is null || workflows.DefaultWorkflows is null)
        {
            problems.Add("recordTypes, actions, events and defaultWorkflows are lists.");
            return;
        }

        if (workflows.RecordTypes.Count is 0 or > MaxRecordTypes)
            problems.Add($"Declare 1 to {MaxRecordTypes} record types.");
        var types = new HashSet<string>(StringComparer.Ordinal);
        foreach (var record in workflows.RecordTypes)
        {
            if (record?.Type is not { } type || !Key().IsMatch(type) || !new RunRecordRef(manifest.Id, type, "1").IsValid)
                problems.Add($"Record type '{record?.Type}': a lowercase letter, then a-z, 0-9 and '-' " +
                             "(and the module's id must be usable in a record reference).");
            else if (!types.Add(type)) problems.Add($"Record type '{type}' is declared more than once.");
            Titles(record?.Titles, $"record type '{record?.Type}'", problems);
        }

        if (workflows.Actions.Count > MaxActions) problems.Add($"At most {MaxActions} actions.");
        var actions = new HashSet<(string, int)>();
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var action in workflows.Actions)
        {
            if (action is null)
            {
                problems.Add("An action is empty.");
                continue;
            }
            var at = $"action '{action.Key}' v{action.Version}";
            if (action.Key is null || !Key().IsMatch(action.Key) || action.Version is < 1 or > 9999)
                problems.Add($"{at}: the key is a lowercase letter, then a-z, 0-9 and '-'; the version is 1 to 9999.");
            else if (!actions.Add((action.Key, action.Version))) problems.Add($"{at} is declared more than once.");
            Titles(action.Titles, at, problems);
            if (action.RecordType is null || !types.Contains(action.RecordType))
                problems.Add($"{at}: record type '{action.RecordType}' is not declared.");
            if (!IsOwnPath(action.Path))
                problems.Add($"{at}: the path '{action.Path}' is not a route of the module's own API: segments of letters, digits, " +
                             "'-', '_' and '.' separated by '/', no leading '/', and at most one segment '{id}'.");
            else if (!paths.Add(action.Path)) problems.Add($"{at}: another action has the path '{action.Path}'.");

            Schema(action.InputSchema, $"{at}: input schema", problems);

            if (action.DecisionPermission is { } permission && !own.Contains(permission))
                problems.Add($"{at}: decisionPermission '{permission}' must be a permission the module's own manifest declares.");
            if (action.DecisionRequired && action.DecisionPermission is null)
                problems.Add($"{at}: a required decision needs decisionPermission.");
            if (action.ApproversPath is { } approvers)
            {
                if (action.DecisionPermission is null)
                    problems.Add($"{at}: an approvers path needs decisionPermission.");
                if (!IsOwnPath(approvers))
                    problems.Add($"{at}: the approvers path '{approvers}' is not a route of the module's own API: segments of " +
                                 "letters, digits, '-', '_' and '.' separated by '/', no leading '/', and at most one segment '{id}'.");
                else if (!paths.Add(approvers))
                    problems.Add($"{at}: an action or an approvers route has the path '{approvers}'.");
            }

            if (action.Outcomes is null || action.Outcomes.Count is 0 or > MaxOutcomes)
                problems.Add($"{at}: declare 1 to {MaxOutcomes} outcomes.");
            else
            {
                var outcomes = new HashSet<string>(StringComparer.Ordinal);
                foreach (var outcome in action.Outcomes)
                {
                    if (outcome?.Key is not { } key || !Key().IsMatch(key) || !outcomes.Add(key))
                        problems.Add($"{at}: outcome '{outcome?.Key}': each is declared once, a lowercase letter, then a-z, 0-9 and '-'.");
                    Titles(outcome?.Titles, $"{at}, outcome '{outcome?.Key}'", problems);
                }
            }
        }

        Events(manifest.Id, workflows.Events, types, paths, problems);

        if (workflows.DefaultWorkflows.Count > MaxDefaultWorkflows) problems.Add($"At most {MaxDefaultWorkflows} default workflows.");
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in workflows.DefaultWorkflows)
            if (!IsPackageFile(file)) problems.Add($"Default workflow '{file}': a relative path to a .json file in the package, with '/'.");
            else if (!files.Add(file)) problems.Add($"Default workflow '{file}' is listed more than once.");
    }

    private static void Events(string moduleId, IReadOnlyList<WorkflowEventDefinition> events, HashSet<string> types,
        HashSet<string> paths, List<string> problems)
    {
        if (events.Count == 0) return;
        if (events.Count > MaxEvents) problems.Add($"At most {MaxEvents} events.");
        if (!IntegrationTypes.IsValidType(WorkflowSignal.TypeOf(moduleId)))
            problems.Add($"A module that declares events needs an id usable in an integration event type " +
                         $"('{WorkflowSignal.TypeOf(moduleId)}'): lowercase.");
        var declared = new HashSet<(string, int)>();
        foreach (var happening in events)
        {
            if (happening is null)
            {
                problems.Add("An event is empty.");
                continue;
            }
            var at = $"event '{happening.Key}' v{happening.Version}";
            if (happening.Key is null || !Key().IsMatch(happening.Key) || happening.Version is < 1 or > 9999)
                problems.Add($"{at}: the key is a lowercase letter, then a-z, 0-9 and '-'; the version is 1 to 9999.");
            else if (!declared.Add((happening.Key, happening.Version))) problems.Add($"{at} is declared more than once.");
            Titles(happening.Titles, at, problems);
            if (happening.RecordType is null || !types.Contains(happening.RecordType))
                problems.Add($"{at}: record type '{happening.RecordType}' is not declared.");
            if (happening.Kind is not (WorkflowEventKinds.Start or WorkflowEventKinds.Signal))
                problems.Add($"{at}: the kind is '{WorkflowEventKinds.Start}' or '{WorkflowEventKinds.Signal}'.");
            if (!IsOwnPath(happening.ConfirmPath))
                problems.Add($"{at}: the confirm path '{happening.ConfirmPath}' is not a route of the module's own API: segments of " +
                             "letters, digits, '-', '_' and '.' separated by '/', no leading '/', and at most one segment '{id}'.");
            else if (!paths.Add(happening.ConfirmPath))
                problems.Add($"{at}: an action or another event has the path '{happening.ConfirmPath}'.");
            Schema(happening.PayloadSchema, $"{at}: payload schema", problems);
        }
    }

    private static void Schema(JsonElement? schema, string of, List<string> problems)
    {
        if (schema is { } given && given.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)
            && !DecisionSchema.TryRead(given, out _, out var wrong))
            problems.Add($"{of}: {string.Join(" ", wrong)}");
    }

    /// <summary>
    /// A route under the module's prefix that cannot lead anywhere else: no scheme, host, query, fragment, '\', escape
    /// or dot segment, only plain segments and one optional <c>{id}</c>.
    /// </summary>
    internal static bool IsOwnPath(string? path)
    {
        if (path is not { Length: > 0 and <= MaxPath }) return false;
        var segments = path.Split('/');
        return segments.Count(s => s == WorkflowActionDefinition.IdPlaceholder) <= 1
               && segments.All(s => s == WorkflowActionDefinition.IdPlaceholder || Segment().IsMatch(s));
    }

    private static bool IsPackageFile(string? path) =>
        path is { Length: > 0 and <= MaxPath } && path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
        && path.Split('/').All(s => Segment().IsMatch(s));

    /// <summary>Reads one default workflow of a package folder: a JSON object of at most <see cref="MaxDefinitionBytes"/>.</summary>
    internal static bool TryReadDefinition(string packageFolder, string path, out JsonElement definition, out string problem)
    {
        definition = default;
        problem = "";
        if (!IsPackageFile(path))
        {
            problem = $"Default workflow '{path}' is not a path in the package.";
            return false;
        }
        var file = new FileInfo(Path.Combine(packageFolder, path));
        if (!file.Exists) problem = $"Default workflow '{path}' is not in the package.";
        else if (file.LinkTarget is not null) problem = $"Default workflow '{path}' is a link.";
        else if (file.Length > MaxDefinitionBytes) problem = $"Default workflow '{path}' is larger than {MaxDefinitionBytes} bytes.";
        else
        {
            try
            {
                var bytes = File.ReadAllBytes(file.FullName);
                var start = bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]) ? 3 : 0;
                using var json = JsonDocument.Parse(bytes.AsMemory(start));
                if (json.RootElement.ValueKind == JsonValueKind.Object) definition = json.RootElement.Clone();
                else problem = $"Default workflow '{path}' is not a JSON object.";
            }
            catch (JsonException) { problem = $"Default workflow '{path}' is not valid JSON."; }
        }
        return problem.Length == 0;
    }

    /// <summary>
    /// At activation: every declared action, approvers path and event confirm path is a <c>POST</c> route this module maps under
    /// <paramref name="basePath"/> (<c>/api/{prefix}</c>), and one that does not allow anonymous callers.
    /// </summary>
    /// <exception cref="ModuleException">400, naming each action and event without such a route.</exception>
    public static void ValidateRoutes(string moduleId, string basePath, ModuleWorkflows? workflows, IReadOnlyList<RouteEndpoint> endpoints)
    {
        if (workflows is null) return;
        var problems = new List<string>();
        var routes = workflows.Actions.Select(a => (Of: $"action '{a.Key}' v{a.Version}", a.Path))
            .Concat(workflows.Actions.Where(a => a.ApproversPath is not null)
                .Select(a => (Of: $"approvers of action '{a.Key}' v{a.Version}", Path: a.ApproversPath!)))
            .Concat(workflows.Events.Select(e => (Of: $"event '{e.Key}' v{e.Version}", Path: e.ConfirmPath)));
        foreach (var (of, path) in routes)
        {
            var wanted = $"{basePath.Trim('/')}/{path}".Split('/');
            var matches = endpoints.Where(e => Serves(e.RoutePattern, wanted)
                && e.Metadata.GetMetadata<HttpMethodMetadata>() is { HttpMethods: var methods }
                && methods.Contains(HttpMethods.Post, StringComparer.OrdinalIgnoreCase)).ToList();
            if (matches.Count == 0)
                problems.Add($"{of}: the module maps no POST /{string.Join('/', wanted)}");
            else if (matches.Any(e => e.Metadata.GetMetadata<IAllowAnonymous>() is not null))
                problems.Add($"{of}: its route allows anonymous callers");
        }
        if (problems.Count > 0)
            throw new ModuleException($"Module '{moduleId}' cannot be activated: {string.Join("; ", problems)}.");
    }

    private static bool Serves(RoutePattern pattern, string[] wanted)
    {
        var segments = pattern.PathSegments;
        if (segments.Count != wanted.Length) return false;
        for (var i = 0; i < wanted.Length; i++)
        {
            if (segments[i].Parts is not [var part]) return false;
            var same = wanted[i] == WorkflowActionDefinition.IdPlaceholder
                ? part is RoutePatternParameterPart { IsCatchAll: false, IsOptional: false }
                : part is RoutePatternLiteralPart literal && literal.Content.Equals(wanted[i], StringComparison.OrdinalIgnoreCase);
            if (!same) return false;
        }
        return true;
    }

    private static void Titles(IReadOnlyDictionary<string, string>? titles, string of, List<string> problems)
    {
        if (titles is null || !titles.ContainsKey("en") || !titles.ContainsKey("ar")
            || titles.Any(t => string.IsNullOrWhiteSpace(t.Key) || string.IsNullOrWhiteSpace(t.Value) || t.Value.Length > MaxTitle))
            problems.Add($"Titles of {of}: texts by language, 'en' and 'ar' at least, of 1 to {MaxTitle} characters.");
    }

    [GeneratedRegex(@"^[a-z][a-z0-9-]{0,31}\z")]
    private static partial Regex DomainKey();

    [GeneratedRegex(@"^[a-z][a-z0-9-]{0,63}\z")]
    private static partial Regex Key();

    // Starts with a letter, digit, '-' or '_', so never "." or "..".
    [GeneratedRegex(@"^[A-Za-z0-9_-][A-Za-z0-9_.-]{0,99}\z")]
    private static partial Regex Segment();
}
