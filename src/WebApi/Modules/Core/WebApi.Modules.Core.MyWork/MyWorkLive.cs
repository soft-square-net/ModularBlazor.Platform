using System.Data.Common;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using soft.square.net.WebApi.Contracts.Decisions;
using soft.square.net.WebApi.Contracts.Live;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Units;
using soft.square.net.WebApi.Contracts.WorkItems;

namespace soft.square.net.WebApi.Modules.Core.MyWork;

/// <summary>
/// Tells people their list changed: <see cref="MessageType"/> on <c>user:{id}</c>, which only that user can receive.
/// Messages are gathered while an event is handled and sent once its transaction commits (never on a rollback), so a
/// page that reads the list on the message sees the change. Scoped.
/// </summary>
public sealed class MyWorkLive(ILiveNotifier notifier, IGrantStore grants, IUnitMemberships memberships, IWorkItemTypeCatalog catalog,
    TimeProvider clock, ILogger<MyWorkLive> log)
{
    /// <summary>
    /// "Read your list again". The payload is <c>{"item":"module:type:id"}</c> for a change of one item, and empty
    /// (<c>{}</c>) when which items are the person's changed (a shift check-in or check-out, a membership).
    /// </summary>
    public const string MessageType = "my-work.changed";

    private readonly HashSet<(string UserId, string? Item)> _pending = [];
    private readonly Dictionary<(string UserId, string Item), JsonElement> _requests = [];

    /// <param name="holders">
    /// Who had or has the item, each with the unit it had then (a shift role is one in a unit) and, for approvers, the rule.
    /// </param>
    public async Task ItemChangedAsync(WorkItemRef item,
        IEnumerable<(WorkItemAssignee? Assignee, string? UnitId, ApproverRule? Rule)> holders, CancellationToken ct)
    {
        foreach (var (assignee, unitId, rule) in holders.Distinct())
            foreach (var userId in rule is null ? await PeopleAsync(item, assignee, unitId, ct) : await QualifiedAsync(rule, ct))
                _pending.Add((userId, item.ToString()));
    }

    /// <summary>Everyone who may answer by <paramref name="rule"/> now.</summary>
    private async Task<IReadOnlyList<string>> QualifiedAsync(ApproverRule rule, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return [.. (await grants.ListHoldersAsync(rule.Permission, rule.AllScopes(), ct))
            .Where(g => g.IsActiveAt(now) && !rule.Excluded.Contains(g.UserId, StringComparer.OrdinalIgnoreCase))
            .Select(g => g.UserId).Distinct(StringComparer.Ordinal)];
    }

    public Task<IReadOnlyList<AccessGrant>> HoldersAsync(string permission, IReadOnlyCollection<string> scopes, CancellationToken ct) =>
        grants.ListHoldersAsync(permission, scopes, ct);

    /// <summary>Who is told first by <paramref name="rule"/> now (<see cref="ApproverAccess.Alerted"/>).</summary>
    public IReadOnlyList<string> Alerted(ApproverRule rule, IReadOnlyList<AccessGrant> holders) =>
        ApproverAccess.Alerted(rule, holders, clock.GetUtcNow());

    public async Task<IReadOnlyList<string>> AlertedAsync(ApproverRule rule, CancellationToken ct) =>
        Alerted(rule, await HoldersAsync(rule.Permission, rule.AllScopes(), ct));

    /// <summary>
    /// A decision task became someone's: <see cref="DecisionTasks.RequestedMessage"/>, besides the list message, to
    /// everyone who may answer it now.
    /// </summary>
    /// <param name="titles">The titles by language, when the module sent them: the client shows the person's own.</param>
    public async Task DecisionRequestedAsync(WorkItemRef item, string title, IReadOnlyDictionary<string, string>? titles,
        WorkItemAssignee? assignee, string? unitId, CancellationToken ct) =>
        await DecisionRequestedAsync(item, title, titles, await PeopleAsync(item, assignee, unitId, ct), ct);

    /// <summary><see cref="DecisionTasks.RequestedMessage"/> to <paramref name="people"/>, besides their list message.</summary>
    public async Task DecisionRequestedAsync(WorkItemRef item, string title, IReadOnlyDictionary<string, string>? titles,
        IReadOnlyList<string> people, CancellationToken ct)
    {
        if (people.Count == 0) return;
        var definition = (await catalog.ListAsync(ct))
            .FirstOrDefault(m => m.ModuleId == item.Module)?.Types.FirstOrDefault(t => t.Type == item.Type);
        var payload = JsonSerializer.SerializeToElement(new { item = item.ToString(), title, titles, page = definition?.PageOf(item.Id) });
        foreach (var userId in people) _requests[(userId, item.ToString())] = payload;
    }

    private async Task<IReadOnlyList<string>> PeopleAsync(WorkItemRef item, WorkItemAssignee? assignee, string? unitId, CancellationToken ct)
    {
        if (assignee is null || string.IsNullOrEmpty(assignee.Id)) return [];
        var now = clock.GetUtcNow();
        switch (assignee.Kind)
        {
            case WorkItemAssigneeKind.User:
                return [assignee.Id];
            case WorkItemAssigneeKind.Unit:
                return await memberships.MembersAsync(assignee.Id, ct);
            case WorkItemAssigneeKind.Shift:
                return (await grants.ListAsync(null, GrantSources.Shift(assignee.Id), ct))
                    .Where(g => g.IsActiveAt(now)).Select(g => g.UserId).Distinct(StringComparer.Ordinal).ToArray();
            // Only decision tasks are listed for a shift role (see MyWorkQuery).
            case WorkItemAssigneeKind.Role when item.Type == DecisionTasks.WorkItemType && !string.IsNullOrEmpty(unitId):
                var all = await grants.ListAsync(null, null, ct);
                return all.Where(DecisionAccess.IsShiftGrant).GroupBy(g => g.UserId, StringComparer.Ordinal)
                    .Where(user => DecisionAccess.HoldsShiftRole(user, user.Key, unitId, assignee.Id, now))
                    .Select(user => user.Key).ToArray();
            default:
                return [];
        }
    }

    public void UserChanged(string userId) => _pending.Add((userId, null));

    internal void Discard()
    {
        _pending.Clear();
        _requests.Clear();
    }

    internal async Task SendAsync()
    {
        var messages = _pending
            .Select(m => (m.UserId, Type: MessageType,
                Payload: m.Item is null ? JsonSerializer.SerializeToElement(new { }) : JsonSerializer.SerializeToElement(new { item = m.Item })))
            .Concat(_requests.Select(r => (r.Key.UserId, Type: DecisionTasks.RequestedMessage, Payload: r.Value)))
            .ToArray();
        Discard();
        foreach (var (userId, type, payload) in messages)
        {
            try
            {
                await notifier.PublishAsync(LiveTopics.User(userId), type, payload, sequence: null, CancellationToken.None);
            }
            catch (Exception e)
            {
                // Best effort: the change is committed, and the page reads the whole list whenever it loads.
                log.LogWarning(e, "Could not tell a user that their work list changed");
            }
        }
    }
}

/// <summary>Sends <see cref="MyWorkLive"/>'s messages when the scope's transaction commits.</summary>
internal sealed class SendAfterCommit(MyWorkLive live) : DbTransactionInterceptor
{
    public override Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default) =>
        live.SendAsync();

    public override Task TransactionRolledBackAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        live.Discard();
        return Task.CompletedTask;
    }

    public override Task TransactionFailedAsync(DbTransaction transaction, TransactionErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        live.Discard();
        return Task.CompletedTask;
    }
}

internal static class MyWorkLiveRegistration
{
    public static void AddMyWorkLive(this IServiceCollection services)
    {
        services.AddScoped<MyWorkLive>();
        services.AddScoped<SendAfterCommit>();
        services.ConfigureDbContext<MyWorkDb>((sp, builder) => builder.AddInterceptors(sp.GetRequiredService<SendAfterCommit>()));
    }
}
