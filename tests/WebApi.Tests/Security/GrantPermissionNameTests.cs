using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.Core.Identity;
using soft.square.net.WebApi.Security;
using soft.square.net.WebApi.Tenancy;

namespace soft.square.net.WebApi.Tests.Security;

/// <summary>
/// A grant names one permission exactly: checks compare names, so a pattern ("taxonomies.*") or a typo would be stored
/// and grant nothing. The grants API turns both away (400) instead of answering 201.
/// </summary>
public sealed class GrantPermissionNameTests
{
    private static readonly IReadOnlyList<ModulePermissionSet> Catalog =
    [
        new("platform", "Platform", [new(PlatformPermissions.GrantsManage)]),
        new("taxonomies", "Taxonomies", [new("taxonomies.read"), new("taxonomies.manage")]),
    ];

    [Theory]
    [InlineData("taxonomies.read")]
    [InlineData("taxonomies.manage")]
    [InlineData(PlatformPermissions.GrantsManage)]
    public void A_declared_permission_is_accepted(string permission) =>
        IdentityEndpoints.UnknownPermission(permission, Catalog).ShouldBeNull();

    [Theory]
    [InlineData("taxonomies.*")]
    [InlineData("*")]
    public void A_pattern_is_turned_away(string permission) =>
        IdentityEndpoints.UnknownPermission(permission, Catalog).ShouldNotBeNull().ShouldContain("pattern");

    [Theory]
    [InlineData("taxonomy.read")]   // typo
    [InlineData("Taxonomies.Read")] // names are case-sensitive, like the checks
    [InlineData("news.publish")]    // a module that is not installed
    public void A_permission_nobody_declares_is_turned_away(string permission) =>
        IdentityEndpoints.UnknownPermission(permission, Catalog).ShouldNotBeNull().ShouldContain("not a permission");

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void An_empty_name_is_left_to_the_store(string? permission) =>
        IdentityEndpoints.UnknownPermission(permission, Catalog).ShouldBeNull();

    [Fact]
    public async Task The_store_refuses_a_pattern_whoever_writes_it()
    {
        var services = new ServiceCollection().AddLogging();
        services.AddSingleton<Microsoft.Extensions.Configuration.IConfiguration>(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build());
        services.AddSingleton<TimeProvider>(TimeProvider.System);
        services.AddSingleton<Microsoft.AspNetCore.Http.IHttpContextAccessor, Microsoft.AspNetCore.Http.HttpContextAccessor>();
        services.AddScoped<TenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContext>());
        services.AddScoped<ITenantScopeInitializer>(sp => sp.GetRequiredService<TenantContext>());
        services.AddSingleton<IGrantRepository, InMemoryGrantRepository>();
        services.AddSingleton<GrantCache>();
        services.AddSingleton<IGrantChangeBus, LocalGrantChangeBus>();
        services.AddScoped<IGrantStore, GrantStore>();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateTenantScope(new TenantInfo("acme", "Acme", TenantStatus.Active, [], "", ""));
        var store = scope.ServiceProvider.GetRequiredService<IGrantStore>();

        var e = await Should.ThrowAsync<ArgumentException>(() =>
            store.AddAsync(new NewGrant("u-1", "taxonomies.*", AccessScope.Tenant), ct: TestContext.Current.CancellationToken));

        e.Message.ShouldContain("pattern");
        (await store.ListAsync(ct: TestContext.Current.CancellationToken)).ShouldBeEmpty();
    }
}
