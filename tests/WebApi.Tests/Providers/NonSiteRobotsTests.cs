using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using soft.square.net.WebApi.Indexing;
using soft.square.net.WebApi.Security;
using soft.square.net.WebApi.Tenancy;

namespace soft.square.net.WebApi.Tests.Providers;

/// <summary>
/// The platform's own hosts disallow every crawler: <c>/robots.txt</c> through the real security pipeline, without a
/// token or a tenant, in Production too (where <c>Indexing:Indexable</c> is on for sites).
/// </summary>
public sealed class NonSiteRobotsTests : IAsyncLifetime
{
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
            ["Authentication:Schemes:Bearer:ValidIssuer"] = "https://id.test/",
        });
        builder.AddPlatformTenancy("broker");
        builder.AddPlatformSecurity("broker");

        _app = builder.Build();
        _app.UseRouting();
        _app.UsePlatformSecurity();
        _app.MapNonSiteRobots();
        _app.MapGet("/api/anything", () => "secret");
        await _app.StartAsync(Ct);
        var url = _app.Services.GetRequiredService<IServer>().Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.First();
        _http = new HttpClient { BaseAddress = new Uri(url) };
    }

    public async ValueTask DisposeAsync()
    {
        _http.Dispose();
        await _app.DisposeAsync();
    }

    [Fact]
    public async Task Robots_txt_disallows_everything_anonymously_and_without_a_tenant()
    {
        var response = await _http.GetAsync("/robots.txt", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("text/plain");
        (await response.Content.ReadAsStringAsync(Ct)).ShouldBe("User-agent: *\nDisallow: /\n");
        response.Headers.GetValues("X-Robots-Tag").ShouldBe(["noindex, nofollow"]);
    }

    [Fact]
    public async Task Robots_txt_is_the_same_on_a_tenant_host()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/robots.txt");
        request.Headers.Add("X-Tenant", "acme");

        var response = await _http.SendAsync(request, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(Ct)).ShouldBe(NonSiteRobots.Body);
    }

    [Fact]
    public async Task Mapping_robots_txt_opens_no_other_route()
    {
        var response = await _http.GetAsync("/api/anything", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }
}
