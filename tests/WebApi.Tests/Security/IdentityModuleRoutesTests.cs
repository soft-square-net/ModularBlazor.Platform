using System.Net;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Modules.Core.Identity;
using soft.square.net.WebApi.Security;
using soft.square.net.WebApi.Tenancy;
using soft.square.net.WebApi.Tests.Live;

namespace soft.square.net.WebApi.Tests.Security;

/// <summary>
/// The "identity" core module lists no users: every route it maps is listed here, so a new one is a deliberate change.
/// </summary>
public sealed class IdentityModuleRoutesTests : IAsyncLifetime
{
    private static readonly byte[] Key = Encoding.UTF8.GetBytes("live-tests-signing-key-0123456789-abcdef");

    private WebApplication _app = null!;
    private HttpClient _http = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Tenancy:Tenants:0:Id"] = "acme",
            ["Authentication:Schemes:Bearer:ValidIssuer"] = LiveTestHost.Issuer,
            ["Authentication:Schemes:Bearer:ValidAudiences:0"] = LiveTestHost.Issuer,
            ["Authentication:Schemes:Bearer:SigningKeys:0:Issuer"] = LiveTestHost.Issuer,
            ["Authentication:Schemes:Bearer:SigningKeys:0:Value"] = Convert.ToBase64String(Key),
        });
        builder.AddPlatformTenancy("broker");
        builder.AddPlatformSecurity("broker");
        var module = new IdentityModule();
        module.ConfigureServices(builder.Services, new ConfigurationBuilder().AddInMemoryCollection(module.Manifest.DefaultSettings).Build());

        _app = builder.Build();
        _app.UseRouting();
        _app.UsePlatformSecurity();
        new IdentityEndpoints().AddRoutes(_app.MapGroup("/api/identity"));
        await _app.StartAsync(Ct);
        var url = _app.Services.GetRequiredService<IServer>().Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.First();
        _http = new HttpClient { BaseAddress = new Uri(url) };
    }

    public async ValueTask DisposeAsync()
    {
        _http.Dispose();
        await _app.DisposeAsync();
    }

    [Theory]
    [InlineData("/api/identity/users")]
    [InlineData("/api/identity/users/admin")]
    [InlineData("/api/identity/users/editor")]
    public async Task There_is_no_user_directory_not_even_for_a_platform_administrator(string path)
    {
        _http.DefaultRequestHeaders.Authorization = new("Bearer", LiveTestHost.Token("root", "acme", PlatformRoles.Admin));

        var response = await _http.GetAsync(path, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync(Ct)).ShouldNotContain("@");
    }

    [Fact]
    public void The_module_maps_only_these_routes_and_ships_no_user_settings()
    {
        var routes = ((IEndpointRouteBuilder)_app).DataSources.SelectMany(s => s.Endpoints).OfType<RouteEndpoint>()
            .Select(e => $"{string.Join(",", e.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods)} {e.RoutePattern.RawText}")
            .Order(StringComparer.Ordinal);

        routes.ShouldBe(
        [
            "DELETE /api/identity/grants/{id:guid}",
            "GET /api/identity/grants/",
            "GET /api/identity/me",
            "GET /api/identity/permissions",
            "POST /api/identity/grants/",
            "POST /api/identity/users/names",
            "POST /api/identity/users/search",
        ]);
        new IdentityModule().Manifest.DefaultSettings.ShouldBeEmpty();
    }
}
