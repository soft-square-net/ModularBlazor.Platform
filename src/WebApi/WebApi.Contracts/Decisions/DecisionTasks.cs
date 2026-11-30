using System.Text.Json;
using System.Text.Json.Serialization;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.WorkItems;

namespace soft.square.net.WebApi.Contracts.Decisions;

/// <summary>
/// A decision task: a question one person must answer (a choice, and optionally a few fields), whatever module asks it.
/// The module that creates a task owns it: it stores it, publishes it as a work item of the type
/// <see cref="WorkItemType"/> (so "My work" lists it and the client opens its dialog), serves it and takes the answer on
/// <list type="bullet">
/// <item><c>GET /api/{prefix}/decisions/{id}</c> answers a <see cref="DecisionTaskView"/>;</item>
/// <item><c>POST /api/{prefix}/decisions/{id}/answer</c> takes a <see cref="DecisionAnswerRequest"/> and answers 200 with
/// the answered <see cref="DecisionTaskView"/>.</item>
/// </list>
/// Both routes ask only for a signed-in caller of the tenant and then <see cref="DecisionAccess"/>: a caller who may not
/// answer gets 404, as for a task that does not exist. An answered or cancelled task is refused with 409 and a
/// <see cref="DecisionProblem"/>; answers that do not fit the task with 400. <b>An answer grants nothing</b>: it is a
/// person's say in a process, never a permission for what the process does next.
/// </summary>
public static class DecisionTasks
{
    /// <summary>
    /// The work-item type of every decision task, in every module: <c>{module}:decision:{id}</c>. "My work" tells the
    /// people a new open one is assigned to (the live message <see cref="RequestedMessage"/>).
    /// </summary>
    public const string WorkItemType = "decision";

    /// <summary>
    /// The live message "My work" sends on <c>user:{id}</c> when a decision task becomes someone's: the payload is
    /// <c>{"item":"module:decision:id","title":"…","titles":{"en":"…","ar":"…"},"page":"my-work/decisions/…"}</c>
    /// (<c>titles</c> and <c>page</c> may be null; a language that has no title shows <c>title</c>). It is a hint to show;
    /// the task is read again from its module.
    /// </summary>
    public const string RequestedMessage = "decision.requested";

    /// <summary>The work-item states of a decision task, as its events name them (and as its type declares them).</summary>
    public const string OpenState = "open";
    public const string AnsweredState = "answered";
    public const string CancelledState = "cancelled";

    /// <summary>The client's page of a task of the module under <paramref name="routePrefix"/>, for the work-item type's
    /// <see cref="WorkItemTypeDefinition.PagePattern"/>.</summary>
    public static string PagePattern(string routePrefix) => $"my-work/decisions/{routePrefix}/{WorkItemTypeDefinition.IdPlaceholder}";

    public const int MaxChoices = 8;
    public const int MaxChoiceKey = 40;

    /// <summary>A choice's key: lowercase or uppercase letters, digits, '-' and '_', starting with a letter.</summary>
    public static bool IsValidChoiceKey(string? key) =>
        key is { Length: > 0 and <= MaxChoiceKey } && char.IsAsciiLetter(key[0]) &&
        key.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
}

/// <summary>One answer the asker offers. <see cref="Key"/> never changes with the language: it is what the process follows.</summary>
/// <param name="Titles">The choice's label by language (<c>en</c> required, <c>ar</c>).</param>
public sealed record DecisionChoice(string Key, IReadOnlyDictionary<string, string> Titles)
{
    /// <summary>The dialog shows it as a refusing or destructive action (reject, kill).</summary>
    public bool Destructive { get; init; }
}

/// <summary>
/// Who may answer: one person (<see cref="UserId"/>), whoever holds a role on a running shift of a unit now
/// (<see cref="UnitId"/> and <see cref="Permission"/>), or whoever may approve a record (<see cref="Approvers"/>).
/// Exactly one of the three.
/// <para>
/// The platform knows a shift role by what it grants: while a person is checked in, their shift gives them the role's
/// permissions in the scope <c>unit:{id}</c>, with a source <c>shift:{id}</c> (see <see cref="GrantSources"/>). So a
/// role is named by a permission it grants, and everyone whose shift grants that permission in the unit may answer.
/// A standing grant, a grant for the whole tenant or for a unit above or below does not count. A record's approvers
/// count more: see <see cref="ApproverRule"/>.
/// </para>
/// </summary>
public sealed record DecisionAssignee
{
    public string? UserId { get; init; }

    /// <summary>The unit, exactly as the shift grants write its scope (<c>unit:{UnitId}</c>).</summary>
    public string? UnitId { get; init; }

    /// <summary>A permission the role grants on its shifts, e.g. <c>content.review</c>.</summary>
    public string? Permission { get; init; }

    /// <summary>
    /// Whoever may approve a record: positions and shifts, in its unit or one above (<see cref="ApproverRule"/>). A task
    /// with this assignee publishes the rule with its work item (<see cref="WorkItemSnapshot.Approvers"/>).
    /// </summary>
    public ApproverRule? Approvers { get; init; }

    public static DecisionAssignee User(string userId) => new() { UserId = userId };

    public static DecisionAssignee RecordApprovers(ApproverRule rule) => new() { Approvers = rule };

    public static DecisionAssignee ShiftRole(string unitId, string permission) => new() { UnitId = unitId, Permission = permission };

    [JsonIgnore]
    public bool IsValid => Approvers is { } rule
        ? string.IsNullOrWhiteSpace(UserId) && string.IsNullOrWhiteSpace(UnitId) && string.IsNullOrWhiteSpace(Permission)
          && rule.IsValid()
        : !string.IsNullOrWhiteSpace(UserId)
            ? string.IsNullOrWhiteSpace(UnitId) && string.IsNullOrWhiteSpace(Permission)
            : !string.IsNullOrWhiteSpace(UnitId) && !string.IsNullOrWhiteSpace(Permission);

    /// <summary>
    /// The same assignee as a work item's: a user, a role (the permission; the item's unit is the unit), or a record's
    /// approvers (the permission; set <see cref="WorkItemSnapshot.Approvers"/> to <see cref="Approvers"/> as well).
    /// </summary>
    public WorkItemAssignee ToWorkItemAssignee() =>
        Approvers is { } rule ? WorkItemAssignee.Approvers(rule.Permission)
        : UserId is { Length: > 0 } user ? WorkItemAssignee.User(user)
        : WorkItemAssignee.Role(Permission!);
}

/// <summary>The run of a process that asks: the module that runs it and the run's id there.</summary>
public sealed record DecisionRunRef(string Module, string RunId);

[JsonConverter(typeof(JsonStringEnumConverter<DecisionTaskState>))]
public enum DecisionTaskState
{
    [JsonStringEnumMemberName("open")] Open,
    [JsonStringEnumMemberName("answered")] Answered,
    /// <summary>The run ended or moved on without an answer; the task can no longer be answered.</summary>
    [JsonStringEnumMemberName("cancelled")] Cancelled
}

/// <summary>The answer that won: who, when and what.</summary>
public sealed record DecisionAnswerInfo(string Choice, string UserId, DateTimeOffset At)
{
    /// <summary>The fields answered, as the schema names them.</summary>
    public JsonElement? Fields { get; init; }
}

/// <summary>A task as its dialog reads it. Only someone who may answer it, or who did, is given one.</summary>
/// <param name="Titles">The question's title by language (<c>en</c> required, <c>ar</c>).</param>
/// <param name="Choices">In the order the dialog shows them.</param>
public sealed record DecisionTaskView(
    string Id,
    IReadOnlyDictionary<string, string> Titles,
    IReadOnlyList<DecisionChoice> Choices,
    DecisionTaskState State)
{
    /// <summary>The longer text by language; null when there is none.</summary>
    public IReadOnlyDictionary<string, string>? Messages { get; init; }

    /// <summary>The fields asked for (<see cref="DecisionSchema"/>); null when there are none.</summary>
    public JsonElement? Schema { get; init; }

    public DateTimeOffset? DueAt { get; init; }

    public DecisionRunRef? Run { get; init; }

    /// <summary>Whether this caller may answer it now.</summary>
    public bool CanAnswer { get; init; }

    /// <summary>The answer, once there is one.</summary>
    public DecisionAnswerInfo? Answer { get; init; }
}

/// <param name="Choice">The <see cref="DecisionChoice.Key"/> chosen.</param>
public sealed record DecisionAnswerRequest(string Choice)
{
    /// <summary>A JSON object with the fields; null or left out when there are none.</summary>
    public JsonElement? Fields { get; init; }
}

/// <summary>Why an answer was refused.</summary>
/// <param name="Code"><see cref="Closed"/> or <see cref="Invalid"/>.</param>
public sealed record DecisionProblem(string Code)
{
    /// <summary>409: the task was answered (the first answer wins) or cancelled.</summary>
    public const string Closed = "closed";

    /// <summary>400: the choice is not one of the task's, or a field does not fit the schema.</summary>
    public const string Invalid = "invalid-answer";

    /// <summary>The task's state, for <see cref="Closed"/>.</summary>
    public DecisionTaskState? State { get; init; }

    public IReadOnlyList<DecisionFieldError> Errors { get; init; } = [];
}

/// <summary>
/// Whether a user may answer a task <b>now</b>. A module asks it with the caller from the token
/// (<see cref="IAccessScopes.UserId"/>), never with an id the client sent, on every read and answer: a shift role ends
/// with the shift. Platform roles and workflow permissions do not count: only the assignee answers.
/// </summary>
public static class DecisionAccess
{
    public static Task<bool> MayAnswerAsync(
        DecisionAssignee assignee, string? userId, IGrantStore grants, DateTimeOffset now, CancellationToken ct = default) =>
        MayAnswerActingAsync(assignee, userId, actorId: null, grants, now, ct);

    /// <summary>
    /// <see cref="MayAnswerAsync"/> for a caller who may be impersonating: <paramref name="actorId"/> is
    /// <see cref="IAccessScopes.ActorId"/>. A record's approvers (<see cref="DecisionAssignee.Approvers"/>) refuse an
    /// excluded person acting as someone else, so a module that asks them uses this.
    /// </summary>
    public static async Task<bool> MayAnswerActingAsync(DecisionAssignee assignee, string? userId, string? actorId,
        IGrantStore grants, DateTimeOffset now, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(userId) || !assignee.IsValid) return false;
        if (assignee.Approvers is { } rule)
            return ApproverAccess.Qualifies(rule, await grants.ListAsync(userId, null, ct), userId, now, actorId);
        if (assignee.UserId is { Length: > 0 } user) return string.Equals(user, userId, StringComparison.Ordinal);
        return HoldsShiftRole(await grants.ListAsync(userId, null, ct), userId, assignee.UnitId!, assignee.Permission!, now);
    }

    /// <summary>Whether one of <paramref name="grants"/> is the user's, from a shift, active, for this permission in this unit.</summary>
    public static bool HoldsShiftRole(IEnumerable<AccessGrant> grants, string userId, string unitId, string permission, DateTimeOffset now)
    {
        var scope = AccessScope.Of(UnitScopeKind, unitId);
        return grants.Any(g => g.UserId == userId && IsShiftGrant(g) && g.IsActiveAt(now) &&
            string.Equals(g.Permission, permission, StringComparison.Ordinal) &&
            string.Equals(g.Scope, scope, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>A grant a shift wrote for someone checked in to it (<see cref="GrantSources.Shift"/>).</summary>
    public static bool IsShiftGrant(AccessGrant grant)
    {
        var prefix = GrantSources.Shift("");
        return grant.Source.Length > prefix.Length && grant.Source.StartsWith(prefix, StringComparison.Ordinal);
    }

    /// <summary>The kind of the unit scopes shift grants are written in.</summary>
    public const string UnitScopeKind = "unit";
}
