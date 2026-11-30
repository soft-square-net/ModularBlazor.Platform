using System.Text.Json;
using soft.square.net.WebApi.Contracts.Decisions;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.WorkItems;

namespace soft.square.net.WebApi.Tests.Decisions;

/// <summary>Who may decide about a record, and who is told first (<see cref="ApproverRule"/>).</summary>
public sealed class ApproversTests
{
    private const string Approve = "leave.request.approve";
    private static readonly DateTimeOffset Now = new(2027, 3, 1, 9, 0, 0, TimeSpan.Zero);

    private static readonly ApproverRule Rule =
        new(Approve, [["unit:desk"], ["unit:news"], ["unit:company"]]) { Excluded = ["sara"] };

    private static AccessGrant Grant(string user, string scope, string source = GrantSources.Standing, string permission = Approve,
        DateTimeOffset? from = null, DateTimeOffset? to = null) =>
        new(Guid.NewGuid(), "acme", user, permission, scope, from, to, source, Now, null);

    [Theory]
    [InlineData("unit:desk", GrantSources.Standing)]
    [InlineData("unit:news", GrantSources.Standing)]
    [InlineData("unit:company", "org:company")]
    [InlineData("unit:desk", "shift:7")]
    [InlineData("unit:company", "shift:7")]
    [InlineData("UNIT:NEWS", GrantSources.Standing)]
    public void A_position_a_direct_grant_or_a_running_shift_in_any_level_qualifies(string scope, string source) =>
        ApproverAccess.Qualifies(Rule, [Grant("omar", scope, source)], "omar", Now).ShouldBeTrue();

    [Fact]
    public void Nobody_else_qualifies()
    {
        AccessGrant[] grants =
        [
            Grant("tenant-wide", AccessScope.Tenant),
            Grant("sibling", "unit:sports"),
            Grant("child", "unit:desk-night"),
            Grant("other-permission", "unit:desk", permission: "leave.request.submit"),
            Grant("other-case", "unit:desk", permission: "Leave.Request.Approve"),
            Grant("ended", "unit:desk", "shift:1", to: Now),
            Grant("not-yet", "unit:desk", from: Now.AddMinutes(1)),
            Grant("sara", "unit:desk")
        ];
        foreach (var user in grants.Select(g => g.UserId).Append("nobody").Append(""))
            ApproverAccess.Qualifies(Rule, grants, user, Now).ShouldBeFalse(user);
        ApproverAccess.Alerted(Rule, grants, Now).ShouldBeEmpty();
    }

    [Fact]
    public void An_excluded_person_cannot_answer_as_themselves_or_through_someone_else()
    {
        AccessGrant[] grants = [Grant("sara", "unit:desk"), Grant("omar", "unit:desk")];

        ApproverAccess.Qualifies(Rule, grants, "SARA", Now).ShouldBeFalse();
        ApproverAccess.Qualifies(Rule, grants, "omar", Now).ShouldBeTrue();
        ApproverAccess.Qualifies(Rule, grants, "omar", Now, actorId: "sara").ShouldBeFalse();
        ApproverAccess.Qualifies(Rule, grants, "omar", Now, actorId: "support").ShouldBeTrue();
    }

    [Fact]
    public void The_nearest_level_that_has_anyone_is_told_and_everyone_qualified_may_still_answer()
    {
        var desk = Grant("noor", "unit:desk", "shift:7", from: Now.AddHours(-1), to: Now.AddHours(1));
        AccessGrant[] grants = [desk, Grant("sara", "unit:desk"), Grant("mona", "unit:news"), Grant("adel", "unit:news"), Grant("head", "unit:company")];

        ApproverAccess.Alerted(Rule, grants, Now).ShouldBe(["noor"]);
        ApproverAccess.Qualifies(Rule, grants, "head", Now).ShouldBeTrue();
        // The shift ends: the unit above is told, and the excluded person at the desk never counts.
        ApproverAccess.Alerted(Rule, grants, Now.AddHours(2)).ShouldBe(["adel", "mona"]);
    }

    [Fact]
    public void A_named_person_is_told_first_only_when_they_qualify_and_gets_no_right_by_being_named()
    {
        AccessGrant[] grants = [Grant("noor", "unit:desk"), Grant("head", "unit:company")];

        ApproverAccess.Alerted(Rule with { Named = "head" }, grants, Now).ShouldBe(["head"]);
        ApproverAccess.Qualifies(Rule with { Named = "head" }, grants, "noor", Now).ShouldBeTrue();
        ApproverAccess.Alerted(Rule with { Named = "stranger" }, grants, Now).ShouldBe(["noor"]);
        ApproverAccess.Qualifies(Rule with { Named = "stranger" }, grants, "stranger", Now).ShouldBeFalse();
        ApproverAccess.Alerted(Rule with { Named = "sara" }, [.. grants, Grant("sara", "unit:desk")], Now).ShouldBe(["noor"]);
    }

    [Fact]
    public void A_rule_that_could_reach_too_far_or_cannot_be_kept_is_not_valid()
    {
        Rule.IsValid().ShouldBeTrue();
        ApproverRule[] wrong =
        [
            Rule with { Permission = "" },
            Rule with { Permission = PlatformPermissions.GrantsManage },
            Rule with { Permission = "a|b" },
            Rule with { Levels = [] },
            Rule with { Levels = [[]] },
            Rule with { Levels = [[AccessScope.Tenant]] },
            Rule with { Levels = [["desk"]] },
            Rule with { Levels = [["unit:"]] },
            Rule with { Levels = [["unit:a|b"]] },
            Rule with { Levels = [["unit:a\nb"]] },
            Rule with { Levels = [["unit:" + new string('a', ApproverRule.MaxText)]] },
            Rule with { Levels = [.. Enumerable.Range(0, ApproverRule.MaxLevels + 1).Select(i => (IReadOnlyList<string>)[$"unit:{i}"])] },
            Rule with { Levels = [[.. Enumerable.Range(0, ApproverRule.MaxScopes + 1).Select(i => $"unit:{i}")]] },
            Rule with { Named = " " },
            Rule with { Excluded = ["a\nb"] },
            Rule with { Excluded = [.. Enumerable.Range(0, ApproverRule.MaxExcluded + 1).Select(i => $"u{i}")] }
        ];
        foreach (var rule in wrong)
        {
            rule.IsValid().ShouldBeFalse(rule.ToString());
            ApproverAccess.Qualifies(rule, [Grant("omar", "unit:desk"), Grant("omar", AccessScope.Tenant)], "omar", Now).ShouldBeFalse();
            DecisionAssignee.RecordApprovers(rule).IsValid.ShouldBeFalse();
        }
    }

    [Fact]
    public async Task A_decision_task_for_a_records_approvers_is_checked_by_the_rule_and_only_that()
    {
        var assignee = DecisionAssignee.RecordApprovers(Rule);
        var grants = new Grants([Grant("omar", "unit:news"), Grant("sara", "unit:desk"), Grant("wide", AccessScope.Tenant)]);

        assignee.IsValid.ShouldBeTrue();
        (assignee with { UserId = "omar" }).IsValid.ShouldBeFalse();
        (assignee with { UnitId = "desk", Permission = Approve }).IsValid.ShouldBeFalse();
        assignee.ToWorkItemAssignee().ShouldBe(WorkItemAssignee.Approvers(Approve));

        (await DecisionAccess.MayAnswerAsync(assignee, "omar", grants, Now, Ct)).ShouldBeTrue();
        (await DecisionAccess.MayAnswerAsync(assignee, "sara", grants, Now, Ct)).ShouldBeFalse();
        (await DecisionAccess.MayAnswerAsync(assignee, "wide", grants, Now, Ct)).ShouldBeFalse();
        (await DecisionAccess.MayAnswerAsync(assignee, null, grants, Now, Ct)).ShouldBeFalse();
        (await DecisionAccess.MayAnswerActingAsync(assignee, "omar", "sara", grants, Now, Ct)).ShouldBeFalse();
        // Naming one person still means that person alone.
        (await DecisionAccess.MayAnswerAsync(DecisionAssignee.User("mona"), "omar", grants, Now, Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task Holders_are_those_of_one_permission_in_the_asked_scopes()
    {
        IGrantStore grants = new Grants(
            [Grant("a", "unit:Desk"), Grant("b", "unit:sports"), Grant("c", AccessScope.Tenant), Grant("d", "unit:desk", permission: "x.y")]);

        (await grants.ListHoldersAsync(Approve, ["unit:desk"], Ct)).Select(g => g.UserId).ShouldBe(["a"]);
    }

    [Fact]
    public void The_rule_travels_with_the_work_item_event()
    {
        var item = new WorkItemSnapshot(new WorkItemRef("elsa", DecisionTasks.WorkItemType, "1"), "Leave", DecisionTasks.OpenState,
            WorkItemAssignee.Approvers(Approve), null, null) { Approvers = Rule with { Named = "omar" } };

        var json = JsonSerializer.Serialize(item, JsonSerializerOptions.Web);
        var read = JsonSerializer.Deserialize<WorkItemSnapshot>(json, JsonSerializerOptions.Web)!;

        json.ShouldContain("\"approvers\"");
        read.Assignee.ShouldBe(item.Assignee);
        read.Approvers!.Named.ShouldBe("omar");
        read.Approvers.Excluded.ShouldBe(["sara"]);
        read.Approvers.Levels.Select(l => l.Single()).ShouldBe(["unit:desk", "unit:news", "unit:company"]);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Grants(AccessGrant[] grants) : IGrantStore
    {
        public Task<IReadOnlyList<AccessGrant>> ListAsync(string? userId = null, string? source = null, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<AccessGrant>>([.. grants.Where(g => userId is null || g.UserId == userId)]);

        public Task<AccessGrant> AddAsync(NewGrant grant, string source = GrantSources.Standing, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<bool> RevokeAsync(Guid id, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<int> EndAsync(string userId, string source, DateTimeOffset at, CancellationToken ct = default) => throw new NotSupportedException();
        public Task ReplaceSourceAsync(string source, IReadOnlyCollection<NewGrant> grants, CancellationToken ct = default) => throw new NotSupportedException();
    }
}
