using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.WorkItems;

namespace soft.square.net.WebApi.Modules.Core.MyWork;

/// <param name="Item">The item: <c>{"module":…,"type":…,"id":…}</c>.</param>
/// <param name="State">The owning module's state name.</param>
/// <param name="Closed">The owner declares the state closed.</param>
/// <param name="Assignee">The caller, or a shift the caller is checked in to.</param>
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
    DateTimeOffset ChangedAt);

/// <param name="Total">Every matching item, of which <paramref name="Items"/> is one page.</param>
/// <param name="ShiftIds">The shifts whose items are included: those the caller is checked in to now.</param>
public sealed record MyWorkList(IReadOnlyList<MyWorkItem> Items, int Total, IReadOnlyList<string> ShiftIds);

public sealed class MyWorkQuery(MyWorkDb db, IGrantStore grants, IWorkItemTypeCatalog catalog, TimeProvider clock)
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
        var query = db.Items.AsNoTracking().Where(e => e.RemovedAt == null
            && ((e.AssigneeKind == user && e.AssigneeId == userId)
                || (e.AssigneeKind == shift && shifts.Contains(e.AssigneeId!))));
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
                WorkItemProjector.AssigneeOf(row)!, row.DueAt, row.UnitId, definition?.PageOf(row.ItemId), row.ChangedAt);
        }).ToList();
        return new MyWorkList(items, total, shifts);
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
