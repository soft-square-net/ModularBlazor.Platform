using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Contracts.Units;
using soft.square.net.WebApi.Security;
using soft.square.net.WebApi.Tenancy;

namespace soft.square.net.WebApi.Tests.Security;

/// <summary>
/// The host side of <see cref="IUnitMembershipSource"/>: one loaded module answers, in a scope of the caller's tenant,
/// and in every doubtful case nobody is a member.
/// </summary>
public sealed class UnitMembershipTests
{
    private static readonly TenantInfo Acme = new("acme", "Acme", TenantStatus.Active, [], "", "");

    private readonly UnitMembershipSources _sources =
        new(NullLogger<UnitMembershipSources>.Instance, new ServiceCollection().BuildServiceProvider());

    private IUnitMemberships For(TenantInfo? tenant)
    {
        var context = new TenantContext();
        if (tenant is not null) context.Use(tenant, "test");
        return new UnitMemberships(_sources, context);
    }

    private static IServiceProvider Module(Func<string, Fake> source)
    {
        var services = new ServiceCollection();
        services.AddScoped<TenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContext>());
        services.AddScoped<ITenantScopeInitializer>(sp => sp.GetRequiredService<TenantContext>());
        services.AddScoped<IUnitMembershipSource>(sp => source(sp.GetRequiredService<ITenantContext>().Required.Id));
        return services.BuildServiceProvider();
    }

    private static IServiceProvider Module(params string[] units) => Module(_ => new Fake(units, ["u1"]));

    [Fact]
    public async Task The_loaded_module_answers_for_the_current_tenant_and_is_forgotten_on_release()
    {
        var module = Module(tenant => new Fake([tenant + "-desk"], ["member-of-" + tenant]));
        var memberships = For(Acme);
        (await memberships.MemberOfAsync("u1", ["acme-desk"])).ShouldBeEmpty(); // not loaded here

        _sources.Loaded("organization", module);
        (await memberships.MemberOfAsync("u1", ["acme-desk", "globex-desk"])).Select(u => u.UnitId).ShouldBe(["acme-desk"]);
        (await memberships.MembersAsync("acme-desk")).ShouldBe(["member-of-acme"]);

        await _sources.ReleasingAsync("organization", module);
        (await memberships.MemberOfAsync("u1", ["acme-desk"])).ShouldBeEmpty();
        (await memberships.MembersAsync("acme-desk")).ShouldBeEmpty();
    }

    [Fact]
    public async Task Only_units_that_were_asked_about_come_back()
    {
        _sources.Loaded("organization", Module("asked", "asked", "not-asked", "ASKED"));

        (await For(Acme).MemberOfAsync("u1", ["asked", "other"])).Select(u => u.UnitId).ShouldBe(["asked"]);
    }

    [Fact]
    public async Task Nobody_is_a_member_without_a_tenant_a_user_or_a_unit()
    {
        _sources.Loaded("organization", Module("desk"));

        (await For(null).MemberOfAsync("u1", ["desk"])).ShouldBeEmpty();
        (await For(null).MembersAsync("desk")).ShouldBeEmpty();
        (await For(Acme).MemberOfAsync("", ["desk"])).ShouldBeEmpty();
        (await For(Acme).MemberOfAsync("u1", [])).ShouldBeEmpty();
        (await For(Acme).MembersAsync("")).ShouldBeEmpty();
    }

    [Fact]
    public async Task Two_modules_that_answer_are_both_refused_until_one_is_released()
    {
        var (first, second) = (Module("desk"), Module("desk"));
        _sources.Loaded("organization", first);
        _sources.Loaded("another", second);
        (await For(Acme).MemberOfAsync("u1", ["desk"])).ShouldBeEmpty();
        (await For(Acme).MembersAsync("desk")).ShouldBeEmpty();

        await _sources.ReleasingAsync("another", second);
        (await For(Acme).MembersAsync("desk")).ShouldBe(["u1"]);
    }

    [Fact]
    public async Task A_module_without_a_source_does_not_count_and_a_swap_keeps_the_new_copy()
    {
        var old = Module("old");
        _sources.Loaded("content", new ServiceCollection().BuildServiceProvider());
        _sources.Loaded("organization", old);
        _sources.Loaded("organization", Module("new")); // the new copy is loaded before the old one is released
        await _sources.ReleasingAsync("organization", old);

        (await For(Acme).MemberOfAsync("u1", ["old", "new"])).Select(u => u.UnitId).ShouldBe(["new"]);
    }

    [Fact]
    public async Task A_source_that_fails_or_hangs_gives_nobody()
    {
        var broken = Module(_ => throw new InvalidOperationException("boom"));
        _sources.Loaded("organization", broken);
        (await For(Acme).MemberOfAsync("u1", ["desk"])).ShouldBeEmpty();
        await _sources.ReleasingAsync("organization", broken);

        _sources.Timeout = TimeSpan.FromMilliseconds(100);
        _sources.Loaded("organization", Module(_ => new Fake(["desk"], ["u1"]) { Hang = true }));
        (await For(Acme).MembersAsync("desk")).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_caller_that_gives_up_is_not_told_nobody()
    {
        _sources.Loaded("organization", Module(_ => new Fake(["desk"], ["u1"]) { Hang = true }));
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Should.ThrowAsync<OperationCanceledException>(() => For(Acme).MembersAsync("desk", cancel.Token));
    }

    /// <summary>Answers every unit it has, asked or not, so the host's own filter is what is tested.</summary>
    private sealed class Fake(string[] units, string[] members) : IUnitMembershipSource
    {
        public bool Hang { get; init; }

        public Task<IReadOnlyList<MemberUnit>> MemberOfAsync(string userId, IReadOnlyCollection<string> unitIds, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<MemberUnit>>([.. units.Select(u => new MemberUnit(u))]);

        public async Task<IReadOnlyList<string>> MembersAsync(string unitId, CancellationToken ct)
        {
            if (Hang) await Task.Delay(TimeSpan.FromMinutes(1), CancellationToken.None); // ignores the token on purpose
            return members;
        }
    }
}
