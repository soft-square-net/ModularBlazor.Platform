extern alias identity;

using identity::soft.square.net.WebApi.Identity.Server.Admin;
using identity::soft.square.net.WebApi.Identity.Server.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace soft.square.net.WebApi.Tests.Security;

/// <summary>The member search behind the user picker: who is found, and when email addresses take part.</summary>
public sealed class MemberSearchTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private IdentityDb _db = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _connection.OpenAsync(Ct);
        _db = new IdentityDb(new DbContextOptionsBuilder<IdentityDb>().UseSqlite(_connection).Options);
        await _db.Database.EnsureCreatedAsync(Ct);

        Add("mona", "Mona Ali", MembershipStatus.Active, email: "mona@acme.test");
        Add("desk", "Account Name", MembershipStatus.Active, profile: "Desk Editor", email: "desk@acme.test");
        Add("left", "Former Writer", MembershipStatus.Suspended, joined: true, email: "former@acme.test");
        Add("never-joined", "Suspended Invitee", MembershipStatus.Suspended, joined: false);
        Add("invited", "Invited Person", MembershipStatus.Invited);
        Add("nameless", null, MembershipStatus.Active, email: "hidden.person@acme.test");
        Add("elsewhere", "Mona Elsewhere", MembershipStatus.Active, tenant: "globex");
        await _db.SaveChangesAsync(Ct);
    }

    public async ValueTask DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private void Add(string id, string? account, MembershipStatus status, string? profile = null, bool joined = true, string tenant = "acme",
        string? email = null)
    {
        email ??= $"{id}@example.test";
        _db.Users.Add(new ApplicationUser { Id = id, UserName = email, Email = email, DisplayName = account });
        _db.TenantMemberships.Add(new TenantMembership
        {
            UserId = id, TenantId = tenant, Status = status,
            JoinedAt = joined && status != MembershipStatus.Invited ? DateTimeOffset.UtcNow : null,
        });
        if (profile is not null) _db.TenantProfiles.Add(new TenantProfile { UserId = id, TenantId = tenant, DisplayName = profile });
    }

    private Memberships Members => new(_db, null!, null!);

    private static string Show(MemberSearchItem i) => $"{i.UserId}={i.DisplayName}|{i.Email}|{i.Status}";

    [Fact]
    public async Task Without_emails_it_finds_joined_members_by_name_only()
    {
        var page = await Members.SearchAsync("acme", new MemberSearchInput(), includeEmails: false, Ct);

        page.Items.Select(Show).ShouldBe(["desk=Desk Editor||Active", "left=Former Writer||Suspended", "mona=Mona Ali||Active"]);
        page.HasMore.ShouldBeFalse();
    }

    [Fact]
    public async Task Without_emails_an_address_finds_nobody()
    {
        (await Members.SearchAsync("acme", new MemberSearchInput("mona@"), includeEmails: false, Ct)).Items.ShouldBeEmpty();
        (await Members.SearchAsync("acme", new MemberSearchInput("hidden.person"), includeEmails: false, Ct)).Items.ShouldBeEmpty();
        // The input's own flag is not the caller's right: the route decides.
        (await Members.SearchAsync("acme", new MemberSearchInput("mona@", IncludeEmails: true), includeEmails: false, Ct)).Items.ShouldBeEmpty();
    }

    [Fact]
    public async Task With_emails_it_matches_and_returns_addresses()
    {
        var page = await Members.SearchAsync("acme", new MemberSearchInput("ACME.TEST"), includeEmails: true, Ct);

        page.Items.Select(Show).ShouldBe([
            "desk=Desk Editor|desk@acme.test|Active",
            "left=Former Writer|former@acme.test|Suspended",
            "nameless=hidden.person@acme.test|hidden.person@acme.test|Active",
            "mona=Mona Ali|mona@acme.test|Active",
        ], ignoreOrder: true);
    }

    [Fact]
    public async Task A_name_is_found_in_the_tenant_profile_or_the_account_case_insensitively()
    {
        (await Members.SearchAsync("acme", new MemberSearchInput("desk ed"), false, Ct)).Items.Select(i => i.UserId).ShouldBe(["desk"]);
        (await Members.SearchAsync("acme", new MemberSearchInput("account"), false, Ct)).Items.Select(i => i.UserId).ShouldBe(["desk"]);
        (await Members.SearchAsync("acme", new MemberSearchInput("mona"), false, Ct)).Items.Select(i => i.UserId).ShouldBe(["mona"]);
    }

    [Fact]
    public async Task Pages_are_read_one_more_than_asked()
    {
        var first = await Members.SearchAsync("acme", new MemberSearchInput(Take: 2), false, Ct);
        first.Items.Select(i => i.UserId).ShouldBe(["desk", "left"]);
        first.HasMore.ShouldBeTrue();

        var second = await Members.SearchAsync("acme", new MemberSearchInput(Skip: 2, Take: 2), false, Ct);
        second.Items.Select(i => i.UserId).ShouldBe(["mona"]);
        second.HasMore.ShouldBeFalse();
    }

    [Fact]
    public async Task Ids_return_those_members_and_nobody_else()
    {
        var page = await Members.SearchAsync("acme",
            new MemberSearchInput(Ids: ["mona", "left", "invited", "never-joined", "elsewhere", "unknown", ""]), false, Ct);

        page.Items.Select(i => i.UserId).ShouldBe(["left", "mona"]);
        page.HasMore.ShouldBeFalse();
    }

    [Fact]
    public async Task Inputs_outside_the_limits_are_refused()
    {
        await Should.ThrowAsync<ArgumentException>(() => Members.SearchAsync("acme", new MemberSearchInput(Take: 0), false, Ct));
        await Should.ThrowAsync<ArgumentException>(() => Members.SearchAsync("acme", new MemberSearchInput(Take: MemberSearchInput.MaxTake + 1), false, Ct));
        await Should.ThrowAsync<ArgumentException>(() => Members.SearchAsync("acme", new MemberSearchInput(Skip: -1), false, Ct));
        await Should.ThrowAsync<ArgumentException>(() => Members.SearchAsync("acme", new MemberSearchInput(new string('x', 101)), false, Ct));
        await Should.ThrowAsync<ArgumentException>(() => Members.SearchAsync("acme",
            new MemberSearchInput(Ids: Enumerable.Range(0, MemberSearchInput.MaxIds + 1).Select(i => $"u{i}").ToList()), false, Ct));
    }
}
