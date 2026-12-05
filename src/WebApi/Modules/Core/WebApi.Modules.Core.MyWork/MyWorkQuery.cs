using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Contracts.Decisions;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Units;
using soft.square.net.WebApi.Contracts.WorkItems;

namespace soft.square.net.WebApi.Modules.Core.MyWork;

/// <param name="Item">The item: <c>{"module":…,"type":…,"id":…}</c>.</param>
/// <param name="State">The owning module's state name.</param>
/// <param name="Closed">The owner declares the state closed.</param>
/// <param name="Assignee">The caller, a shift the caller is checked in to, a unit the caller is a member of, or (for a
/// decision task) a shift role the caller holds in the item's unit.</param>
/// <param name="Page">The item's page in the client app (relative), or null when its module declares none.</param>
/// <param name="ChangedAt">When the last change the list knows of happened.</param>
public sealed record MyWorkItem(
    WorkItemRef Item,
    string Title,
    string State,
    bool Closed,
    WorkItemAssignee Assignee,
    DateTimeOffset? DueAt,
    string? UnitId,
    string? Page,
    DateTimeOffset ChangedAt)
{
    /// <summary>The item's title by language, when its module gives it; <see cref="Title"/> otherwise.</summary>
    public IReadOnlyDictionary<string, string>? Titles { get; init; }

    /// <summary>The type's name by language, when its module declares one.</summary>
    public IReadOnlyDictionary<string, string>? TypeTitles { get; init; }

    /// <summary>This item's state by language, when its module declares it.</summary>
    public IReadOnlyDictionary<string, string>? StateTitles { get; init; }

    /// <summary>
    /// An open decision for a record's approvers that the caller may answer but was not the one to be told: someone nearer
    /// the record, or the person it names, is. The page lists these apart ("I can also decide").
    /// </summary>
    public bool AlsoCanDecide { get; init; }
}

/// <param name="Total">Every matching item, of which <paramref name="Items"/> is one page.</param>
/// <param name="ShiftIds">The shifts whose items are included: those the caller is checked in to now.</param>
public sealed record MyWorkList(IReadOnlyList<MyWorkItem> Items, int Total, IReadOnlyList<string> ShiftIds)
{
    /// <summary>
    /// The units whose items are included, with their names: those the caller is a current direct member of, among the
    /// units that have items. Empty without a module that knows the members (Organization).
    /// </summary>
    public IReadOnlyList<MemberUnit> Units { get; init; } = [];
}

public sealed class MyWorkQuery(MyWorkDb db, IGrantStore grants, IUnitMemberships memberships, IWorkItemTypeCatalog catalog, TimeProvider clock)
{
    public const int DefaultTake = 100;
    public const int MaxTake = 500;

    /// <param name="actorId">The real person when the caller acts as <paramref name="userId"/> (impersonation).</param>
    public async Task<MyWorkList> ListAsync(string userId, bool includeClosed, int skip, int take, CancellationToken ct,
        string? actorId = null)
    {
        var now = clock.GetUtcNow();
        var held = (await grants.ListAsync(userId, null, ct)).Where(g => g.UserId == userId && g.IsActiveAt(now)).ToArray();
        var shifts = ShiftsOf(held);
        var roles = ShiftRolesOf(held);
        var types = (await catalog.ListAsync(ct))
            .SelectMany(m => m.Types.Select(t => (m.ModuleId, Definition: t)))
            .ToDictionary(x => (x.ModuleId, x.Definition.Type), x => x.Definition);

        var user = nameof(WorkItemAssigneeKind.User).ToLowerInvariant();
        var shift = nameof(WorkItemAssigneeKind.Shift).ToLowerInvariant();
        var unit = nameof(WorkItemAssigneeKind.Unit).ToLowerInvariant();
        var role = nameof(WorkItemAssigneeKind.Role).ToLowerInvariant();
        var units = await UnitsOfAsync(userId, unit, ct);
        var unitIds = units.Select(u => u.UnitId).ToArray();
        var approvers = StoredApprovers.Kind;
        var approvals = ApprovalsOf(held);
        var excluded = StoredApprovers.Marker(userId);
        var excludedActor = StoredApprovers.Marker(actorId ?? userId);
        var query = db.Items.AsNoTracking().Where(e => e.RemovedAt == null
            && ((e.AssigneeKind == user && e.AssigneeId == userId)
                || (e.AssigneeKind == shift && shifts.Contains(e.AssigneeId!))
                || (e.AssigneeKind == unit && unitIds.Contains(e.AssigneeId!))
                // A decision task for a shift role: only for those holding that role on a running shift of its unit now.
                || (e.AssigneeKind == role && e.Type == DecisionTasks.WorkItemType && e.UnitId != null
                    && roles.Contains(e.UnitId + RoleSeparator + e.AssigneeId))
                // A record's approvers: those holding the permission in one of its scopes now, unless excluded.
                || (e.AssigneeKind == approvers && e.Type == DecisionTasks.WorkItemType
                    && (e.ApproverExcluded == null
                        || (!e.ApproverExcluded.Contains(excluded) && !e.ApproverExcluded.Contains(excludedActor)))
                    && db.ApproverScopes.Any(s => s.Module == e.Module && s.Type == e.Type && s.ItemId == e.ItemId
                        && approvals.Contains(s.Scope + RoleSeparator + e.AssigneeId)))));
        if (!includeClosed)
            foreach (var ((module, type), definition) in types)
                if (definition.ClosedStates.Count > 0)
                    query = query.Where(NotClosed(module, type, definition.ClosedStates.ToArray()));

        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(e => e.ChangedAt).ThenBy(e => e.Module).ThenBy(e => e.Type).ThenBy(e => e.ItemId)
            .Skip(Math.Max(0, skip)).Take(Math.Clamp(take, 1, MaxTake))
            .ToListAsync(ct);

        var also = await AlsoCanDecideAsync(userId, rows, now, ct);
        var items = rows.Select(row =>
        {
            var definition = types.GetValueOrDefault((row.Module, row.Type));
            return new MyWorkItem(new WorkItemRef(row.Module, row.Type, row.ItemId), row.Title, row.State,
                definition?.ClosedStates.Contains(row.State, StringComparer.Ordinal) == true,
                WorkItemProjector.AssigneeOf(row)!, row.DueAt, row.UnitId, definition?.PageOf(row.ItemId), row.ChangedAt)
            {
                Titles = WorkItemProjector.TitlesOf(row.Titles),
                TypeTitles = definition?.Titles,
                StateTitles = definition?.StateTitles?.GetValueOrDefault(row.State),
                AlsoCanDecide = also.Contains((row.Module, row.Type, row.ItemId))
            };
        }).ToList();
        return new MyWorkList(items, total, shifts) { Units = units };
    }

    /// <summary>
    /// The caller's units among those the tenant's items are assigned to. The ids asked about come from this table (the
    /// modules' events), never from the client, and the answer comes from the host, never from a grant or the token.
    /// </summary>
    private async Task<IReadOnlyList<MemberUnit>> UnitsOfAsync(string userId, string unitKind, CancellationToken ct)
    {
        var assigned = await db.Items.AsNoTracking()
            .Where(e => e.RemovedAt == null && e.AssigneeKind == unitKind)
            .Select(e => e.AssigneeId!)
            .Distinct()
            .ToListAsync(ct);
        return assigned.Count == 0
            ? []
            : [.. (await memberships.MemberOfAsync(userId, assigned, ct)).OrderBy(u => u.UnitId, StringComparer.Ordinal)];
    }

    /// <summary>
    /// The shifts the user works now, from their own active grants in the host: Shifts writes a grant with the source
    /// <c>shift:{id}</c> for each checked-in member, valid from check-in to check-out. So a member whose shift role gives
    /// no permission has no grant, and the shift's items are not theirs here.
    /// </summary>
    private static string[] ShiftsOf(IEnumerable<AccessGrant> active)
    {
        var prefix = GrantSources.Shift("");
        return active.Where(DecisionAccess.IsShiftGrant)
            .Select(g => g.Source[prefix.Length..])
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
    }

    private const string RoleSeparator = "|";

    /// <summary>
    /// "{scope}|{permission}" for each thing the user holds now in a scope, the scope in lowercase. A grant for the whole
    /// tenant is left out: it makes nobody a record's approver.
    /// </summary>
    private static string[] ApprovalsOf(IEnumerable<AccessGrant> active) =>
        active.Where(g => g.Scope != AccessScope.Tenant && !g.Scope.Contains(RoleSeparator) && !g.Permission.Contains(RoleSeparator))
            .Select(g => g.Scope.ToLowerInvariant() + RoleSeparator + g.Permission)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

    /// <summary>Of the page's open approvals, those the caller was not the one to be told of.</summary>
    private async Task<HashSet<(string, string, string)>> AlsoCanDecideAsync(string userId, IReadOnlyList<WorkItemEntry> rows,
        DateTimeOffset now, CancellationToken ct)
    {
        var also = new HashSet<(string, string, string)>();
        var waiting = rows.Where(r => r.AssigneeKind == StoredApprovers.Kind && r.State == DecisionTasks.OpenState).ToArray();
        if (waiting.Length == 0) return also;
        var ids = waiting.Select(r => r.ItemId).ToArray();
        var scopes = (await db.ApproverScopes.AsNoTracking().Where(s => ids.Contains(s.ItemId)).ToListAsync(ct))
            .ToLookup(s => (s.Module, s.Type, s.ItemId));
        var holders = new Dictionary<string, IReadOnlyList<AccessGrant>>(StringComparer.Ordinal);
        foreach (var group in waiting.GroupBy(r => r.AssigneeId!, StringComparer.Ordinal))
        {
            var wanted = group.SelectMany(r => scopes[(r.Module, r.Type, r.ItemId)].Select(s => s.Scope))
                .Distinct(StringComparer.Ordinal).ToArray();
            holders[group.Key] = await grants.ListHoldersAsync(group.Key, wanted, ct);
        }
        foreach (var row in waiting)
            if (StoredApprovers.Read(row, scopes[(row.Module, row.Type, row.ItemId)]) is { } rule
                && !ApproverAccess.Alerted(rule, holders[rule.Permission], now).Contains(userId, StringComparer.Ordinal))
                also.Add((row.Module, row.Type, row.ItemId));
        return also;
    }

    /// <summary>"{unit}|{permission}" for each thing the user's running shifts grant them in a unit.</summary>
    private static string[] ShiftRolesOf(IEnumerable<AccessGrant> active)
    {
        const string prefix = DecisionAccess.UnitScopeKind + ":";
        return active.Where(g => DecisionAccess.IsShiftGrant(g) && g.Scope.StartsWith(prefix, StringComparison.Ordinal))
            .Select(g => (Unit: g.Scope[prefix.Length..], g.Permission))
            .Where(g => !g.Unit.Contains(RoleSeparator) && !g.Permission.Contains(RoleSeparator))
            .Select(g => g.Unit + RoleSeparator + g.Permission)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    private static Expression<Func<WorkItemEntry, bool>> NotClosed(string module, string type, string[] closed) =>
        e => !(e.Module == module && e.Type == type && closed.Contains(e.State));
}
