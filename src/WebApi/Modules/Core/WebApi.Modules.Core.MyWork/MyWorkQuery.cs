using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Units;
using soft.square.net.WebApi.Contracts.WorkItems;

namespace soft.square.net.WebApi.Modules.Core.MyWork;

/// <param name="Item">The item: <c>{"module":…,"type":…,"id":…}</c>.</param>
/// <param name="State">The owning module's state name.</param>
/// <param name="Closed">The owner declares the state closed.</param>
/// <param name="Assignee">The caller, a shift the caller is checked in to, or a unit the caller is a member of.</param>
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
    /// <summary>The type's name by language, when its module declares one.</summary>
    public IReadOnlyDictionary<string, string>? TypeTitles { get; init; }

    /// <summary>This item's state by language, when its module declares it.</summary>
    public IReadOnlyDictionary<string, string>? StateTitles { get; init; }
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

    public async Task<MyWorkList> ListAsync(string userId, bool includeClosed, int skip, int take, CancellationToken ct)
    {
        var shifts = await ShiftsOfAsync(userId, ct);
        var types = (await catalog.ListAsync(ct))
            .SelectMany(m => m.Types.Select(t => (m.ModuleId, Definition: t)))
            .ToDictionary(x => (x.ModuleId, x.Definition.Type), x => x.Definition);

        var user = nameof(WorkItemAssigneeKind.User).ToLowerInvariant();
        var shift = nameof(WorkItemAssigneeKind.Shift).ToLowerInvariant();
        var unit = nameof(WorkItemAssigneeKind.Unit).ToLowerInvariant();
        var units = await UnitsOfAsync(userId, unit, ct);
        var unitIds = units.Select(u => u.UnitId).ToArray();
        var query = db.Items.AsNoTracking().Where(e => e.RemovedAt == null
            && ((e.AssigneeKind == user && e.AssigneeId == userId)
                || (e.AssigneeKind == shift && shifts.Contains(e.AssigneeId!))
                || (e.AssigneeKind == unit && unitIds.Contains(e.AssigneeId!))));
        if (!includeClosed)
            foreach (var ((module, type), definition) in types)
                if (definition.ClosedStates.Count > 0)
                    query = query.Where(NotClosed(module, type, definition.ClosedStates.ToArray()));

        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(e => e.ChangedAt).ThenBy(e => e.Module).ThenBy(e => e.Type).ThenBy(e => e.ItemId)
            .Skip(Math.Max(0, skip)).Take(Math.Clamp(take, 1, MaxTake))
            .ToListAsync(ct);

        var items = rows.Select(row =>
        {
            var definition = types.GetValueOrDefault((row.Module, row.Type));
            return new MyWorkItem(new WorkItemRef(row.Module, row.Type, row.ItemId), row.Title, row.State,
                definition?.ClosedStates.Contains(row.State, StringComparer.Ordinal) == true,
                WorkItemProjector.AssigneeOf(row)!, row.DueAt, row.UnitId, definition?.PageOf(row.ItemId), row.ChangedAt)
            {
                TypeTitles = definition?.Titles,
                StateTitles = definition?.StateTitles?.GetValueOrDefault(row.State)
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
    /// The shifts the user works now, from their own grants in the host: Shifts writes a grant with the source
    /// <c>shift:{id}</c> for each checked-in member, valid from check-in to check-out. So a member whose shift role gives
    /// no permission has no grant, and the shift's items are not theirs here.
    /// </summary>
    private async Task<string[]> ShiftsOfAsync(string userId, CancellationToken ct)
    {
        var prefix = GrantSources.Shift("");
        var now = clock.GetUtcNow();
        return (await grants.ListAsync(userId, null, ct))
            .Where(g => g.UserId == userId && g.IsActiveAt(now)
                && g.Source.Length > prefix.Length && g.Source.StartsWith(prefix, StringComparison.Ordinal))
            .Select(g => g.Source[prefix.Length..])
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
    }

    private static Expression<Func<WorkItemEntry, bool>> NotClosed(string module, string type, string[] closed) =>
        e => !(e.Module == module && e.Type == type && closed.Contains(e.State));
}
