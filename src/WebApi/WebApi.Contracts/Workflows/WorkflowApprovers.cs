using Microsoft.AspNetCore.Http;
using soft.square.net.WebApi.Contracts.Decisions;
using soft.square.net.WebApi.Contracts.Runs;
using soft.square.net.WebApi.Contracts.Security;

namespace soft.square.net.WebApi.Contracts.Workflows;

/// <summary>What the engine sends to an action's <see cref="WorkflowActionDefinition.ApproversPath"/>.</summary>
/// <param name="RunId">The run that asks; it must be the run stored on the record.</param>
/// <param name="Record">The record, as <c>module:type:id</c>.</param>
/// <param name="Area">The record's area.</param>
/// <param name="UserId">With <paramref name="Choice"/>: the person whose answer the engine is about to accept.</param>
/// <param name="Choice">The choice they made.</param>
public sealed record WorkflowApproversRequest(string RunId, string Record, string Area, string? UserId = null, string? Choice = null);

/// <summary>The module's answer: who may decide about the record now.</summary>
/// <param name="Levels">
/// The record's access scopes by nearness, nearest first (<see cref="ApproverRule.Levels"/>). Each must be a scope of the
/// record (<see cref="WorkflowRecordState.Scopes"/>), which is what the command is checked against later.
/// </param>
public sealed record WorkflowApproversResponse(IReadOnlyList<IReadOnlyList<string>> Levels)
{
    /// <summary>See <see cref="ApproverRule.Named"/>.</summary>
    public string? Named { get; init; }

    /// <summary>See <see cref="ApproverRule.Excluded"/>.</summary>
    public IReadOnlyList<string> Excluded { get; init; } = [];

    /// <summary>
    /// The module refuses this user's choice (<see cref="WorkflowApproversRequest.UserId"/>): the engine does not accept
    /// the answer, and the question stays open for others. A module can only narrow who qualifies, never add to it.
    /// </summary>
    public bool Refused { get; init; }

    /// <summary>
    /// The rule the engine applies, or null when this answer cannot be used. The permission is the one the action
    /// declares (<see cref="WorkflowActionDefinition.DecisionPermission"/>): an answer cannot name another.
    /// </summary>
    public ApproverRule? ToRule(WorkflowActionDefinition action)
    {
        if (action.DecisionPermission is not { } permission) return null;
        var rule = new ApproverRule(permission, Levels) { Named = Named, Excluded = Excluded ?? [] };
        return rule.IsValid() ? rule : null;
    }
}

/// <summary>One call of an action's approvers route.</summary>
/// <param name="ActionKey">The declared action this route serves.</param>
/// <param name="ActionVersion">Its version.</param>
/// <param name="RouteRecordId">The route's <c>{id}</c> value; required exactly when the path has one.</param>
/// <param name="Request">The body.</param>
public sealed record WorkflowApproversCall(string ActionKey, int ActionVersion, string? RouteRecordId, WorkflowApproversRequest? Request);

/// <summary>A request that passed the checks: what the module now answers.</summary>
public sealed record WorkflowApproversAccepted(
    WorkflowActionDefinition Action, WorkflowApproversRequest Request, RunRecordRef Record, WorkflowRecordState State)
{
    /// <summary>The answer to send, checked.</summary>
    /// <exception cref="InvalidOperationException">
    /// The module's own mistake: a rule that is not valid (<see cref="ApproverRule.IsValid"/>), or a level's scope that is
    /// not one of the record's.
    /// </exception>
    public WorkflowApproversResponse Answer(IReadOnlyList<IReadOnlyList<string>> levels, string? named = null,
        IReadOnlyList<string>? excluded = null, bool refused = false)
    {
        var response = new WorkflowApproversResponse(levels) { Named = named, Excluded = excluded ?? [], Refused = refused };
        var rule = response.ToRule(Action)
            ?? throw new InvalidOperationException($"The approvers of action '{Action.Key}' are not a valid rule.");
        if (rule.AllScopes().Any(scope => !State.Scopes.Contains(scope, StringComparer.OrdinalIgnoreCase)))
            throw new InvalidOperationException(
                $"The approvers of action '{Action.Key}' name a scope that is not the record's: the command would be refused.");
        return response;
    }
}

/// <summary>The result of <see cref="WorkflowApproversGuard.CheckAsync"/>: a refusal to answer with, or a request to answer.</summary>
public sealed record WorkflowApproversCheck
{
    private WorkflowApproversCheck() { }

    public WorkflowRefusal? Refusal { get; private init; }
    public WorkflowApproversAccepted? Accepted { get; private init; }

    internal static WorkflowApproversCheck Refuse(int status, string code, string detail) => new() { Refusal = new(status, code, detail) };

    internal static WorkflowApproversCheck Accept(WorkflowApproversAccepted accepted) => new() { Accepted = accepted };
}

/// <summary>
/// The checks every module makes before it says who may decide about a record: the caller is its domain's workflow
/// identity, not someone acting as it, and holds <see cref="ModuleWorkflows.CommandPermission"/> in this tenant; and the
/// record's stored run is the asking run, the record is of the named area, and the identity's command permission covers
/// it. Asking changes nothing.
/// <para>
/// The module then answers with <see cref="WorkflowApproversAccepted.Answer"/>. When the request names a user and a
/// choice, it may refuse that answer (a limit on an amount, say), asking other modules if it needs to.
/// </para>
/// <para>Use it in the module's scope: <c>services.AddScoped&lt;WorkflowApproversGuard&gt;()</c>.</para>
/// </summary>
public sealed class WorkflowApproversGuard(IWorkflowIdentities identities, IAccessScopes access)
{
    /// <summary>The longest choice (<see cref="DecisionTasks.MaxChoiceKey"/>).</summary>
    private const int MaxChoice = DecisionTasks.MaxChoiceKey;

    /// <param name="manifest">The module's own manifest.</param>
    public async Task<WorkflowApproversCheck> CheckAsync(ModuleManifest manifest, WorkflowApproversCall call,
        IWorkflowRecords records, CancellationToken ct = default)
    {
        var workflows = manifest.Workflows
            ?? throw new InvalidOperationException($"Module '{manifest.Id}' declares no workflows.");
        var action = workflows.Action(call.ActionKey, call.ActionVersion)
            ?? throw new InvalidOperationException($"Module '{manifest.Id}' declares no action '{call.ActionKey}' version {call.ActionVersion}.");
        if (action.ApproversPath is not { } path)
            throw new InvalidOperationException($"Action '{action.Key}' of '{manifest.Id}' declares no approvers path.");

        var engine = identities.ClientIdOf(workflows.Domain.Key);
        if (!await WorkflowCaller.IsEngineAsync(engine, workflows, access, ct))
            return WorkflowApproversCheck.Refuse(StatusCodes.Status403Forbidden, WorkflowRefusal.Caller,
                "Only the workflow identity of this module's domain asks who may decide.");

        if (Shape(call) is { } problem)
            return WorkflowApproversCheck.Refuse(StatusCodes.Status400BadRequest, WorkflowRefusal.Invalid, problem);
        var request = call.Request!;

        var wrongRecord = WorkflowApproversCheck.Refuse(StatusCodes.Status404NotFound, WorkflowRefusal.Record,
            "There is no such record for this run.");
        if (!RunRecordRef.TryParse(request.Record, out var record)
            || !string.Equals(record.Module, manifest.Id, StringComparison.Ordinal)
            || !string.Equals(record.Type, action.RecordType, StringComparison.Ordinal)
            || (WorkflowCaller.HasId(path) && !string.Equals(call.RouteRecordId, record.Id, StringComparison.Ordinal)))
            return wrongRecord;
        var state = await records.FindRecordAsync(record, ct);
        if (state is null || state.RunId is null || !string.Equals(state.RunId, request.RunId, StringComparison.Ordinal)
            || !string.Equals(state.Area, request.Area, StringComparison.Ordinal)
            || !await access.HasPermissionAsync(workflows.CommandPermission, state.Scopes, ct))
            return wrongRecord;

        return WorkflowApproversCheck.Accept(new(action, request, record, state));
    }

    private static string? Shape(WorkflowApproversCall call)
    {
        if (call.Request is not { } request) return "Send the run and record to ask about.";
        if (!RunRecordRef.IsSafeId(request.RunId)) return "runId: 1 to 128 letters, digits, '-', '_', '.' or ':'.";
        if (string.IsNullOrWhiteSpace(request.Record)) return "record is required.";
        if (string.IsNullOrWhiteSpace(request.Area) || request.Area.Length > RunRecordRef.MaxIdLength)
            return $"area: 1 to {RunRecordRef.MaxIdLength} characters.";
        if ((request.UserId is null) != (request.Choice is null)) return "userId and choice go together.";
        if (request.UserId is { } user && (string.IsNullOrWhiteSpace(user) || user.Length > ApproverRule.MaxText))
            return $"userId: 1 to {ApproverRule.MaxText} characters.";
        return request.Choice is { } choice && (choice.Length is 0 or > MaxChoice) ? $"choice: 1 to {MaxChoice} characters." : null;
    }
}
