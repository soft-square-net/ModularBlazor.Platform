using System.Text.Json;

namespace soft.square.net.WebApi.Contracts.Workflows;

/// <summary>
/// What a module offers to the workflows of one business domain (<see cref="ModuleManifest.Workflows"/>): the kinds of
/// records a process can be about, the events that start or wake a process, the actions a process can ask the module to
/// carry out, and ready-made workflow definitions. Data the host reads and checks at install, without running anything of it; the workflow engine reads it
/// from the host's catalog (<see cref="WorkflowProviderCatalog"/>).
/// <para>
/// Declaring grants nothing. The domain's workflow identity needs <see cref="CommandPermission"/>, which an
/// administrator grants per tenant, and each command is checked again by the module itself
/// (<see cref="WorkflowCommandGuard"/>).
/// </para>
/// <para>A provider's route prefix is its id, as records are addressed by module (<c>module:type:id</c>).</para>
/// </summary>
public sealed record ModuleWorkflows(WorkflowDomain Domain, string CommandPermission)
{
    public IReadOnlyList<WorkflowRecordType> RecordTypes { get; init; } = [];

    public IReadOnlyList<WorkflowActionDefinition> Actions { get; init; } = [];

    public IReadOnlyList<WorkflowEventDefinition> Events { get; init; } = [];

    /// <summary>
    /// Workflow definition files in the module's package, as paths relative to the package folder with '/', e.g.
    /// <c>Workflows/leave-request.v1.json</c>. The platform checks that each is a JSON object and hands it on as it is;
    /// the engine decides what it may contain. A released file never changes: add a new version instead.
    /// </summary>
    public IReadOnlyList<string> DefaultWorkflows { get; init; } = [];

    /// <summary>The action with this key and version, or null.</summary>
    public WorkflowActionDefinition? Action(string key, int version) =>
        Actions.FirstOrDefault(a => a.Key == key && a.Version == version);

    /// <summary>The event with this key and version, or null.</summary>
    public WorkflowEventDefinition? Event(string key, int version) =>
        Events.FirstOrDefault(e => e.Key == key && e.Version == version);
}

/// <summary>
/// A business area with its own workflows, such as <c>hr</c>. Several modules may offer to one domain.
/// </summary>
/// <param name="Key">A lowercase letter, then at most 31 of a-z, 0-9 and '-'.</param>
/// <param name="Titles">The domain's name by language; <c>en</c> and <c>ar</c> are required.</param>
public sealed record WorkflowDomain(string Key, IReadOnlyDictionary<string, string> Titles)
{
    /// <summary>
    /// The newsroom's workflows still run on the engine's compiled activities and its first service identity, so no
    /// module may declare this domain yet.
    /// </summary>
    public const string Newsroom = "newsroom";
}

/// <summary>A kind of record a process can be about: the <c>type</c> in <c>module:type:id</c>.</summary>
public sealed record WorkflowRecordType(string Type, IReadOnlyDictionary<string, string> Titles);

/// <summary>
/// One thing a process can ask the module to do to a record. The engine calls it with <c>POST</c> and a
/// <see cref="WorkflowCommandEnvelope"/> on <c>/api/{module}/{Path}</c>, and nowhere else.
/// </summary>
/// <param name="Key">A lowercase letter, then at most 63 of a-z, 0-9 and '-'.</param>
/// <param name="Version">From 1. A released version keeps its meaning; a change is a new version with its own path.</param>
/// <param name="RecordType">One of <see cref="ModuleWorkflows.RecordTypes"/>.</param>
/// <param name="Path">
/// The route under the module's own prefix, without a leading '/', e.g. <c>workflow/leave/{id}/approve</c>;
/// <c>{id}</c> (optional, once, a whole segment) is the record's id. The module must map a <c>POST</c> route like it.
/// Every action version has its own path.
/// </param>
public sealed record WorkflowActionDefinition(
    string Key, int Version, string RecordType, string Path,
    IReadOnlyDictionary<string, string> Titles, IReadOnlyList<WorkflowOutcome> Outcomes)
{
    /// <summary>What <see cref="Path"/> puts the record's id in.</summary>
    public const string IdPlaceholder = "{id}";

    /// <summary>
    /// The command's <see cref="WorkflowCommandEnvelope.Input"/>, as a JSON Schema in the dialect of decision tasks
    /// (<see cref="Decisions.DecisionSchema"/>). Null: the action takes no input.
    /// </summary>
    public JsonElement? InputSchema { get; init; }

    /// <summary>
    /// The permission (one the module declares) a person must hold on the record to decide this action. Null: the action
    /// takes no decision, and a command that carries one is refused.
    /// </summary>
    public string? DecisionPermission { get; init; }

    /// <summary>The command must carry a person's decision. Needs <see cref="DecisionPermission"/>.</summary>
    public bool DecisionRequired { get; init; }

    /// <summary>
    /// The route under the module's own prefix, by the rules of <see cref="Path"/> and shared with nothing else, where the
    /// module says who may decide this action about a record: the engine calls it with <c>POST</c> and a
    /// <see cref="WorkflowApproversRequest"/> (<see cref="WorkflowApproversGuard"/>). Those who qualify hold
    /// <see cref="DecisionPermission"/> (which it needs) in the units or other scopes the module names
    /// (<see cref="Decisions.ApproverRule"/>). Null: a workflow cannot ask "the approvers of this record" for it.
    /// </summary>
    public string? ApproversPath { get; init; }
}

/// <summary>
/// Something that happens to a record and starts or wakes a process. The module announces it with a
/// <see cref="WorkflowSignal"/>, which is only a notice: before the engine acts it asks the module on
/// <c>POST /api/{module}/{ConfirmPath}</c> (<see cref="WorkflowEventGuard"/>) and uses only that answer.
/// </summary>
/// <param name="Key">A lowercase letter, then at most 63 of a-z, 0-9 and '-'.</param>
/// <param name="Version">From 1. A released version keeps its meaning; a change is a new version with its own path.</param>
/// <param name="RecordType">One of <see cref="ModuleWorkflows.RecordTypes"/>.</param>
/// <param name="Kind">One of <see cref="WorkflowEventKinds"/>.</param>
/// <param name="ConfirmPath">
/// The confirm route under the module's own prefix, by the rules of <see cref="WorkflowActionDefinition.Path"/>. No
/// action or other event version has the same path.
/// </param>
public sealed record WorkflowEventDefinition(
    string Key, int Version, string RecordType, string Kind, string ConfirmPath,
    IReadOnlyDictionary<string, string> Titles)
{
    /// <summary>
    /// <see cref="WorkflowEventConfirmation.Payload"/>, as a JSON Schema in the dialect of decision tasks
    /// (<see cref="Decisions.DecisionSchema"/>). Null: the event carries nothing.
    /// </summary>
    public JsonElement? PayloadSchema { get; init; }
}

/// <summary>What an event does to processes.</summary>
public static class WorkflowEventKinds
{
    /// <summary>Starts the definition the module names in its confirm answer.</summary>
    public const string Start = "start";

    /// <summary>Wakes the run stored on the record, when it waits for the event.</summary>
    public const string Signal = "signal";
}

/// <summary>One way an action can end; the module names it in <see cref="WorkflowCommandResponse.Outcome"/>.</summary>
public sealed record WorkflowOutcome(string Key, IReadOnlyDictionary<string, string> Titles);

/// <summary>
/// The declarations of the modules that are active in the host's module catalog, as
/// <c>GET /api/workflow-providers</c> (<see cref="Route"/>) returns them to the workflow service identity.
/// </summary>
/// <param name="Revision">Changes when anything else in the answer does; also its ETag.</param>
public sealed record WorkflowProviderCatalog(string Revision, IReadOnlyList<WorkflowProvider> Providers)
{
    public const string Route = "/api/workflow-providers";
}

/// <summary>One active module's declaration.</summary>
/// <param name="Module">The module's id, which is also the route prefix of its API: actions are under <c>/api/{Module}/</c>.</param>
/// <param name="Version">The module's version in the catalog.</param>
/// <param name="Definitions">The contents of <see cref="ModuleWorkflows.DefaultWorkflows"/>.</param>
public sealed record WorkflowProvider(string Module, string Version, ModuleWorkflows Workflows,
    IReadOnlyList<WorkflowDefinitionFile> Definitions);

/// <summary>A default workflow of a provider: its path in the package and the JSON object in it.</summary>
public sealed record WorkflowDefinitionFile(string Path, JsonElement Definition);
