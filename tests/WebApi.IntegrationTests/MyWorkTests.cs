using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using soft.square.net.WebApi.Contracts.Decisions;
using soft.square.net.WebApi.Contracts.Live;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Contracts.Units;
using soft.square.net.WebApi.Contracts.WorkItems;

namespace soft.square.net.WebApi.IntegrationTests;

/// <summary>
/// The "mywork" core module as the host ships it: events arrive over RabbitMQ, the list is read over HTTP with a signed
/// token, and live messages come through the hub. The events are published as another module's outbox would send them;
/// the "evt-publisher" fixture module declares the work-item type "order" (a page, one closed state). Every test has its
/// own users, so they share the database.
/// </summary>
[Collection(nameof(EventsCollection))]
public sealed class MyWorkTests(EventsInfrastructure infrastructure) : IAsyncLifetime
{
    private const string Module = "evt-publisher";
    private static readonly byte[] Key = Encoding.UTF8.GetBytes("my-work-tests-signing-key-0123456789-abcdef");
    private const string Issuer = "my-work-tests";
    private static readonly DateTimeOffset Start = DateTimeOffset.UtcNow.AddHours(-1);

    private Replica _replica = null!;

    public async ValueTask InitializeAsync()
    {
        _replica = infrastructure.StartReplica(settings: new()
        {
            ["Authentication:Schemes:Bearer:ValidIssuer"] = Issuer,
            ["Authentication:Schemes:Bearer:ValidAudiences:0"] = Issuer,
            ["Authentication:Schemes:Bearer:SigningKeys:0:Issuer"] = Issuer,
            ["Authentication:Schemes:Bearer:SigningKeys:0:Value"] = Convert.ToBase64String(Key),
        });
        await infrastructure.WaitForModulesAsync();
        await infrastructure.WaitForTableAsync("mywork.work_items");
    }

    public async ValueTask DisposeAsync() => await _replica.DisposeAsync();

    [Fact]
    public async Task An_assigned_item_is_listed_with_the_page_and_closed_states_its_module_declares()
    {
        var user = NewUser();
        var item = new WorkItemRef(Module, "order", "a/1 b");
        var due = new DateTimeOffset(2027, 1, 2, 10, 0, 0, TimeSpan.FromHours(3)); // not UTC, as a module may send it

        await AssignedAsync(Snapshot(item, "Open", WorkItemAssignee.User(user), due), null, Start);

        var list = await WaitForAsync(user, l => l.Items.Count == 1);
        var listed = list.Items[0];
        listed.Item.ShouldBe(item);
        listed.Title.ShouldBe("Title a/1 b");
        listed.State.ShouldBe("Open");
        listed.Closed.ShouldBeFalse();
        listed.Page.ShouldBe("orders/a%2F1%20b");
        listed.DueAt.ShouldBe(due);
        listed.Assignee.ShouldBe(WorkItemAssignee.User(user));

        await StateAsync(Snapshot(item, "Done", WorkItemAssignee.User(user)), "Open", Start.AddMinutes(1));
        await WaitForAsync(user, l => l.Total == 0);
        var all = await ListAsync(user, includeClosed: true);
        all.Items.Single().Closed.ShouldBeTrue();

        (await ListAsync(NewUser(), includeClosed: true)).Total.ShouldBe(0); // nobody else's
    }

    [Fact]
    public async Task A_type_no_module_declares_is_listed_open_and_without_a_page()
    {
        var user = NewUser();
        await StateAsync(new WorkItemSnapshot(new WorkItemRef("older", "thing", "1"), "Old", "Done", WorkItemAssignee.User(user), null, null),
            "Open", Start);

        var item = (await WaitForAsync(user, l => l.Items.Count == 1)).Items[0];
        item.Page.ShouldBeNull();
        item.Closed.ShouldBeFalse();
    }

    [Fact]
    public async Task The_title_by_language_is_kept_with_the_item_and_a_newer_event_without_it_clears_it()
    {
        var user = NewUser();
        var item = new WorkItemRef(Module, "order", "titles-" + Guid.NewGuid().ToString("N"));
        var titled = Snapshot(item, "Open", WorkItemAssignee.User(user)) with
        {
            Titles = new Dictionary<string, string> { ["EN"] = "Acme Admin acted as you", ["ar"] = "عمل Acme Admin باسمك", ["x y"] = "dropped", ["fr"] = " " },
        };

        await AssignedAsync(titled, null, Start);
        var listed = (await WaitForAsync(user, l => l.Items.Count == 1)).Items[0];
        listed.Title.ShouldBe("Title " + item.Id); // the one title stays
        listed.Titles.ShouldNotBeNull();
        listed.Titles.Count.ShouldBe(2); // a language that is not a code, and an empty title, are left out
        listed.Titles["en"].ShouldBe("Acme Admin acted as you");
        listed.Titles["ar"].ShouldBe("عمل Acme Admin باسمك");

        await StateAsync(Snapshot(item, "Waiting", WorkItemAssignee.User(user)), "Open", Start.AddMinutes(1));
        (await WaitForAsync(user, l => l.Items.Single().State == "Waiting")).Items[0].Titles.ShouldBeNull();
    }

    [Fact]
    public async Task Late_duplicate_and_out_of_order_events_do_not_bring_back_an_old_state()
    {
        var (first, second) = (NewUser(), NewUser());
        var item = new WorkItemRef(Module, "order", Guid.NewGuid().ToString("n"));

        // The newer event first: the item went to the second user.
        await AssignedAsync(Snapshot(item, "Review", WorkItemAssignee.User(second)), WorkItemAssignee.User(first), Start.AddMinutes(2));
        await WaitForAsync(second, l => l.Items.Count == 1);

        var late = Envelope(WorkItemEvents.Assigned(Module), new WorkItemAssigned(Snapshot(item, "Open", WorkItemAssignee.User(first)), null),
            item, Start.AddMinutes(1));
        await PublishAsync(late);
        await PublishAsync(late); // delivered twice
        await HandledAsync(late.Id);
        (await ListAsync(first, includeClosed: true)).Total.ShouldBe(0);
        (await ListAsync(second)).Items.Single().State.ShouldBe("Review");

        // Removed, then an older event: it stays removed. Something newer (a restore) brings it back.
        await RemovedAsync(item, Start.AddMinutes(4));
        await WaitForAsync(second, l => l.Total == 0, includeClosed: true);
        var older = await StateAsync(Snapshot(item, "Open", WorkItemAssignee.User(second)), "Review", Start.AddMinutes(3));
        await HandledAsync(older);
        (await ListAsync(second, includeClosed: true)).Total.ShouldBe(0);

        await StateAsync(Snapshot(item, "Open", WorkItemAssignee.User(second)), "Archived", Start.AddMinutes(5));
        await WaitForAsync(second, l => l.Items.Count == 1);
    }

    [Fact]
    public async Task A_removal_that_arrives_before_the_item_still_wins_over_the_older_event()
    {
        var user = NewUser();
        var item = new WorkItemRef(Module, "order", Guid.NewGuid().ToString("n"));

        await HandledAsync(await RemovedAsync(item, Start.AddMinutes(2)));
        await HandledAsync(await AssignedAsync(Snapshot(item, "Open", WorkItemAssignee.User(user)), null, Start.AddMinutes(1)));

        (await ListAsync(user, includeClosed: true)).Total.ShouldBe(0);
    }

    [Fact]
    public async Task A_sequence_orders_events_whatever_the_publishers_clocks_say()
    {
        var user = NewUser();
        var item = new WorkItemRef(Module, "order", Guid.NewGuid().ToString("n"));

        await HandledAsync(await StateAsync(Snapshot(item, "Second", WorkItemAssignee.User(user)) with { Sequence = 2 }, "First", Start));
        // An older version from a replica whose clock runs ahead.
        await HandledAsync(await StateAsync(Snapshot(item, "First", WorkItemAssignee.User(user)) with { Sequence = 1 }, "None", Start.AddMinutes(9)));

        (await ListAsync(user)).Items.Single().State.ShouldBe("Second");
    }

    [Fact]
    public async Task A_module_cannot_write_another_modules_items()
    {
        var user = NewUser();
        var item = new WorkItemRef(Module, "order", Guid.NewGuid().ToString("n"));
        var forged = Envelope(WorkItemEvents.Assigned("other"), new WorkItemAssigned(Snapshot(item, "Open", WorkItemAssignee.User(user)), null),
            item, Start);

        await PublishAsync(forged);
        await HandledAsync(forged.Id);

        (await ListAsync(user, includeClosed: true)).Total.ShouldBe(0);
    }

    [Fact]
    public async Task Shift_items_are_the_callers_only_while_their_own_grant_of_the_shift_is_active()
    {
        var (working, left, outsider) = (NewUser(), NewUser(), NewUser());
        var shift = Random.Shared.Next(1000, int.MaxValue).ToString();
        var now = DateTimeOffset.UtcNow;
        await GrantAsync(new NewGrant(working, "content.author", AccessScope.Tenant, now.AddHours(-1), now.AddHours(1)), GrantSources.Shift(shift));
        await GrantAsync(new NewGrant(left, "content.author", AccessScope.Tenant, now.AddHours(-2), now.AddHours(-1)), GrantSources.Shift(shift + "0"));
        await GrantAsync(new NewGrant(outsider, "content.author", AccessScope.Tenant), GrantSources.Standing);

        await using var live = await ConnectAsync(working);
        var item = new WorkItemRef(Module, "order", Guid.NewGuid().ToString("n"));
        await AssignedAsync(Snapshot(item, "Open", WorkItemAssignee.Shift(shift)), null, Start);

        var list = await WaitForAsync(working, l => l.Items.Count == 1);
        list.ShiftIds.ShouldBe([shift]);
        list.Items[0].Assignee.ShouldBe(WorkItemAssignee.Shift(shift));
        (await live.NextAsync()).ShouldContain(item.ToString());

        (await ListAsync(left, includeClosed: true)).Total.ShouldBe(0);
        // Nothing the client sends counts as a shift.
        (await ListAsync(outsider, includeClosed: true, extra: $"&shiftId={shift}&shiftIds={shift}")).Total.ShouldBe(0);
    }

    [Fact]
    public async Task Role_assignments_are_not_listed_and_a_grant_on_a_unit_is_no_membership()
    {
        await EnsureMembersTableAsync();
        var user = NewUser();
        var item = new WorkItemRef(Module, "order", Guid.NewGuid().ToString("n"));
        var desk = "desk-" + Guid.NewGuid().ToString("n");
        await GrantAsync(new NewGrant(user, "content.author", AccessScope.Of("unit", desk)), GrantSources.Standing);

        await HandledAsync(await AssignedAsync(Snapshot(item, "Open", WorkItemAssignee.Unit(desk)), null, Start));
        (await ListAsync(user, includeClosed: true, extra: $"&unitId={desk}&unitIds={desk}")).Total.ShouldBe(0);

        await HandledAsync(await AssignedAsync(Snapshot(item, "Open", WorkItemAssignee.Role("content.author")), null, Start.AddMinutes(1)));
        (await ListAsync(user, includeClosed: true)).Total.ShouldBe(0);
    }

    [Fact]
    public async Task Unit_items_are_listed_for_the_units_current_members_only_and_a_removed_member_loses_them()
    {
        await EnsureMembersTableAsync();
        var (member, other, outsider) = (NewUser(), NewUser(), NewUser());
        var (desk, elsewhere) = ("desk-" + Guid.NewGuid().ToString("n"), "other-" + Guid.NewGuid().ToString("n"));
        await JoinAsync(desk, member);
        await JoinAsync(elsewhere, other);
        await JoinAsync("everyone", outsider); // a unit no item has: the fixture answers it anyway
        await using var live = await ConnectAsync(member);
        var item = new WorkItemRef(Module, "order", Guid.NewGuid().ToString("n"));

        await AssignedAsync(Snapshot(item, "Open", WorkItemAssignee.Unit(desk)), null, Start);

        (await live.NextAsync()).ShouldContain(item.ToString());
        var list = await WaitForAsync(member, l => l.Items.Count == 1);
        list.Items[0].Assignee.ShouldBe(WorkItemAssignee.Unit(desk));
        list.Items[0].TypeTitles!["en"].ShouldBe("Order");
        list.Items[0].StateTitles!["ar"].ShouldBe("في الانتظار");
        list.Units.Single().UnitId.ShouldBe(desk);
        list.Units.Single().Titles!["en"].ShouldBe("Unit " + desk);
        (await ListAsync(other, includeClosed: true)).Total.ShouldBe(0);
        var none = await ListAsync(outsider, includeClosed: true);
        none.Total.ShouldBe(0);
        none.Units.ShouldBeEmpty();

        // The unit's next change reaches the member too; closed items are left out like any other.
        await StateAsync(Snapshot(item, "Done", WorkItemAssignee.Unit(desk)), "Open", Start.AddMinutes(1));
        (await live.NextAsync()).ShouldContain(item.ToString());
        await WaitForAsync(member, l => l.Total == 0);
        (await ListAsync(member, includeClosed: true)).Total.ShouldBe(1);

        // Removed from the unit: the next read has nothing, and Organization's event tells the page to read.
        await infrastructure.ExecuteAsync($"DELETE FROM evt_publisher.unit_members WHERE user_id = '{member}'");
        await PublishAsync(Envelope("org.membership-changed.v1", new { subject = member, removed = true }, "membership:1", Start, "organization"));
        (await live.NextAsync()).ShouldBe("{}");
        (await ListAsync(member, includeClosed: true)).Total.ShouldBe(0);
    }

    [Fact]
    public async Task An_item_that_leaves_a_unit_tells_its_members_and_those_of_the_new_one()
    {
        await EnsureMembersTableAsync();
        var (before, after) = (NewUser(), NewUser());
        var (from, to) = ("from-" + Guid.NewGuid().ToString("n"), "to-" + Guid.NewGuid().ToString("n"));
        await JoinAsync(from, before);
        await JoinAsync(to, after);
        await using var first = await ConnectAsync(before);
        await using var second = await ConnectAsync(after);
        var item = new WorkItemRef(Module, "order", Guid.NewGuid().ToString("n"));

        await AssignedAsync(Snapshot(item, "Open", WorkItemAssignee.Unit(from)), null, Start);
        (await first.NextAsync()).ShouldContain(item.ToString());

        await AssignedAsync(Snapshot(item, "Open", WorkItemAssignee.Unit(to)), WorkItemAssignee.Unit(from), Start.AddMinutes(1));
        (await first.NextAsync()).ShouldContain(item.ToString());
        (await second.NextAsync()).ShouldContain(item.ToString());
        (await ListAsync(before, includeClosed: true)).Total.ShouldBe(0);
        (await ListAsync(after, includeClosed: true)).Total.ShouldBe(1);
    }

    [Fact]
    public async Task Both_the_new_and_the_previous_assignee_hear_of_the_change_and_so_does_a_check_in()
    {
        var (before, after) = (NewUser(), NewUser());
        await using var first = await ConnectAsync(before);
        await using var second = await ConnectAsync(after);
        var item = new WorkItemRef(Module, "order", Guid.NewGuid().ToString("n"));

        await AssignedAsync(Snapshot(item, "Open", WorkItemAssignee.User(before)), null, Start);
        (await first.NextAsync()).ShouldContain(item.ToString());

        await AssignedAsync(Snapshot(item, "Open", WorkItemAssignee.User(after)), WorkItemAssignee.User(before), Start.AddMinutes(1));
        (await first.NextAsync()).ShouldContain(item.ToString());
        (await second.NextAsync()).ShouldContain(item.ToString());

        await PublishAsync(Envelope("shifts.checked-in.v1", new { shiftId = 7, userId = after }, "shift:7", Start, "shifts"));
        (await second.NextAsync()).ShouldBe("{}");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_decision_notice_carries_the_titles_by_language(bool forApprovers)
    {
        var user = NewUser();
        var item = new WorkItemRef(Module, DecisionTasks.WorkItemType, Guid.NewGuid().ToString("n"));
        var snapshot = Snapshot(item, DecisionTasks.OpenState, WorkItemAssignee.User(user));
        if (forApprovers)
        {
            var unit = NewUnit();
            await GrantAsync(new NewGrant(user, "leave.request.approve", unit), GrantSources.Standing);
            snapshot = Approval(item, new ApproverRule("leave.request.approve", [[unit]]));
        }
        await using var live = await ConnectAsync(user);

        await AssignedAsync(snapshot with { Titles = new Dictionary<string, string> { ["en"] = "Approve leave", ["ar"] = "اعتماد إجازة" } },
            null, Start);

        var heard = new[] { await live.NextMessageAsync(), await live.NextMessageAsync() };
        using var notice = JsonDocument.Parse(heard.Single(m => m.Type == DecisionTasks.RequestedMessage).Payload);
        notice.RootElement.GetProperty("title").GetString().ShouldBe(snapshot.Title);
        notice.RootElement.GetProperty("titles").GetProperty("ar").GetString().ShouldBe("اعتماد إجازة");
        notice.RootElement.GetProperty("titles").GetProperty("en").GetString().ShouldBe("Approve leave");
    }

    [Fact]
    public async Task A_decision_for_a_shift_role_is_its_holders_while_their_shift_in_the_unit_runs()
    {
        var (working, ended, standing, elsewhere, tenantWide) = (NewUser(), NewUser(), NewUser(), NewUser(), NewUser());
        var desk = "desk-" + Guid.NewGuid().ToString("n");
        var shift = Random.Shared.Next(1000, int.MaxValue).ToString();
        var scope = AccessScope.Of("unit", desk);
        var now = DateTimeOffset.UtcNow;
        await GrantAsync(new NewGrant(working, "content.review", scope, now.AddHours(-1), now.AddHours(1)), GrantSources.Shift(shift));
        await GrantAsync(new NewGrant(ended, "content.review", scope, now.AddHours(-2), now.AddHours(-1)), GrantSources.Shift(shift + "0"));
        await GrantAsync(new NewGrant(standing, "content.review", scope), GrantSources.Standing);
        await GrantAsync(new NewGrant(elsewhere, "content.review", AccessScope.Of("unit", desk + "x")), GrantSources.Shift(shift + "1"));
        await GrantAsync(new NewGrant(tenantWide, "content.review", AccessScope.Tenant), GrantSources.Shift(shift + "2"));
        await using var live = await ConnectAsync(working);
        var item = new WorkItemRef(Module, DecisionTasks.WorkItemType, Guid.NewGuid().ToString("n"));
        var assignee = DecisionAssignee.ShiftRole(desk, "content.review").ToWorkItemAssignee();

        await AssignedAsync(Snapshot(item, DecisionTasks.OpenState, assignee) with { UnitId = desk }, null, Start);

        var list = await WaitForAsync(working, l => l.Items.Count == 1);
        list.Items[0].Assignee.ShouldBe(assignee);
        // Both the list's own hint and the one that says a question is waiting, in either order.
        var heard = new[] { await live.NextMessageAsync(), await live.NextMessageAsync() };
        heard.Select(m => m.Type).Order().ShouldBe([DecisionTasks.RequestedMessage, "my-work.changed"]);
        heard.ShouldAllBe(m => m.Payload.Contains(item.ToString()));
        foreach (var other in (string[])[ended, standing, elsewhere, tenantWide, NewUser()])
            (await ListAsync(other, includeClosed: true)).Total.ShouldBe(0);
    }

    [Fact]
    public async Task A_role_without_a_unit_or_on_another_type_of_item_is_still_nobodys()
    {
        var user = NewUser();
        var desk = "desk-" + Guid.NewGuid().ToString("n");
        await GrantAsync(new NewGrant(user, "content.review", AccessScope.Of("unit", desk)),
            GrantSources.Shift(Random.Shared.Next(1000, int.MaxValue).ToString()));
        var role = WorkItemAssignee.Role("content.review");
        var order = new WorkItemRef(Module, "order", Guid.NewGuid().ToString("n"));
        var noUnit = new WorkItemRef(Module, DecisionTasks.WorkItemType, Guid.NewGuid().ToString("n"));

        await HandledAsync(await AssignedAsync(Snapshot(order, "Open", role) with { UnitId = desk }, null, Start));
        await HandledAsync(await AssignedAsync(Snapshot(noUnit, DecisionTasks.OpenState, role), null, Start));

        (await ListAsync(user, includeClosed: true)).Total.ShouldBe(0);
    }

    [Fact]
    public async Task A_decision_for_a_records_approvers_is_listed_for_whoever_qualifies_and_the_nearest_are_told()
    {
        var (nearest, higher, head) = (NewUser(), NewUser(), NewUser());
        var (requester, tenantWide, sibling, ended, otherPermission) = (NewUser(), NewUser(), NewUser(), NewUser(), NewUser());
        var (desk, news, company) = (NewUnit(), NewUnit(), NewUnit());
        const string approve = "leave.request.approve";
        var now = DateTimeOffset.UtcNow;
        var shift = Random.Shared.Next(1000, int.MaxValue).ToString();
        await GrantAsync(new NewGrant(nearest, approve, desk, now.AddHours(-1), now.AddHours(1)), GrantSources.Shift(shift));
        await GrantAsync(new NewGrant(higher, approve, news), GrantSources.Standing);
        await GrantAsync(new NewGrant(head, approve, company.ToUpperInvariant()), "org:company");
        await GrantAsync(new NewGrant(requester, approve, desk), GrantSources.Standing);
        await GrantAsync(new NewGrant(tenantWide, approve, AccessScope.Tenant), GrantSources.Standing);
        await GrantAsync(new NewGrant(sibling, approve, NewUnit()), GrantSources.Standing);
        await GrantAsync(new NewGrant(ended, approve, desk, now.AddHours(-2), now.AddHours(-1)), GrantSources.Standing);
        await GrantAsync(new NewGrant(otherPermission, "leave.request.submit", desk), GrantSources.Standing);
        await using var first = await ConnectAsync(nearest);
        await using var second = await ConnectAsync(higher);
        var rule = new ApproverRule(approve, [[desk], [news], [company]]) { Excluded = [requester.ToUpperInvariant()] };
        var item = new WorkItemRef(Module, DecisionTasks.WorkItemType, Guid.NewGuid().ToString("n"));

        await HandledAsync(await AssignedAsync(Approval(item, rule), null, Start));

        // The nearest is told (the question's own message and the list's); the others only hear that their list changed.
        var told = new[] { await first.NextMessageAsync(), await first.NextMessageAsync() };
        told.Select(m => m.Type).Order().ShouldBe([DecisionTasks.RequestedMessage, "my-work.changed"]);
        (await second.NextAsync()).ShouldContain(item.ToString());
        var mine = (await ListAsync(nearest)).Items.Single();
        mine.Assignee.ShouldBe(WorkItemAssignee.Approvers(approve));
        mine.AlsoCanDecide.ShouldBeFalse();
        foreach (var user in (string[])[higher, head])
            (await ListAsync(user)).Items.Single().AlsoCanDecide.ShouldBeTrue();
        foreach (var user in (string[])[requester, tenantWide, sibling, ended, otherPermission, NewUser()])
            (await ListAsync(user, includeClosed: true)).Total.ShouldBe(0);

        // Another event of the same open task tells nobody twice.
        await HandledAsync(await StateAsync(Approval(item, rule), DecisionTasks.OpenState, Start.AddMinutes(1)));
        (await first.NextAsync()).ShouldContain(item.ToString());
        (await second.NextAsync()).ShouldContain(item.ToString());

        // The nearest person checks out: the next level is told, once.
        await EndGrantsAsync(nearest, GrantSources.Shift(shift));
        await HandledAsync(await SendAsync(Envelope("shifts.checked-out.v1", new { userId = nearest }, "shift:" + shift, Start, "shifts")));
        var next = await second.NextMessageAsync();
        next.Type.ShouldBe(DecisionTasks.RequestedMessage);
        next.Payload.ShouldContain(item.ToString());
        (await ListAsync(higher)).Items.Single().AlsoCanDecide.ShouldBeFalse();
        (await ListAsync(head)).Items.Single().AlsoCanDecide.ShouldBeTrue();
        (await ListAsync(nearest, includeClosed: true)).Total.ShouldBe(0);
        (await infrastructure.ScalarAsync(
            $"""SELECT count(*) FROM mywork.work_item_alerts WHERE "ItemId" = '{item.Id}' """)).ShouldBe(2);

        // Answered: closed for everyone who could, and what was kept to tell people once is gone.
        await HandledAsync(await StateAsync(Approval(item, rule) with { State = DecisionTasks.AnsweredState },
            DecisionTasks.OpenState, Start.AddMinutes(2)));
        (await infrastructure.ScalarAsync(
            $"""SELECT count(*) FROM mywork.work_item_alerts WHERE "ItemId" = '{item.Id}' """)).ShouldBe(0);
        var closed = (await ListAsync(higher, includeClosed: true)).Items.Single();
        closed.State.ShouldBe(DecisionTasks.AnsweredState);
        closed.AlsoCanDecide.ShouldBeFalse();

        await HandledAsync(await RemovedAsync(item, Start.AddMinutes(3)));
        (await ListAsync(higher, includeClosed: true)).Total.ShouldBe(0);
        (await infrastructure.ScalarAsync(
            $"""SELECT count(*) FROM mywork.work_item_approver_scopes WHERE "ItemId" = '{item.Id}' """)).ShouldBe(0);
    }

    [Fact]
    public async Task A_named_approver_is_the_one_told_and_a_changed_rule_changes_who_sees_the_task()
    {
        var (nearest, named) = (NewUser(), NewUser());
        var (desk, company, moved) = (NewUnit(), NewUnit(), NewUnit());
        const string approve = "leave.request.approve";
        await GrantAsync(new NewGrant(nearest, approve, desk), GrantSources.Standing);
        await GrantAsync(new NewGrant(named, approve, company), GrantSources.Standing);
        var rule = new ApproverRule(approve, [[desk], [company]]) { Named = named };
        var item = new WorkItemRef(Module, DecisionTasks.WorkItemType, Guid.NewGuid().ToString("n"));

        await HandledAsync(await AssignedAsync(Approval(item, rule), null, Start));

        (await ListAsync(named)).Items.Single().AlsoCanDecide.ShouldBeFalse();
        (await ListAsync(nearest)).Items.Single().AlsoCanDecide.ShouldBeTrue();

        // The record moved: the desk is no longer one of its units.
        await HandledAsync(await StateAsync(Approval(item, rule with { Levels = [[moved], [company]] }),
            DecisionTasks.OpenState, Start.AddMinutes(1)));
        (await ListAsync(nearest, includeClosed: true)).Total.ShouldBe(0);
        (await ListAsync(named)).Total.ShouldBe(1);
    }

    [Fact]
    public async Task An_approvers_item_without_a_usable_rule_or_that_is_no_decision_is_nobodys()
    {
        var user = NewUser();
        var desk = NewUnit();
        const string approve = "leave.request.approve";
        await GrantAsync(new NewGrant(user, approve, desk), GrantSources.Standing);
        await GrantAsync(new NewGrant(user, approve, AccessScope.Tenant), GrantSources.Standing);
        var rule = new ApproverRule(approve, [[desk]]);
        WorkItemSnapshot[] wrong =
        [
            Approval(NewDecision(), rule) with { Approvers = null },
            Approval(NewDecision(), rule with { Levels = [[AccessScope.Tenant]] }),
            Approval(NewDecision(), rule) with { Assignee = WorkItemAssignee.Approvers("leave.other") },
            Approval(new WorkItemRef(Module, "order", Guid.NewGuid().ToString("n")), rule) with { State = "Open" }
        ];

        foreach (var snapshot in wrong)
            await HandledAsync(await AssignedAsync(snapshot, null, Start));

        (await ListAsync(user, includeClosed: true)).Total.ShouldBe(0);

        WorkItemRef NewDecision() => new(Module, DecisionTasks.WorkItemType, Guid.NewGuid().ToString("n"));
    }

    [Fact]
    public async Task The_list_needs_a_signed_in_caller()
    {
        using var client = _replica.CreateClient();
        client.DefaultRequestHeaders.Add("X-Tenant", "acme");

        (await client.GetAsync("/api/my-work")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    // ---------------------------------------------------------------- helpers

    private Task EnsureMembersTableAsync() => infrastructure.ExecuteAsync(
        "CREATE TABLE IF NOT EXISTS evt_publisher.unit_members (unit_id text NOT NULL, user_id text NOT NULL)");

    private Task JoinAsync(string unit, string user) =>
        infrastructure.ExecuteAsync($"INSERT INTO evt_publisher.unit_members VALUES ('{unit}', '{user}')");

    private static string NewUser() => "user-" + Guid.NewGuid().ToString("n");

    private static string NewUnit() => AccessScope.Of("unit", Guid.NewGuid().ToString("n"));

    private static WorkItemSnapshot Approval(WorkItemRef item, ApproverRule rule) =>
        Snapshot(item, DecisionTasks.OpenState, WorkItemAssignee.Approvers(rule.Permission)) with { Approvers = rule };

    private async Task EndGrantsAsync(string user, string source)
    {
        var tenant = _replica.Services.GetRequiredService<ITenantDirectory>().Find("acme")!;
        await using var scope = _replica.Services.CreateTenantScope(tenant);
        await scope.ServiceProvider.GetRequiredService<IGrantStore>().EndAsync(user, source, DateTimeOffset.UtcNow, TestContext.Current.CancellationToken);
    }

    private static WorkItemSnapshot Snapshot(WorkItemRef item, string state, WorkItemAssignee? assignee, DateTimeOffset? due = null) =>
        new(item, "Title " + item.Id, state, assignee, due, null);

    private static IntegrationEnvelope Envelope(string type, object data, WorkItemRef item, DateTimeOffset at) =>
        Envelope(type, data, item.ToString(), at, WorkItemEvents.ModuleOf(type)!);

    private static IntegrationEnvelope Envelope(string type, object data, string subject, DateTimeOffset at, string source) =>
        new(Guid.CreateVersion7(), type, "acme", subject, at, Guid.NewGuid().ToString("n"), source,
            JsonSerializer.SerializeToElement(data, data.GetType(), IntegrationEnvelope.JsonOptions));

    private Task PublishAsync(IntegrationEnvelope envelope) =>
        _replica.Services.GetRequiredService<IBrokerPublisher>().PublishAsync(
            new IntegrationMessage(envelope.Id, envelope.Type, envelope.TenantId, envelope.ToUtf8Bytes()), CancellationToken.None);

    private async Task<Guid> SendAsync(IntegrationEnvelope envelope)
    {
        await PublishAsync(envelope);
        return envelope.Id;
    }

    private Task<Guid> AssignedAsync(WorkItemSnapshot item, WorkItemAssignee? previous, DateTimeOffset at) =>
        SendAsync(Envelope(WorkItemEvents.Assigned(item.Ref.Module), new WorkItemAssigned(item, previous), item.Ref, at));

    private Task<Guid> StateAsync(WorkItemSnapshot item, string previous, DateTimeOffset at) =>
        SendAsync(Envelope(WorkItemEvents.StateChanged(item.Ref.Module), new WorkItemStateChanged(item, previous), item.Ref, at));

    private Task<Guid> RemovedAsync(WorkItemRef item, DateTimeOffset at) =>
        SendAsync(Envelope(WorkItemEvents.Removed(item.Module), new WorkItemRemoved(item) { Reason = "deleted" }, item, at));

    /// <summary>Waits until the module's inbox has the event, so "nothing changed" is checked after it was handled.</summary>
    private async Task HandledAsync(Guid eventId) =>
        await WaitUntilAsync(async () => await infrastructure.ScalarAsync(
            $"""SELECT count(*) FROM mywork.integration_inbox WHERE "Id" = '{eventId}'""") == 1);

    private async Task GrantAsync(NewGrant grant, string source)
    {
        var tenant = _replica.Services.GetRequiredService<ITenantDirectory>().Find("acme")!;
        await using var scope = _replica.Services.CreateTenantScope(tenant);
        await scope.ServiceProvider.GetRequiredService<IGrantStore>().AddAsync(grant, source);
    }

    private static string Token(string user) => new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
    {
        Issuer = Issuer,
        Audience = Issuer,
        Claims = new Dictionary<string, object> { ["sub"] = user, ["tenant"] = "acme" },
        Expires = DateTime.UtcNow.AddHours(1),
        SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(Key), SecurityAlgorithms.HmacSha256)
    });

    private async Task<MyWork> ListAsync(string user, bool includeClosed = false, string extra = "")
    {
        using var client = _replica.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", Token(user));
        using var response = await client.GetAsync($"/api/my-work?includeClosed={(includeClosed ? "true" : "false")}{extra}");
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<MyWork>(IntegrationEnvelope.JsonOptions))!;
    }

    private async Task<MyWork> WaitForAsync(string user, Func<MyWork, bool> done, bool includeClosed = false)
    {
        MyWork list = null!;
        await WaitUntilAsync(async () => done(list = await ListAsync(user, includeClosed)));
        return list;
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> done)
    {
        var deadline = DateTime.UtcNow.AddSeconds(45);
        while (!await done())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("The expected state did not arrive in time.");
            await Task.Delay(200);
        }
    }

    private async Task<LiveListener> ConnectAsync(string user)
    {
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(_replica.Server.BaseAddress, LiveHubMethods.Path), options =>
            {
                // The hub takes WebSockets only; the test server has its own WebSocket client.
                options.Transports = HttpTransportType.WebSockets;
                options.SkipNegotiation = true;
                options.WebSocketFactory = async (context, ct) =>
                {
                    var uri = new UriBuilder(context.Uri) { Scheme = "ws", Query = "access_token=" + Token(user) }.Uri;
                    return await _replica.Server.CreateWebSocketClient().ConnectAsync(uri, ct);
                };
            })
            .Build();
        var listener = new LiveListener(connection);
        await connection.StartAsync();
        var subscribed = await connection.InvokeAsync<LiveSubscribeResult>(LiveHubMethods.Subscribe, LiveTopics.User(user));
        subscribed.Ok.ShouldBeTrue(subscribed.Error);
        return listener;
    }

    private sealed class LiveListener : IAsyncDisposable
    {
        private readonly HubConnection _connection;
        private readonly Channel<LiveEnvelope> _messages = Channel.CreateUnbounded<LiveEnvelope>();

        public LiveListener(HubConnection connection)
        {
            _connection = connection;
            connection.On<LiveEnvelope>(LiveHubMethods.Message, m => _messages.Writer.TryWrite(m));
        }

        /// <summary>The payload of the next message, which says the list changed.</summary>
        public async Task<string> NextAsync()
        {
            var (type, payload) = await NextMessageAsync();
            type.ShouldBe("my-work.changed");
            return payload;
        }

        public async Task<(string Type, string Payload)> NextMessageAsync()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            var message = await _messages.Reader.ReadAsync(timeout.Token);
            return (message.Type, message.Payload!.Value.GetRawText());
        }

        public ValueTask DisposeAsync() => _connection.DisposeAsync();
    }

    // The API's shape as a client reads it.
    private sealed record MyWork(List<Listed> Items, int Total, List<string> ShiftIds, List<MemberUnit> Units);

    private sealed record Listed(WorkItemRef Item, string Title, string State, bool Closed, WorkItemAssignee Assignee, DateTimeOffset? DueAt,
        string? UnitId, string? Page, DateTimeOffset ChangedAt)
    {
        public Dictionary<string, string>? Titles { get; init; }
        public Dictionary<string, string>? TypeTitles { get; init; }
        public Dictionary<string, string>? StateTitles { get; init; }
        public bool AlsoCanDecide { get; init; }
    }
}
