using soft.square.net.WebApi.Contracts.Decisions;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.WorkItems;

namespace soft.square.net.WebApi.Tests.Decisions;

/// <summary>Who may answer a decision task: its assignee, as the grants say at that moment.</summary>
public sealed class DecisionAccessTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);
    private static readonly DecisionAssignee Desk = DecisionAssignee.ShiftRole("desk-1", "content.review");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static AccessGrant Grant(string user, string permission = "content.review", string scope = "unit:desk-1",
        string source = "shift:7", int fromHours = -1, int toHours = 1, string tenant = "acme") =>
        new(Guid.NewGuid(), tenant, user, permission, scope, Now.AddHours(fromHours), Now.AddHours(toHours), source, Now.AddDays(-1), null);

    private static Task<bool> MayAsync(DecisionAssignee assignee, string? user, params AccessGrant[] grants) =>
        DecisionAccess.MayAnswerAsync(assignee, user, new Grants(grants), Now, Ct);

    [Fact]
    public async Task A_users_task_is_that_users_alone()
    {
        (await MayAsync(DecisionAssignee.User("amal"), "amal")).ShouldBeTrue();
        // Not another person, whatever they hold, and nobody without a signed-in id.
        (await MayAsync(DecisionAssignee.User("amal"), "badr", Grant("badr"), Grant("badr", "workflow.run", "tenant", ""))).ShouldBeFalse();
        (await MayAsync(DecisionAssignee.User("amal"), null)).ShouldBeFalse();
        (await MayAsync(DecisionAssignee.User("amal"), "Amal")).ShouldBeFalse();
    }

    [Fact]
    public async Task A_shift_role_is_whoever_holds_it_on_a_running_shift_of_the_unit_now()
    {
        (await MayAsync(Desk, "amal", Grant("amal"))).ShouldBeTrue();
        (await MayAsync(Desk, "amal")).ShouldBeFalse();
    }

    [Fact]
    public async Task A_shift_that_ended_or_has_not_started_gives_nothing()
    {
        (await MayAsync(Desk, "amal", Grant("amal", fromHours: -9, toHours: -1))).ShouldBeFalse();
        (await MayAsync(Desk, "amal", Grant("amal", toHours: 0))).ShouldBeFalse(); // the last moment is outside
        (await MayAsync(Desk, "amal", Grant("amal", fromHours: 1, toHours: 9))).ShouldBeFalse();
    }

    [Theory]
    [InlineData("content.review", "unit:desk-2", "shift:7")]   // another unit
    [InlineData("content.review", "tenant", "shift:7")]        // the whole tenant is not the unit
    [InlineData("content.review", "desk-1", "shift:7")]
    [InlineData("content.publish", "unit:desk-1", "shift:7")]  // another permission
    [InlineData("content.review", "unit:desk-1", "")]          // a standing grant is no shift
    [InlineData("content.review", "unit:desk-1", "standing")]
    [InlineData("content.review", "unit:desk-1", "shift:")]
    [InlineData("content.review", "unit:desk-1", "rota:7")]
    public async Task Only_a_shift_grant_of_that_permission_in_that_unit_counts(string permission, string scope, string source)
    {
        (await MayAsync(Desk, "amal", Grant("amal", permission, scope, source))).ShouldBeFalse();
    }

    [Fact]
    public async Task Another_users_grant_counts_for_nobody_else_even_if_a_store_returns_it()
    {
        (await MayAsync(Desk, "amal", Grant("badr"))).ShouldBeFalse();
    }

    [Fact]
    public async Task An_assignee_is_exactly_one_of_a_user_and_a_role_in_a_unit()
    {
        new DecisionAssignee().IsValid.ShouldBeFalse();
        new DecisionAssignee { UserId = "amal", Permission = "content.review" }.IsValid.ShouldBeFalse();
        new DecisionAssignee { UnitId = "desk-1" }.IsValid.ShouldBeFalse();
        new DecisionAssignee { Permission = "content.review" }.IsValid.ShouldBeFalse();
        (await MayAsync(new DecisionAssignee { UserId = "amal", UnitId = "desk-1" }, "amal", Grant("amal"))).ShouldBeFalse();

        DecisionAssignee.User("amal").ToWorkItemAssignee().ShouldBe(WorkItemAssignee.User("amal"));
        Desk.ToWorkItemAssignee().ShouldBe(WorkItemAssignee.Role("content.review"));
    }

    [Theory]
    [InlineData("approve", true)]
    [InlineData("send-back_2", true)]
    [InlineData("2nd", false)]
    [InlineData("send back", false)]
    [InlineData("", false)]
    [InlineData("موافق", false)]
    public void A_choice_key_is_a_plain_name(string key, bool valid) => DecisionTasks.IsValidChoiceKey(key).ShouldBe(valid);

    private sealed class Grants(AccessGrant[] grants) : IGrantStore
    {
        // The platform's store is one tenant's; a user filter is all this needs.
        public Task<IReadOnlyList<AccessGrant>> ListAsync(string? userId = null, string? source = null, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<AccessGrant>>(grants);

        public Task<AccessGrant> AddAsync(NewGrant grant, string source = GrantSources.Standing, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<bool> RevokeAsync(Guid id, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<int> EndAsync(string userId, string source, DateTimeOffset at, CancellationToken ct = default) => throw new NotSupportedException();
        public Task ReplaceSourceAsync(string source, IReadOnlyCollection<NewGrant> grants, CancellationToken ct = default) => throw new NotSupportedException();
    }
}
