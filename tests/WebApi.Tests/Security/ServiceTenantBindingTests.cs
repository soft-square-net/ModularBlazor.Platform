extern alias identity;

using identity::soft.square.net.WebApi.Identity.Server.Auth;
using identity::soft.square.net.WebApi.Identity.Server.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using OpenIddict.Abstractions;
using OpenIddict.EntityFrameworkCore.Models;

namespace soft.square.net.WebApi.Tests.Security;

/// <summary>Who may ask for a tenant-bound service token, and for which tenants (<c>Identity:ServiceClients:n:BoundTenants</c>).</summary>
public sealed class ServiceTenantBindingTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private ServiceProvider _services = null!;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _connection.OpenAsync(Ct);
        var services = new ServiceCollection().AddLogging();
        services.AddDbContext<IdentityDb>(db => db.UseSqlite(_connection).UseOpenIddict());
        services.AddOpenIddict().AddCore(o =>
        {
            o.UseEntityFrameworkCore().UseDbContext<IdentityDb>();
            o.ReplaceApplicationManager<OpenIddictEntityFrameworkCoreApplication, RotatingApplicationManager>();
        });
        _services = services.BuildServiceProvider();
        await using var scope = _services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IdentityDb>().Database.EnsureCreatedAsync(Ct);
    }

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private async Task<IReadOnlyList<string>> AllowedAfterSeedingAsync(string client, params string[] bound)
    {
        var options = new IdentityServerOptions();
        options.ElsaClient.ClientSecret = "engine-test-secret";
        options.ServiceClients.Add(new ExtraServiceClientOptions { ClientId = client, ClientSecret = "first-test-secret", BoundTenants = [.. bound] });
        await using var scope = _services.CreateAsyncScope();
        var manager = (RotatingApplicationManager)scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        await IdentitySeeder.EnsureClientsAsync(manager, options, NullLogger.Instance, Ct);
        var app = (await manager.FindByClientIdAsync(client, Ct))!;
        return ServiceTenantBinding.Allowed(await manager.GetPropertiesAsync(app, Ct));
    }

    [Fact]
    public async Task The_configured_list_is_stored_normalized_and_without_a_wildcard()
    {
        (await AllowedAfterSeedingAsync("archiving-service", "Daily", " weekly ", "daily", "*", "")).ShouldBe(["daily", "weekly"]);
    }

    [Fact]
    public async Task A_client_without_a_list_has_none_and_the_elsa_client_never_has_one()
    {
        (await AllowedAfterSeedingAsync("archiving-service")).ShouldBeEmpty();

        await using var scope = _services.CreateAsyncScope();
        var manager = (RotatingApplicationManager)scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        ServiceTenantBinding.Allowed(await manager.GetPropertiesAsync((await manager.FindByClientIdAsync("elsa-workflows", Ct))!, Ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Re_seeding_with_a_shorter_list_takes_the_removed_tenants_away()
    {
        await AllowedAfterSeedingAsync("archiving-service", "daily", "weekly");

        (await AllowedAfterSeedingAsync("archiving-service", "daily")).ShouldBe(["daily"]);
        (await AllowedAfterSeedingAsync("archiving-service")).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("daily", true)]
    [InlineData("DAILY", true)]   // ids are matched without regard to case
    [InlineData(" daily ", true)]
    [InlineData("weekly", false)]  // not in the client's list
    [InlineData("*", false)]       // never a wildcard
    [InlineData("daily2", false)]
    public void Only_a_listed_tenant_is_allowed(string asked, bool allowed) =>
        (ServiceTenantBinding.Refusal(asked, ["daily"], ["api"]) is null).ShouldBe(allowed);

    [Fact]
    public void A_client_with_no_list_is_refused_for_every_tenant() =>
        ServiceTenantBinding.Refusal("daily", [], ["api"]).ShouldNotBeNull();

    [Theory]
    [InlineData("identity.admin")]
    [InlineData("identity.members")]
    [InlineData("identity.impersonate")]
    [InlineData("elsa.view")]
    public void A_bound_token_is_only_for_the_api_scope(string scope)
    {
        ServiceTenantBinding.Refusal("daily", ["daily"], ["api"]).ShouldBeNull();
        ServiceTenantBinding.Refusal("daily", ["daily"], ["api", scope]).ShouldNotBeNull();
        ServiceTenantBinding.Refusal("daily", ["daily"], [scope]).ShouldNotBeNull();
    }
}
