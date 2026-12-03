extern alias identity;

using identity::soft.square.net.WebApi.Identity.Server.Auth;
using static identity::soft.square.net.WebApi.Identity.Server.Auth.ConnectEndpoints;

namespace soft.square.net.WebApi.Tests.Security;

/// <summary>
/// The tenant of a sign-in that names none (/connect/authorize without <c>tenant</c>): a platform admin who belongs to
/// one tenant is not signed in to it without being asked, so the platform pages stay reachable.
/// </summary>
public sealed class SignInTenantChoiceTests
{
    [Fact]
    public void A_member_of_one_tenant_gets_it() =>
        ChooseTenant(false, ["acme"], platformRole: false, silent: false).ShouldBe(new TenantChoice(TenantChoiceKind.Tenant, "acme"));

    [Fact]
    public void A_member_of_several_tenants_picks_one() =>
        ChooseTenant(false, ["acme", "globex"], platformRole: false, silent: false).Kind.ShouldBe(TenantChoiceKind.Ask);

    [Fact]
    public void A_platform_admin_of_one_tenant_picks_between_it_and_the_platform() =>
        ChooseTenant(false, ["akhbar"], platformRole: true, silent: false).Kind.ShouldBe(TenantChoiceKind.Ask);

    [Fact]
    public void A_platform_admin_without_memberships_gets_the_platform() =>
        ChooseTenant(false, [], platformRole: true, silent: false).Kind.ShouldBe(TenantChoiceKind.Platform);

    [Fact]
    public void Asking_for_the_platform_gets_it_whatever_the_memberships() =>
        ChooseTenant(true, ["akhbar"], platformRole: true, silent: true).Kind.ShouldBe(TenantChoiceKind.Platform);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_silent_request_keeps_the_only_tenant_and_never_asks(bool platformRole)
    {
        ChooseTenant(false, ["akhbar"], platformRole, silent: true).ShouldBe(new TenantChoice(TenantChoiceKind.Tenant, "akhbar"));
        ChooseTenant(false, ["acme", "globex"], platformRole, silent: true).Kind.ShouldBe(TenantChoiceKind.InteractionRequired);
    }

    [Fact]
    public void The_platform_value_is_no_tenant_id() =>
        PlatformTenant.ShouldNotMatch("^[a-z0-9]+(-[a-z0-9]+)*$");
}
