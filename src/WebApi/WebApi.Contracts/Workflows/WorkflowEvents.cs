using System.Text.Json;
using Microsoft.AspNetCore.Http;
using soft.square.net.WebApi.Contracts.Runs;
using soft.square.net.WebApi.Contracts.Security;

namespace soft.square.net.WebApi.Contracts.Workflows;

/// <summary>
/// The body of the integration event a module announces a workflow event with, of type <see cref="TypeOf"/>.
/// <para>
/// <b>It is only a notice.</b> The platform cannot prove which module published an integration event, so the engine
/// takes nothing from it on trust: before it starts or wakes anything it asks the module that owns the record
/// (<see cref="WorkflowEventDefinition.ConfirmPath"/>), as the domain's identity, in the event's tenant. The notice
/// carries no data for the process; that comes with the module's answer (<see cref="WorkflowEventConfirmation"/>).
/// </para>
/// </summary>
/// <param name="Event">The <see cref="WorkflowEventDefinition.Key"/> the module declares.</param>
/// <param name="Version">Its version.</param>
/// <param name="Record">The record, as <c>module:type:id</c> (<see cref="RunRecordRef"/>).</param>
/// <param name="Area">The part of the tenant that owns the record.</param>
/// <param name="Occurrence">
/// The module's own id of this happening, stored with the change that caused it and the same in every copy of the
/// notice: what makes one happening start one run.
/// </param>
public sealed record WorkflowSignal(string Event, int Version, string Record, string Area, string Occurrence)
{
    private const string Suffix = ".workflow-signal.v1";

    /// <summary>The pattern the engine subscribes to, for every module's notices.</summary>
    public const string Pattern = "#" + Suffix;

    /// <summary>The integration event type of a module's notices: <c>{module}.workflow-signal.v1</c>.</summary>
    public static string TypeOf(string moduleId) => moduleId + Suffix;
}

/// <summary>
/// What the engine asks on an event's confirm route before it acts on a notice. Which event it is, the route says.
/// </summary>
/// <param name="Occurrence">The notice's <see cref="WorkflowSignal.Occurrence"/>.</param>
/// <param name="RunId">
/// For a start: the id the engine offers for the new run. For a signal: the run it is about to wake.
/// </param>
/// <param name="Record">The record, as <c>module:type:id</c>.</param>
/// <param name="Area">The record's area, as the notice says.</param>
public sealed record WorkflowEventConfirmRequest(string Occurrence, string RunId, string Record, string Area);

/// <summary>The module's yes, from its own data. Anything it does not confirm gets <see cref="WorkflowRefusal.NotConfirmed"/>.</summary>
/// <param name="RunId">
/// For a start: the run stored for this occurrence — the offered id the first time, and that first id ever after, even
/// when another is offered. The engine uses this one and starts it only if it has no run of this id. For a signal: the
/// run asked about.
/// </param>
/// <param name="Record">The record, as <c>module:type:id</c>.</param>
/// <param name="Area">The record's area.</param>
/// <param name="Definition">
/// For a start: the id of the workflow definition the module wants for this record
/// (<see cref="RunRecordRef.IsSafeId"/>). The engine does not choose it. Null for a signal.
/// </param>
/// <param name="Payload">The event's data, as the event's payload schema describes it (a JSON object).</param>
public sealed record WorkflowEventConfirmation(
    string RunId, string Record, string Area, string? Definition = null, JsonElement? Payload = null);

/// <summary>One call of an event's confirm route.</summary>
/// <param name="EventKey">The declared event this route serves.</param>
/// <param name="EventVersion">Its version.</param>
/// <param name="RouteRecordId">The route's <c>{id}</c> value; required exactly when the confirm path has one.</param>
/// <param name="Request">The body.</param>
public sealed record WorkflowEventCall(string EventKey, int EventVersion, string? RouteRecordId, WorkflowEventConfirmRequest? Request);

/// <summary>A confirmation request that passed the checks: what the module now answers from its own data.</summary>
public sealed record WorkflowEventAccepted(
    WorkflowEventDefinition Event, WorkflowEventConfirmRequest Request, RunRecordRef Record, WorkflowRecordState State);

/// <summary>
/// The result of <see cref="WorkflowEventGuard.CheckAsync"/>: exactly one of <see cref="Refusal"/> (answer with it) and
/// <see cref="Accepted"/> (the module's part).
/// </summary>
public sealed record WorkflowEventCheck
{
    private WorkflowEventCheck() { }

    public WorkflowRefusal? Refusal { get; private init; }
    public WorkflowEventAccepted? Accepted { get; private init; }

    internal static WorkflowEventCheck Refused(WorkflowRefusal refusal) => new() { Refusal = refusal };

    internal static WorkflowEventCheck Accept(WorkflowEventAccepted accepted) => new() { Accepted = accepted };
}

/// <summary>
/// The checks every module makes before it confirms a workflow event, in this order:
/// <list type="number">
/// <item>the caller is its domain's workflow identity, not someone acting as it, and holds
/// <see cref="ModuleWorkflows.CommandPermission"/> in this tenant;</item>
/// <item>the record is the module's, of the event's type, of the named area, and the identity's command permission
/// covers it; for a signal, the record's stored run is the run asked about.</item>
/// </list>
/// <para>
/// The rest is the module's own: it raised this <see cref="WorkflowEventConfirmRequest.Occurrence"/> of this event for
/// this record, else <see cref="WorkflowRefusal.NotConfirmed"/>.
/// </para>
/// <para>
/// <b>Start:</b> when the occurrence has no run yet, the module stores the offered run id for the occurrence and on the
/// record (<see cref="WorkflowRecordState.RunId"/>, which commands are checked against) <b>in one transaction</b>, so
/// that of two requests at once one id wins. When the occurrence has a run, it changes nothing and answers that id.
/// </para>
/// <para><b>Signal:</b> confirming changes nothing, so it can be asked again.</para>
/// <para>Use it in the module's scope: <c>services.AddScoped&lt;WorkflowEventGuard&gt;()</c>.</para>
/// </summary>
public sealed class WorkflowEventGuard(IWorkflowIdentities identities, IAccessScopes access)
{
    /// <param name="manifest">The module's own manifest.</param>
    public async Task<WorkflowEventCheck> CheckAsync(ModuleManifest manifest, WorkflowEventCall call,
        IWorkflowRecords records, CancellationToken ct = default)
    {
        var workflows = manifest.Workflows
            ?? throw new InvalidOperationException($"Module '{manifest.Id}' declares no workflows.");
        var declared = workflows.Event(call.EventKey, call.EventVersion)
            ?? throw new InvalidOperationException($"Module '{manifest.Id}' declares no event '{call.EventKey}' version {call.EventVersion}.");
        var starts = declared.Kind switch
        {
            WorkflowEventKinds.Start => true,
            WorkflowEventKinds.Signal => false,
            _ => throw new InvalidOperationException($"Event '{declared.Key}' of '{manifest.Id}' is neither a start nor a signal.")
        };

        var engine = identities.ClientIdOf(workflows.Domain.Key);
        if (!await WorkflowCaller.IsEngineAsync(engine, workflows, access, ct))
            return WorkflowEventCheck.Refused(new(StatusCodes.Status403Forbidden, WorkflowRefusal.Caller,
                "Only the workflow identity of this module's domain confirms its events."));

        if (Shape(call) is { } problem)
            return WorkflowEventCheck.Refused(new(StatusCodes.Status400BadRequest, WorkflowRefusal.Invalid, problem));
        var request = call.Request!;

        var no = WorkflowEventCheck.Refused(WorkflowRefusal.NotConfirmed);
        if (!RunRecordRef.TryParse(request.Record, out var record)
            || !string.Equals(record.Module, manifest.Id, StringComparison.Ordinal)
            || !string.Equals(record.Type, declared.RecordType, StringComparison.Ordinal)
            || (WorkflowCaller.HasId(declared.ConfirmPath) && !string.Equals(call.RouteRecordId, record.Id, StringComparison.Ordinal)))
            return no;
        var state = await records.FindRecordAsync(record, ct);
        if (state is null || !string.Equals(state.Area, request.Area, StringComparison.Ordinal)
            || (!starts && !string.Equals(state.RunId, request.RunId, StringComparison.Ordinal))
            || !await access.HasPermissionAsync(workflows.CommandPermission, state.Scopes, ct))
            return no;

        return WorkflowEventCheck.Accept(new(declared, request, record, state));
    }

    private static string? Shape(WorkflowEventCall call)
    {
        if (call.Request is not { } request) return "Send the occurrence to confirm.";
        if (!RunRecordRef.IsSafeId(request.Occurrence)) return "occurrence: 1 to 128 letters, digits, '-', '_', '.' or ':'.";
        if (!RunRecordRef.IsSafeId(request.RunId)) return "runId: 1 to 128 letters, digits, '-', '_', '.' or ':'.";
        if (string.IsNullOrWhiteSpace(request.Record)) return "record is required.";
        return string.IsNullOrWhiteSpace(request.Area) || request.Area.Length > RunRecordRef.MaxIdLength
            ? $"area: 1 to {RunRecordRef.MaxIdLength} characters."
            : null;
    }
}

/// <summary>What the command checks and the event checks have in common.</summary>
internal static class WorkflowCaller
{
    /// <summary>The caller is the named engine itself, with the module's command permission in this tenant.</summary>
    public static async Task<bool> IsEngineAsync(string? engine, ModuleWorkflows workflows, IAccessScopes access, CancellationToken ct) =>
        !string.IsNullOrWhiteSpace(engine) && !access.IsActing && string.Equals(access.UserId, engine, StringComparison.Ordinal)
        && await access.HasPermissionAsync(workflows.CommandPermission, ct);

    public static bool HasId(string path) => path.Split('/').Contains(WorkflowActionDefinition.IdPlaceholder);
}
