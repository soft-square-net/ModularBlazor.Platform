using System.Data.Common;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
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
public sealed class MyWorkLive(ILiveNotifier notifier, IGrantStore grants, IUnitMemberships memberships, TimeProvider clock, ILogger<MyWorkLive> log)
{
    /// <summary>
    /// "Read your list again". The payload is <c>{"item":"module:type:id"}</c> for a change of one item, and empty
    /// (<c>{}</c>) when which items are the person's changed (a shift check-in or check-out, a membership).
    /// </summary>
    public const string MessageType = "my-work.changed";

    private readonly HashSet<(string UserId, string? Item)> _pending = [];

    public async Task ItemChangedAsync(WorkItemRef item, IEnumerable<WorkItemAssignee?> assignees, CancellationToken ct)
    {
        foreach (var assignee in assignees.OfType<WorkItemAssignee>().Distinct())
        {
            if (string.IsNullOrEmpty(assignee.Id)) continue;
            if (assignee.Kind == WorkItemAssigneeKind.User) _pending.Add((assignee.Id, item.ToString()));
            else if (assignee.Kind == WorkItemAssigneeKind.Unit)
            {
                foreach (var userId in await memberships.MembersAsync(assignee.Id, ct))
                    _pending.Add((userId, item.ToString()));
            }
            else if (assignee.Kind == WorkItemAssigneeKind.Shift)
            {
                var now = clock.GetUtcNow();
                foreach (var grant in (await grants.ListAsync(null, GrantSources.Shift(assignee.Id), ct)).Where(g => g.IsActiveAt(now)))
                    _pending.Add((grant.UserId, item.ToString()));
            }
        }
    }

    public void UserChanged(string userId) => _pending.Add((userId, null));

    internal void Discard() => _pending.Clear();

    internal async Task SendAsync()
    {
        var messages = _pending.ToArray();
        _pending.Clear();
        foreach (var (userId, item) in messages)
        {
            try
            {
                var payload = item is null ? JsonSerializer.SerializeToElement(new { }) : JsonSerializer.SerializeToElement(new { item });
                await notifier.PublishAsync(LiveTopics.User(userId), MessageType, payload, sequence: null, CancellationToken.None);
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
