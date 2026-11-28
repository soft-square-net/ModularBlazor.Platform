extern alias identity;

using identity::soft.square.net.WebApi.Identity.Server.Admin;
using identity::soft.square.net.WebApi.Identity.Server.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace soft.square.net.WebApi.Tests.Security;

/// <summary>Who the identity service names, and what it never returns (the rule behind the user-name lookup).</summary>
public sealed class MemberNamesTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private IdentityDb _db = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _connection.OpenAsync(Ct);
        _db = new IdentityDb(new DbContextOptionsBuilder<IdentityDb>().UseSqlite(_connection).Options);
        await _db.Database.EnsureCreatedAsync(Ct);

        Add("profile", "Account Name", MembershipStatus.Active, profile: "  Desk Name  ");
        Add("account", "Account Name", MembershipStatus.Active);
        Add("left", "Former Writer", MembershipStatus.Suspended, joined: true);
        Add("never-joined", "Suspended Invitee", MembershipStatus.Suspended, joined: false);
        Add("invited", "Invited Person", MembershipStatus.Invited);
        Add("nameless", null, MembershipStatus.Active);
        Add("mail-as-name", "someone@example.test", MembershipStatus.Active);
        Add("login-as-name", "login-as-name@example.test", MembershipStatus.Active);
        Add("elsewhere", "Other Tenant Person", MembershipStatus.Active, profile: "Globex Name", tenant: "globex");
        _db.TenantProfiles.Add(new TenantProfile { UserId = "account", TenantId = "globex", DisplayName = "Name Elsewhere" });
        await _db.SaveChangesAsync(Ct);
    }

    public async ValueTask DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private void Add(string id, string? account, MembershipStatus status, string? profile = null, bool joined = true, string tenant = "acme")
    {
        _db.Users.Add(new ApplicationUser { Id = id, UserName = $"{id}@example.test", Email = $"{id}@example.test", DisplayName = account });
        _db.TenantMemberships.Add(new TenantMembership
        {
            UserId = id, TenantId = tenant, Status = status,
            JoinedAt = joined && status != MembershipStatus.Invited ? DateTimeOffset.UtcNow : null,
        });
        if (profile is not null) _db.TenantProfiles.Add(new TenantProfile { UserId = id, TenantId = tenant, DisplayName = profile });
    }

    // NamesAsync and IsActiveMemberAsync read the database only.
    private Memberships Members => new(_db, null!, null!);

    [Fact]
    public async Task Members_and_former_members_are_named_and_everyone_else_is_absent()
    {
        var names = await Members.NamesAsync("acme",
            ["profile", "account", "left", "never-joined", "invited", "nameless", "mail-as-name", "login-as-name", "elsewhere", "unknown"], Ct);

        names.OrderBy(n => n.UserId, StringComparer.Ordinal).Select(n => $"{n.UserId}={n.DisplayName}")
            .ShouldBe(["account=Account Name", "left=Former Writer", "profile=Desk Name"]);
    }

    [Fact]
    public async Task Only_an_active_member_of_the_tenant_counts_as_one()
    {
        (await Members.IsActiveMemberAsync("acme", "account", Ct)).ShouldBeTrue();
        (await Members.IsActiveMemberAsync("acme", "left", Ct)).ShouldBeFalse();
        (await Members.IsActiveMemberAsync("acme", "invited", Ct)).ShouldBeFalse();
        (await Members.IsActiveMemberAsync("acme", "elsewhere", Ct)).ShouldBeFalse();
    }
}
