using System.Buffers;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using soft.square.net.WebApi.Contracts.Decisions;
using soft.square.net.WebApi.Contracts.Runs;
using soft.square.net.WebApi.Contracts.Security;

namespace soft.square.net.WebApi.Contracts.Workflows;

/// <summary>What the engine sends to an action's route.</summary>
/// <param name="CommandId">The engine's id for this command: sending it again changes nothing and gets the same answer.</param>
/// <param name="RunId">The run that sends it; it must be the run stored on the record.</param>
/// <param name="Record">The record, as <c>module:type:id</c> (<see cref="RunRecordRef"/>).</param>
/// <param name="Area">The part of the tenant that owns the record (in a newsroom, the press); the record must be of it.</param>
/// <param name="ExpectedVersion">The record's version the engine acts on; the module refuses another one (409).</param>
/// <param name="Decision">Whose decision the command carries out.</param>
/// <param name="Input">The action's input, when it declares an input schema.</param>
public sealed record WorkflowCommandEnvelope(
    string CommandId, string RunId, string Record, string Area, long ExpectedVersion,
    WorkflowCommandDecision? Decision = null, JsonElement? Input = null);

/// <summary>A person's decision: who, and the task they answered.</summary>
public sealed record WorkflowCommandDecision(string UserId, string TaskId);

/// <summary>The module's answer to a command it carried out.</summary>
/// <param name="Outcome">One of the action's declared outcomes.</param>
/// <param name="Version">The record's version after the command.</param>
/// <param name="Output">Anything else the action gives back (a JSON object).</param>
/// <param name="Replayed">The command had already been carried out; this is the answer given then.</param>
public sealed record WorkflowCommandResponse(string Outcome, long Version, JsonElement? Output = null, bool Replayed = false);

/// <summary>A command the module carried out, kept so that sending it again gets the same answer.</summary>
/// <param name="RequestHash"><see cref="WorkflowCommandAccepted.RequestHash"/> of that command.</param>
public sealed record AppliedWorkflowCommand(string RequestHash, WorkflowCommandResponse Response);

/// <summary>What the module stores about a record for workflow commands.</summary>
/// <param name="RunId">The run bound to the record; null when none is.</param>
/// <param name="Area">The area that owns the record.</param>
/// <param name="Scopes">The record's access scopes, as the module's own pages check them.</param>
public sealed record WorkflowRecordState(string? RunId, string Area, IReadOnlyCollection<string> Scopes);

/// <summary>The module's help to <see cref="WorkflowEventGuard"/>: the read is of the current tenant.</summary>
public interface IWorkflowRecords
{
    /// <summary>The record as it is now, or null when there is none.</summary>
    Task<WorkflowRecordState?> FindRecordAsync(RunRecordRef record, CancellationToken ct);
}

/// <summary>The module's help to <see cref="WorkflowCommandGuard"/>: both reads are of the current tenant.</summary>
public interface IWorkflowCommandRecords : IWorkflowRecords
{
    /// <summary>The command carried out under this id, or null.</summary>
    Task<AppliedWorkflowCommand?> FindAppliedAsync(string commandId, CancellationToken ct);
}

/// <summary>
/// The workflow identity of each domain, from the host's configuration only
/// (<c>Workflows:Domains:{domain}:ClientId</c>). A host service; never a module setting or anything a request says.
/// </summary>
public interface IWorkflowIdentities
{
    /// <summary>
    /// The client id of the domain's workflow identity, or null when the host names none it can trust: no setting, the
    /// same client as another domain, or the newsroom's client for another domain.
    /// </summary>
    string? ClientIdOf(string domain);
}

/// <summary>One call of an action's route.</summary>
/// <param name="ActionKey">The declared action this route serves.</param>
/// <param name="ActionVersion">Its version.</param>
/// <param name="RouteRecordId">The route's <c>{id}</c> value; required exactly when the action's path has one.</param>
/// <param name="Command">The body.</param>
public sealed record WorkflowCommandCall(string ActionKey, int ActionVersion, string? RouteRecordId, WorkflowCommandEnvelope? Command);

/// <summary>Why a command or an event confirmation was refused.</summary>
/// <param name="Status">400, 403, 404 or 409.</param>
/// <param name="Code">One of the constants here.</param>
public sealed record WorkflowRefusal(int Status, string Code, string Detail)
{
    /// <summary>The caller is not the domain's workflow identity, or lacks the module's command permission.</summary>
    public const string Caller = "workflow-caller";
    /// <summary>The command is malformed, or its input does not fit the action.</summary>
    public const string Invalid = "workflow-command-invalid";
    /// <summary>The command id was already used for a different command.</summary>
    public const string CommandIdReused = "workflow-command-id-reused";
    /// <summary>The record is not this run's, not of the named area, or not there. One answer for all three.</summary>
    public const string Record = "workflow-record";
    /// <summary>The decision is missing, not allowed, or its person may not decide this now.</summary>
    public const string Decision = "workflow-decision";
    /// <summary>The module does not confirm the event. One answer, whatever is not so.</summary>
    public const string Event = "workflow-event";

    /// <summary>
    /// The 404 of a confirm route. The module answers it too, when it raised no such occurrence of the event for the
    /// record.
    /// </summary>
    public static WorkflowRefusal NotConfirmed { get; } =
        new(StatusCodes.Status404NotFound, Event, "There is no such event to confirm.");

    /// <summary>What is wrong with the input, field by field.</summary>
    public IReadOnlyList<DecisionFieldError> InputErrors { get; init; } = [];

    /// <summary>A problem-details response with <c>code</c> (and <c>errors</c> for input).</summary>
    public IResult ToResult()
    {
        var extensions = new Dictionary<string, object?> { ["code"] = Code };
        if (InputErrors.Count > 0) extensions["errors"] = InputErrors;
        return Results.Problem(Detail, statusCode: Status, extensions: extensions);
    }
}

/// <summary>A command that passed the checks: what the module now carries out.</summary>
/// <param name="RequestHash">Keep it with the answer (<see cref="AppliedWorkflowCommand"/>).</param>
public sealed record WorkflowCommandAccepted(
    WorkflowActionDefinition Action, WorkflowCommandEnvelope Command, RunRecordRef Record, WorkflowRecordState State,
    string RequestHash);

/// <summary>
/// The result of <see cref="WorkflowCommandGuard.CheckAsync"/>: exactly one of <see cref="Refusal"/> (answer with it),
/// <see cref="Replay"/> (answer with it, change nothing) and <see cref="Accepted"/> (carry the command out).
/// </summary>
public sealed record WorkflowCommandCheck
{
    private WorkflowCommandCheck() { }

    public WorkflowRefusal? Refusal { get; private init; }
    public WorkflowCommandResponse? Replay { get; private init; }
    public WorkflowCommandAccepted? Accepted { get; private init; }

    internal static WorkflowCommandCheck Refused(int status, string code, string detail, IReadOnlyList<DecisionFieldError>? errors = null) =>
        new() { Refusal = new(status, code, detail) { InputErrors = errors ?? [] } };

    internal static WorkflowCommandCheck Replayed(WorkflowCommandResponse response) => new() { Replay = response with { Replayed = true } };

    internal static WorkflowCommandCheck Accept(WorkflowCommandAccepted accepted) => new() { Accepted = accepted };
}

/// <summary>
/// The checks every module makes before it carries out a workflow command, in this order:
/// <list type="number">
/// <item>the caller is its domain's workflow identity (<see cref="IWorkflowIdentities"/>), not someone acting as it, and
/// holds <see cref="ModuleWorkflows.CommandPermission"/> in this tenant;</item>
/// <item>the command id was not used before; if it was for this same command, the answer given then is returned;</item>
/// <item>the record's stored run is the command's run, the record is of the command's area, and the identity's command
/// permission covers it;</item>
/// <item>for a decision: the person holds the action's permission on the record <b>now</b>.</item>
/// </list>
/// <para>
/// The fifth check is the module's own: its data rules and <see cref="WorkflowCommandEnvelope.ExpectedVersion"/>. It then
/// saves the change and the <see cref="AppliedWorkflowCommand"/> <b>in one transaction</b>, with a unique key on the
/// command id and a concurrency check on the record's version, so a command sent twice at once changes the record once
/// and nothing that changed after these checks is overwritten.
/// </para>
/// <para>
/// The module trusts the engine about <i>who</i> decided, and checks that person's right. It does not ask the engine to
/// confirm the task.
/// </para>
/// <para>Use it in the module's scope: <c>services.AddScoped&lt;WorkflowCommandGuard&gt;()</c>.</para>
/// </summary>
public sealed class WorkflowCommandGuard(IWorkflowIdentities identities, IAccessScopes access)
{
    /// <summary>The longest command input.</summary>
    public const int MaxInputChars = 64_000;

    /// <param name="manifest">The module's own manifest.</param>
    public async Task<WorkflowCommandCheck> CheckAsync(ModuleManifest manifest, WorkflowCommandCall call,
        IWorkflowCommandRecords records, CancellationToken ct = default)
    {
        var workflows = manifest.Workflows
            ?? throw new InvalidOperationException($"Module '{manifest.Id}' declares no workflows.");
        var action = workflows.Action(call.ActionKey, call.ActionVersion)
            ?? throw new InvalidOperationException($"Module '{manifest.Id}' declares no action '{call.ActionKey}' version {call.ActionVersion}.");

        // 1. Who is calling, before anything about the command or a record is read.
        var engine = identities.ClientIdOf(workflows.Domain.Key);
        if (!await WorkflowCaller.IsEngineAsync(engine, workflows, access, ct))
            return WorkflowCommandCheck.Refused(StatusCodes.Status403Forbidden, WorkflowRefusal.Caller,
                "Only the workflow identity of this module's domain sends workflow commands.");

        if (Shape(action, call, out var errors) is { } problem)
            return WorkflowCommandCheck.Refused(StatusCodes.Status400BadRequest, WorkflowRefusal.Invalid, problem, errors);
        var command = call.Command!;

        // 2. Applied before?
        var hash = Hash(call);
        if (await records.FindAppliedAsync(command.CommandId, ct) is { } applied)
            return string.Equals(applied.RequestHash, hash, StringComparison.Ordinal)
                ? WorkflowCommandCheck.Replayed(applied.Response)
                : WorkflowCommandCheck.Refused(StatusCodes.Status409Conflict, WorkflowRefusal.CommandIdReused,
                    $"Command '{command.CommandId}' was already used for something else.");

        // 3. The record, its run and its area.
        var wrongRecord = WorkflowCommandCheck.Refused(StatusCodes.Status403Forbidden, WorkflowRefusal.Record,
            "This run may not change that record.");
        if (!RunRecordRef.TryParse(command.Record, out var record)
            || !string.Equals(record.Module, manifest.Id, StringComparison.Ordinal)
            || !string.Equals(record.Type, action.RecordType, StringComparison.Ordinal)
            || (WorkflowCaller.HasId(action.Path) && !string.Equals(call.RouteRecordId, record.Id, StringComparison.Ordinal)))
            return wrongRecord;
        var state = await records.FindRecordAsync(record, ct);
        if (state is null || state.RunId is null || !string.Equals(state.RunId, command.RunId, StringComparison.Ordinal)
            || !string.Equals(state.Area, command.Area, StringComparison.Ordinal))
            return wrongRecord;
        if (!await access.HasPermissionAsync(workflows.CommandPermission, state.Scopes, ct))
            return WorkflowCommandCheck.Refused(StatusCodes.Status403Forbidden, WorkflowRefusal.Caller,
                "The workflow identity may not send commands for this record.");

        // 4. The person who decided, as they are now.
        if (command.Decision is { } decision)
        {
            if (action.DecisionPermission is not { } permission)
                return Decision(StatusCodes.Status400BadRequest, "This action takes no decision.");
            if (string.Equals(decision.UserId, engine, StringComparison.Ordinal))
                return Decision(StatusCodes.Status403Forbidden, "A decision is a person's, never the workflow identity's own.");
            if (!await access.UserHasPermissionAsync(decision.UserId, permission, state.Scopes, ct))
                return Decision(StatusCodes.Status403Forbidden, "That person may not decide this on this record.");
        }
        else if (action.DecisionRequired)
            return Decision(StatusCodes.Status400BadRequest, "This action carries out a person's decision: send it.");

        return WorkflowCommandCheck.Accept(new(action, command, record, state, hash));

        static WorkflowCommandCheck Decision(int status, string detail) =>
            WorkflowCommandCheck.Refused(status, WorkflowRefusal.Decision, detail);
    }

    /// <summary>What is wrong with the command itself, before anything is read.</summary>
    private static string? Shape(WorkflowActionDefinition action, WorkflowCommandCall call, out IReadOnlyList<DecisionFieldError> errors)
    {
        errors = [];
        if (call.Command is not { } command) return "Send a command.";
        if (!RunRecordRef.IsSafeId(command.CommandId)) return "commandId: 1 to 128 letters, digits, '-', '_', '.' or ':'.";
        if (!RunRecordRef.IsSafeId(command.RunId)) return "runId: 1 to 128 letters, digits, '-', '_', '.' or ':'.";
        if (string.IsNullOrWhiteSpace(command.Record)) return "record is required.";
        if (string.IsNullOrWhiteSpace(command.Area) || command.Area.Length > RunRecordRef.MaxIdLength)
            return $"area: 1 to {RunRecordRef.MaxIdLength} characters.";
        if (command.Decision is { } decision && (string.IsNullOrWhiteSpace(decision.UserId)
                || decision.UserId.Length > RunRecordRef.MaxIdLength || !RunRecordRef.IsSafeId(decision.TaskId)))
            return "A decision names the person (userId) and the task they answered (taskId).";

        var input = command.Input is { ValueKind: not (JsonValueKind.Null or JsonValueKind.Undefined) } given ? given : (JsonElement?)null;
        if (input is { } sized && sized.GetRawText().Length > MaxInputChars) return $"input is longer than {MaxInputChars} characters.";
        if (action.InputSchema is null)
        {
            if (input is { } extra && !(extra.ValueKind == JsonValueKind.Object && !extra.EnumerateObject().Any()))
                return "This action takes no input.";
            return null;
        }
        // The host refused a schema it cannot read at install, so a failure here refuses every command.
        if (!DecisionSchema.TryRead(action.InputSchema, out var fields, out _)) return "The action's input schema cannot be read.";
        errors = DecisionSchema.Validate(fields, input);
        return errors.Count > 0 ? "The input does not fit the action." : null;
    }

    /// <summary>The same for the same command, however its JSON is written (member order, spacing).</summary>
    private static string Hash(WorkflowCommandCall call)
    {
        var command = call.Command!;
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartArray();
            writer.WriteStringValue(call.ActionKey);
            writer.WriteNumberValue(call.ActionVersion);
            writer.WriteStringValue(command.CommandId);
            writer.WriteStringValue(command.RunId);
            writer.WriteStringValue(command.Record);
            writer.WriteStringValue(command.Area);
            writer.WriteNumberValue(command.ExpectedVersion);
            writer.WriteStringValue(command.Decision?.UserId);
            writer.WriteStringValue(command.Decision?.TaskId);
            if (command.Input is { ValueKind: JsonValueKind.Object } input) Canonical(writer, input);
            else writer.WriteNullValue();
            writer.WriteEndArray();
        }
        return Convert.ToHexStringLower(SHA256.HashData(buffer.WrittenSpan));
    }

    private static void Canonical(Utf8JsonWriter writer, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var property in value.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(property.Name);
                    Canonical(writer, property.Value);
                }
                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in value.EnumerateArray()) Canonical(writer, item);
                writer.WriteEndArray();
                break;
            default:
                value.WriteTo(writer);
                break;
        }
    }
}
