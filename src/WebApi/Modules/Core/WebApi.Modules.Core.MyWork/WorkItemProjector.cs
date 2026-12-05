using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using soft.square.net.WebApi.Contracts.Decisions;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.WorkItems;

namespace soft.square.net.WebApi.Modules.Core.MyWork;

/// <summary>
/// Applies work-item events to the read model. Events arrive more than once (the inbox drops those) and out of order, so
/// one is applied only when it is newer than the row: by <see cref="WorkItemSnapshot.Sequence"/> when both sides have it,
/// else by the time the event happened (<see cref="IntegrationEnvelope.OccurredAt"/>). Each event carries the whole item,
/// so the newest one alone is the truth. A removal wins a tie.
/// </summary>
public sealed class WorkItemProjector(MyWorkDb db, MyWorkLive live, ILogger<WorkItemProjector> log)
{
    /// <param name="previousAssignee">Who had it before this change, to tell them it left their list.</param>
    public async Task UpsertAsync(IntegrationEnvelope envelope, WorkItemSnapshot? item, WorkItemAssignee? previousAssignee, CancellationToken ct)
    {
        if (item is null || !Accepts(envelope, item.Ref)) return;
        var (row, added) = await FindAsync(item.Ref, ct);
        var at = Instant(envelope.OccurredAt);
        if (!added && !IsNewer(row, at, item.Sequence, removal: false)) return;

        var before = AssigneeOf(row);
        var beforeRule = await RuleOfAsync(item.Ref, row, ct);
        var beforeUnit = row.UnitId;
        var beforeState = added || row.RemovedAt is not null ? null : row.State;
        var (kind, assigneeId, rule) = Stored(item);
        row.Title = Cut(string.IsNullOrWhiteSpace(item.Title) ? item.Ref.Id : item.Title, WorkItemEntry.MaxTitle); // Oracle: "" is NULL
        row.Titles = TitlesJson(item.Titles);
        row.State = Cut(string.IsNullOrWhiteSpace(item.State) ? "-" : item.State, WorkItemEntry.MaxState);
        row.AssigneeKind = kind;
        row.AssigneeId = assigneeId;
        row.ApproverNamed = rule?.Named;
        row.ApproverExcluded = rule is null ? null : StoredApprovers.Excluded(rule);
        if (!StoredApprovers.Same(beforeRule, rule)) await ReplaceScopesAsync(item.Ref, rule, ct);
        row.DueAt = item.DueAt is { } due ? Instant(due) : null;
        row.UnitId = string.IsNullOrEmpty(item.UnitId) ? null : Cut(item.UnitId, WorkItemEntry.MaxUnitId);
        row.ChangedAt = at;
        row.Sequence = item.Sequence ?? row.Sequence;
        row.RemovedAt = null;
        row.Revision++;

        var after = AssigneeOf(row);
        // The event does not say which unit the previous assignee had: the one held here, else the item's.
        await live.ItemChangedAsync(item.Ref,
            [(before, beforeUnit, beforeRule), (previousAssignee, beforeUnit ?? row.UnitId, null), (after, row.UnitId, rule)], ct);

        var open = item.Ref.Type == DecisionTasks.WorkItemType && row.State == DecisionTasks.OpenState;
        if (rule is not null && open)
        {
            await AlertAsync(item.Ref, row, await live.AlertedAsync(rule, ct), await ToldAsync(item.Ref, ct), ct);
            return;
        }
        if (beforeRule is not null) db.Alerts.RemoveRange(await db.Alerts.Of(item.Ref).ToListAsync(ct));
        // Told once, when an open decision task becomes someone's, not on every later event of it.
        if (open && (beforeState != DecisionTasks.OpenState || before != after || beforeUnit != row.UnitId))
            await live.DecisionRequestedAsync(item.Ref, row.Title, TitlesOf(row.Titles), after, row.UnitId, ct);
    }

    /// <summary>The most waiting approvals looked at when who should be told may have changed.</summary>
    public const int MaxRechecked = 500;

    /// <summary>
    /// A check-in, a check-out or a membership change can change who should be told of a waiting approval (someone nearer
    /// can answer now, or the last nearer one left): those who should be and were not yet are told. A grant that starts or
    /// ends by the clock or by hand raises no event: the list shows the item, without the message.
    /// </summary>
    public async Task AlertWaitingAsync(CancellationToken ct)
    {
        var waiting = await db.Items.AsNoTracking()
            .Where(e => e.RemovedAt == null && e.AssigneeKind == StoredApprovers.Kind && e.Type == DecisionTasks.WorkItemType
                        && e.State == DecisionTasks.OpenState)
            .OrderByDescending(e => e.ChangedAt).ThenBy(e => e.Module).ThenBy(e => e.ItemId)
            .Take(MaxRechecked + 1)
            .ToListAsync(ct);
        if (waiting.Count > MaxRechecked)
        {
            log.LogWarning("More than {Count} approvals wait; the older ones are not rechecked for people to tell", MaxRechecked);
            waiting.RemoveAt(MaxRechecked);
        }
        if (waiting.Count == 0) return;

        var ids = waiting.Select(e => e.ItemId).ToArray();
        var scopes = (await db.ApproverScopes.AsNoTracking().Where(s => ids.Contains(s.ItemId)).ToListAsync(ct))
            .ToLookup(s => new WorkItemRef(s.Module, s.Type, s.ItemId));
        var told = (await db.Alerts.Where(a => ids.Contains(a.ItemId)).ToListAsync(ct))
            .ToLookup(a => new WorkItemRef(a.Module, a.Type, a.ItemId), a => a.UserId);
        var rules = new List<(WorkItemRef Item, WorkItemEntry Row, ApproverRule Rule)>();
        foreach (var row in waiting)
        {
            var item = new WorkItemRef(row.Module, row.Type, row.ItemId);
            if (StoredApprovers.Read(row, scopes[item]) is { } rule) rules.Add((item, row, rule));
        }
        // The grants are read once per permission, however many questions wait.
        foreach (var group in rules.GroupBy(r => r.Rule.Permission, StringComparer.Ordinal))
        {
            var holders = await live.HoldersAsync(group.Key, [.. group.SelectMany(r => r.Rule.AllScopes()).Distinct()], ct);
            foreach (var (item, row, rule) in group)
                await AlertAsync(item, row, live.Alerted(rule, holders), [.. told[item]], ct);
        }
    }

    private async Task AlertAsync(WorkItemRef item, WorkItemEntry row, IReadOnlyList<string> alerted, IReadOnlyCollection<string> told,
        CancellationToken ct)
    {
        var news = alerted.Except(told, StringComparer.Ordinal)
            .Where(user => user.Length <= WorkItemEntry.MaxAssigneeId).ToArray();
        if (news.Length == 0) return;
        await live.DecisionRequestedAsync(item, row.Title, TitlesOf(row.Titles), news, ct);
        db.Alerts.AddRange(news.Select(user => new WorkItemAlert
        {
            Id = Guid.NewGuid(), TenantId = db.CurrentTenantId!, Module = item.Module, Type = item.Type, ItemId = item.Id,
            UserId = user
        }));
    }

    private async Task<IReadOnlyCollection<string>> ToldAsync(WorkItemRef item, CancellationToken ct) =>
        await db.Alerts.Of(item).Select(a => a.UserId).ToListAsync(ct);

    private async Task<ApproverRule?> RuleOfAsync(WorkItemRef item, WorkItemEntry row, CancellationToken ct) =>
        row.AssigneeKind == StoredApprovers.Kind
            ? StoredApprovers.Read(row, await db.ApproverScopes.Of(item).AsNoTracking().ToListAsync(ct))
            : null;

    private async Task ReplaceScopesAsync(WorkItemRef item, ApproverRule? rule, CancellationToken ct)
    {
        db.ApproverScopes.RemoveRange(await db.ApproverScopes.Of(item).ToListAsync(ct));
        if (rule is not null) db.ApproverScopes.AddRange(StoredApprovers.Rows(db.CurrentTenantId!, item, rule));
    }

    public async Task RemoveAsync(IntegrationEnvelope envelope, WorkItemRemoved? removed, CancellationToken ct)
    {
        if (removed?.Ref is null || !Accepts(envelope, removed.Ref)) return;
        var (row, added) = await FindAsync(removed.Ref, ct);
        var at = Instant(envelope.OccurredAt);
        if (!added && !IsNewer(row, at, removed.Sequence, removal: true)) return;

        var before = added || row.RemovedAt is not null ? null : AssigneeOf(row);
        var beforeRule = before is null ? null : await RuleOfAsync(removed.Ref, row, ct);
        if (row.AssigneeKind == StoredApprovers.Kind)
        {
            await ReplaceScopesAsync(removed.Ref, null, ct);
            db.Alerts.RemoveRange(await db.Alerts.Of(removed.Ref).ToListAsync(ct));
        }
        // The row stays, as the proof that the item was gone at this moment.
        if (added) (row.Title, row.State) = (Cut(removed.Ref.Id, WorkItemEntry.MaxTitle), "-");
        row.AssigneeKind = null;
        row.AssigneeId = null;
        row.ApproverNamed = null;
        row.ApproverExcluded = null;
        row.ChangedAt = at;
        row.Sequence = removed.Sequence ?? row.Sequence;
        row.RemovedAt = at;
        row.Revision++;

        await live.ItemChangedAsync(removed.Ref, [(before, row.UnitId, beforeRule)], ct);
    }

    private static bool IsNewer(WorkItemEntry row, DateTimeOffset at, long? sequence, bool removal)
    {
        if (sequence is { } incoming && row.Sequence is { } held && incoming != held) return incoming > held;
        if (at != row.ChangedAt) return at > row.ChangedAt;
        return removal || row.RemovedAt is null;
    }

    /// <summary>The tracked row of an item, added when it is the first event of it.</summary>
    private async Task<(WorkItemEntry Row, bool Added)> FindAsync(WorkItemRef item, CancellationToken ct)
    {
        var row = await db.Items.FirstOrDefaultAsync(e => e.Module == item.Module && e.Type == item.Type && e.ItemId == item.Id, ct);
        if (row is not null) return (row, false);
        row = new WorkItemEntry { TenantId = db.CurrentTenantId!, Module = item.Module, Type = item.Type, ItemId = item.Id };
        db.Items.Add(row);
        return (row, true);
    }

    /// <summary>
    /// A module speaks for its own items only: the event type's module is the item's. A reference that can't be stored is
    /// logged and dropped, since a retry would not change it.
    /// </summary>
    private bool Accepts(IntegrationEnvelope envelope, WorkItemRef item)
    {
        var valid = WorkItemRef.TryParse(item.ToString(), out var parsed) && parsed == item
            && item.Module == WorkItemEvents.ModuleOf(envelope.Type)
            && item.Module.Length <= WorkItemEntry.MaxName && item.Type.Length <= WorkItemEntry.MaxName
            && item.Id.Length <= WorkItemEntry.MaxItemId;
        if (!valid)
            log.LogWarning("Work-item event {Id} ({Type}) dropped: '{Item}' is not a work item of that module that can be listed",
                envelope.Id, envelope.Type, item.ToString());
        return valid;
    }

    private (string? Kind, string? Id, ApproverRule? Rule) Stored(WorkItemSnapshot item)
    {
        if (item.Assignee is not { } assignee || string.IsNullOrEmpty(assignee.Id)) return (null, null, null);
        if (assignee.Id.Length > WorkItemEntry.MaxAssigneeId)
        {
            // Cutting an id could make it someone else's: leave the item with nobody.
            log.LogWarning("The assignee id of work item {Item} is too long; it is listed for nobody", item.Ref.ToString());
            return (null, null, null);
        }
        ApproverRule? rule = null;
        if (assignee.Kind == WorkItemAssigneeKind.Approvers)
        {
            // Only a decision task is listed for approvers, and only with a rule that agrees with its assignee.
            rule = item.Approvers;
            if (item.Ref.Type != DecisionTasks.WorkItemType || rule is null || !rule.IsValid() || rule.Permission != assignee.Id)
            {
                log.LogWarning("Work item {Item} names no usable approver rule; it is listed for nobody", item.Ref.ToString());
                return (null, null, null);
            }
        }
        return (assignee.Kind.ToString().ToLowerInvariant(), assignee.Id, rule);
    }

    internal static WorkItemAssignee? AssigneeOf(WorkItemEntry row) =>
        row.AssigneeId is { } id && Enum.TryParse<WorkItemAssigneeKind>(row.AssigneeKind, ignoreCase: true, out var kind)
            ? new WorkItemAssignee(kind, id)
            : null;

    private static DateTimeOffset Instant(DateTimeOffset value)
    {
        var ticks = value.UtcTicks;
        return new DateTimeOffset(ticks - ticks % TimeSpan.TicksPerMicrosecond, TimeSpan.Zero);
    }

    private static string Cut(string text, int length) => text.Length <= length ? text : text[..length];

    /// <summary>
    /// The titles by language as stored: languages are lowercase codes (<c>ar</c>, <c>en-gb</c>), empty titles are left
    /// out, each title is cut like <see cref="WorkItemEntry.Title"/>, and languages that would take the JSON past
    /// <see cref="WorkItemEntry.MaxTitles"/> are left out (in code order). Null when nothing is left.
    /// </summary>
    internal static string? TitlesJson(IReadOnlyDictionary<string, string>? titles)
    {
        if (titles is null) return null;
        var valid = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (language, title) in titles)
        {
            var code = language?.Trim().ToLowerInvariant();
            if (code is not { Length: > 0 and <= 16 } || !code.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-')
                || string.IsNullOrWhiteSpace(title))
                continue;
            valid[code] = Cut(title, WorkItemEntry.MaxTitle);
        }
        var kept = new SortedDictionary<string, string>(StringComparer.Ordinal);
        string? json = null;
        foreach (var (code, title) in valid)
        {
            kept[code] = title;
            var next = JsonSerializer.Serialize(kept, StoredJson);
            if (next.Length > WorkItemEntry.MaxTitles)
            {
                kept.Remove(code);
                continue;
            }
            json = next;
        }
        return json;
    }

    /// <summary>Letters as they are (Arabic stays one character, not \uXXXX): the column is read only by this module.</summary>
    private static readonly JsonSerializerOptions StoredJson = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The stored titles back as a dictionary; null when none (or not readable).</summary>
    internal static IReadOnlyDictionary<string, string>? TitlesOf(string? json)
    {
        if (string.IsNullOrEmpty(json)) return null;
        try { return JsonSerializer.Deserialize<Dictionary<string, string>>(json); }
        catch (JsonException) { return null; }
    }
}

public sealed class WorkItemAssignedHandler(WorkItemProjector projector) : IIntegrationEventHandler
{
    public Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct)
    {
        var data = envelope.DataAs<WorkItemAssigned>();
        return projector.UpsertAsync(envelope, data.Item, data.PreviousAssignee, ct);
    }
}

public sealed class WorkItemStateChangedHandler(WorkItemProjector projector) : IIntegrationEventHandler
{
    public Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct) =>
        projector.UpsertAsync(envelope, envelope.DataAs<WorkItemStateChanged>().Item, previousAssignee: null, ct);
}

public sealed class WorkItemRemovedHandler(WorkItemProjector projector) : IIntegrationEventHandler
{
    public Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct) =>
        projector.RemoveAsync(envelope, envelope.DataAs<WorkItemRemoved>(), ct);
}

/// <summary>
/// A membership started, changed or ended: which unit items are the person's may have changed, so their page reads the
/// list again. Nothing is stored: who belongs to a unit is asked each time the list is read.
/// </summary>
public sealed class MembershipHandler(MyWorkLive live, WorkItemProjector projector) : IIntegrationEventHandler
{
    public async Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct)
    {
        if (envelope.Data.ValueKind != JsonValueKind.Object || !envelope.Data.TryGetProperty("subject", out var user)
            || user.ValueKind != JsonValueKind.String || user.GetString() is not { Length: > 0 } userId)
            return;
        live.UserChanged(userId);
        await projector.AlertWaitingAsync(ct);
    }
}

/// <summary>A check-in or check-out changes which shift items are the person's: their page reads the list again.</summary>
public sealed class ShiftAttendanceHandler(MyWorkLive live, WorkItemProjector projector) : IIntegrationEventHandler
{
    public async Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct)
    {
        if (envelope.Data.ValueKind != JsonValueKind.Object || !envelope.Data.TryGetProperty("userId", out var user)
            || user.ValueKind != JsonValueKind.String || user.GetString() is not { Length: > 0 } userId)
            return;
        live.UserChanged(userId);
        await projector.AlertWaitingAsync(ct);
    }
}
