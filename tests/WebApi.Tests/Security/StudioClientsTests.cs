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

/// <summary>Elsa Studio's two clients: there only when configured, and the viewer never gets the API.</summary>
public sealed class StudioClientsTests : IAsyncLifetime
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

    private static IdentityServerOptions Configured(params string[] clients)
    {
        var options = new IdentityServerOptions();
        foreach (var client in clients)
        {
            var target = client == "studio" ? options.ElsaStudioClient : options.ElsaViewerClient;
            target.RedirectUris.Add("http://gateway.test/studio/elsa/authentication/login-callback");
            target.PostLogoutRedirectUris.Add("http://gateway.test/studio/elsa/authentication/logout-callback");
        }
        return options;
    }

    private async Task<IReadOnlyDictionary<string, string[]>> SeedAsync(IdentityServerOptions options)
    {
        await using var scope = _services.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        await IdentitySeeder.EnsureClientsAsync(manager, options, NullLogger.Instance, Ct);
        var result = new Dictionary<string, string[]>();
        await foreach (var application in manager.ListAsync(cancellationToken: Ct))
            result[(await manager.GetClientIdAsync(application, Ct))!] = [.. await manager.GetPermissionsAsync(application, Ct)];
        return result;
    }

    [Fact]
    public async Task Without_redirect_addresses_there_is_no_studio_client()
    {
        var clients = await SeedAsync(Configured());

        clients.Keys.ShouldNotContain("elsa-studio");
        clients.Keys.ShouldNotContain("elsa-viewer");
        clients.Keys.ShouldContain("blazor-client");
    }

    [Fact]
    public async Task Each_studio_client_is_registered_by_itself()
    {
        var clients = await SeedAsync(Configured("studio"));

        clients.Keys.ShouldContain("elsa-studio");
        clients.Keys.ShouldNotContain("elsa-viewer");
    }

    [Fact]
    public async Task The_viewer_may_ask_for_its_own_scope_only_and_no_other_client_may_ask_for_it()
    {
        var clients = await SeedAsync(Configured("studio", "viewer"));

        string[] Scopes(string client) =>
            [.. clients[client].Where(p => p.StartsWith(Permissions.Prefixes.Scope, StringComparison.Ordinal))
                .Select(p => p[Permissions.Prefixes.Scope.Length..]).Order()];

        Scopes("elsa-viewer").ShouldBe(["elsa.view", "email", "profile"]);
        Scopes("elsa-studio").ShouldBe(["api", "email", "profile"]);
        clients.Where(c => c.Key != "elsa-viewer").SelectMany(c => c.Value)
            .ShouldNotContain(Permissions.Prefixes.Scope + "elsa.view");
        foreach (var client in (string[])["elsa-studio", "elsa-viewer"])
        {
            clients[client].ShouldNotContain(Permissions.GrantTypes.RefreshToken);
            clients[client].ShouldNotContain(Permissions.GrantTypes.ClientCredentials);
        }
    }

    [Fact]
    public async Task The_viewer_scope_has_its_own_audience()
    {
        await using var scope = _services.CreateAsyncScope();
        var scopes = scope.ServiceProvider.GetRequiredService<IOpenIddictScopeManager>();
        await IdentitySeeder.EnsureScopesAsync(scopes, Ct);

        var viewer = await scopes.FindByNameAsync("elsa.view", Ct);

        (await scopes.GetResourcesAsync(viewer!, Ct)).ShouldBe([soft.square.net.WebApi.Security.RestrictedAudiences.ElsaViewerAudience]);
    }

    [Theory]
    [InlineData(false, "modular-webapi", "openid api")]
    [InlineData(false, "modular-webapi", "openid profile email")]
    [InlineData(false, "modular-elsa-viewer", "openid elsa.view")]
    // The viewer client, whatever it asks for (openid alone, say), never gets the WebApi's audience.
    [InlineData(true, "modular-elsa-viewer", "openid profile email")]
    [InlineData(true, "modular-elsa-viewer", "openid elsa.view")]
    public void A_users_token_has_one_audience(bool viewer, string audience, string scopes) =>
        TokenIssuer.ResourceOf(scopes.Split(' '), viewer).ShouldBe(audience);
}
