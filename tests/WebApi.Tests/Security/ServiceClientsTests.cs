extern alias identity;

using identity::soft.square.net.WebApi.Identity.Server.Auth;
using identity::soft.square.net.WebApi.Identity.Server.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using OpenIddict.Abstractions;
using OpenIddict.EntityFrameworkCore.Models;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace soft.square.net.WebApi.Tests.Security;

/// <summary><c>Identity:ServiceClients</c>: a client of its own for each connector, and never more than that.</summary>
public sealed class ServiceClientsTests : IAsyncLifetime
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

    private static IdentityServerOptions Listing(params (string Id, string? Secret)[] clients)
    {
        var options = new IdentityServerOptions();
        options.ElsaClient.ClientSecret = "engine-test-secret";
        options.ServiceClients.AddRange(clients.Select(c => new ExtraServiceClientOptions { ClientId = c.Id, ClientSecret = c.Secret }));
        return options;
    }

    private async Task<T> WithManagerAsync<T>(Func<RotatingApplicationManager, Task<T>> use)
    {
        await using var scope = _services.CreateAsyncScope();
        return await use((RotatingApplicationManager)scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>());
    }

    private Task SeedAsync(IdentityServerOptions options) => WithManagerAsync(async manager =>
    {
        await IdentitySeeder.EnsureClientsAsync(manager, options, NullLogger.Instance, Ct);
        return true;
    });

    /// <summary>The client's permissions, sorted; null when there is no such client.</summary>
    private Task<string[]?> PermissionsAsync(string client) => WithManagerAsync(async manager =>
        await manager.FindByClientIdAsync(client, Ct) is { } found
            ? (string[]?)[.. (await manager.GetPermissionsAsync(found, Ct)).Order(StringComparer.Ordinal)]
            : null);

    private Task<bool> SignsInAsync(string client, string secret) => WithManagerAsync(async manager =>
        await manager.FindByClientIdAsync(client, Ct) is { } found && await manager.ValidateClientSecretAsync(found, secret, Ct));

    [Fact]
    public async Task Each_entry_is_a_client_credentials_client_for_the_api_only_with_its_own_secret()
    {
        await SeedAsync(Listing(("organization-connector", "first-test-secret"), ("shifts-organization", "second-test-secret")));

        string[] only = [.. new[] { Permissions.Endpoints.Token, Permissions.GrantTypes.ClientCredentials, Permissions.Prefixes.Scope + "api" }
            .Order(StringComparer.Ordinal)];
        (await PermissionsAsync("organization-connector")).ShouldBe(only);
        (await PermissionsAsync("shifts-organization")).ShouldBe(only);
        // Never more than the client they borrowed.
        (await PermissionsAsync("elsa-workflows")).ShouldBe(only);
        (await SignsInAsync("organization-connector", "first-test-secret")).ShouldBeTrue();
        (await SignsInAsync("organization-connector", "second-test-secret")).ShouldBeFalse();
        (await SignsInAsync("organization-connector", "engine-test-secret")).ShouldBeFalse();
        (await SignsInAsync("elsa-workflows", "first-test-secret")).ShouldBeFalse();
    }

    [Fact]
    public async Task An_entry_without_a_secret_is_not_registered_and_the_engines_client_is_as_before()
    {
        await SeedAsync(Listing(("organization-connector", null), ("shifts-organization", "")));

        (await PermissionsAsync("organization-connector")).ShouldBeNull();
        (await PermissionsAsync("shifts-organization")).ShouldBeNull();
        (await SignsInAsync("elsa-workflows", "engine-test-secret")).ShouldBeTrue();
    }

    [Fact]
    public async Task The_entries_are_registered_when_the_engines_client_has_no_secret()
    {
        var options = Listing(("organization-connector", "first-test-secret"));
        options.ElsaClient.ClientSecret = null;

        await SeedAsync(options);

        (await SignsInAsync("organization-connector", "first-test-secret")).ShouldBeTrue();
    }

    [Theory]
    [InlineData("blazor-client")]
    [InlineData("elsa-workflows")]
    [InlineData("elsa-viewer")]
    [InlineData("webapi-identity-admin")]
    [InlineData("webapi-impersonation")]
    [InlineData("scalar-client")]
    [InlineData("")]
    [InlineData("Organization Connector")]
    [InlineData("3f2504e0-4f89-11d3-9a0c-0305e82c3301")]
    public async Task A_wrong_id_stops_the_service_before_any_client_is_written(string id)
    {
        var refused = await Should.ThrowAsync<InvalidOperationException>(() => SeedAsync(Listing((id, "first-test-secret"))));

        refused.Message.ShouldContain("Identity:ServiceClients:0:ClientId");
        refused.Message.ShouldNotContain("first-test-secret");
        (await PermissionsAsync("blazor-client")).ShouldBeNull();
    }

    [Fact]
    public async Task The_same_id_twice_is_refused()
    {
        var refused = await Should.ThrowAsync<InvalidOperationException>(
            () => SeedAsync(Listing(("shifts-organization", "first-test-secret"), ("shifts-organization", "second-test-secret"))));

        refused.Message.ShouldContain("Identity:ServiceClients:1:ClientId");
    }

    [Fact]
    public async Task A_client_made_in_the_admin_UI_is_left_as_it_is()
    {
        await WithManagerAsync(async manager =>
        {
            await manager.CreateAsync(new OpenIddictApplicationDescriptor
            {
                ClientId = "organization-connector",
                ClientSecret = "made-in-the-ui-secret",
                ClientType = ClientTypes.Confidential,
                Properties = { [RotatingApplicationManager.ManagedBy] = System.Text.Json.JsonSerializer.SerializeToElement(RotatingApplicationManager.ManagedByUi) },
            }, Ct);
            return true;
        });

        await SeedAsync(Listing(("organization-connector", "first-test-secret")));

        (await SignsInAsync("organization-connector", "made-in-the-ui-secret")).ShouldBeTrue();
        (await SignsInAsync("organization-connector", "first-test-secret")).ShouldBeFalse();
        (await PermissionsAsync("organization-connector"))!.ShouldBeEmpty();
    }
}
