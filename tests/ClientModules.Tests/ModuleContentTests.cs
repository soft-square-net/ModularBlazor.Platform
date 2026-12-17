using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.Core.ClientModules;

namespace soft.square.net.ClientModules.Tests;

/// <summary>
/// /_content/{packageId}/** (the host rewrites it to /api/client-modules/content/...): a public module's active
/// version, by the address Razor class libraries use, for pages rendered outside the Blazor client.
/// </summary>
public sealed class ModuleContentTests : IDisposable
{
    private const string Assembly = "soft.square.net.ClientModules.Fixture";

    private static readonly string FixturePath = typeof(ModuleContentTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(a => a.Key == "FixtureModule").Value!;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "client-module-content-" + Guid.NewGuid().ToString("N")[..8]);

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private ClientModuleCatalog Catalog() => new(
        Options.Create(new ClientModulesOptions { Path = _root }),
        new Environment(_root),
        NullLogger<ClientModuleCatalog>.Instance);

    private static async Task Install(ClientModuleCatalog catalog, ClientModuleSettings? settings = null)
    {
        var upload = await catalog.UploadAsync("fixture.dll", new MemoryStream(File.ReadAllBytes(FixturePath)), "test", CancellationToken.None);
        await catalog.InstallAsync(upload.Token, new InstallClientModule(settings ?? new ClientModuleSettings
        {
            RequiresAuth = false, RoutePrefixes = ["fixture"], Styles = ["css/fixture.css"]
        }, Replace: true), "test", CancellationToken.None);
    }

    [Theory]
    [InlineData(Assembly)]
    [InlineData("SOFT.SQUARE.NET.CLIENTMODULES.FIXTURE")]
    [InlineData("Module.Fixture")] // the catalog id
    public async Task A_public_module_s_file_is_found_by_its_assembly_name_or_id(string packageId)
    {
        var catalog = Catalog();
        await Install(catalog);

        var found = catalog.ResolveContent(packageId, "css/fixture.css");

        found.ShouldNotBeNull();
        found.Value.Asset.Path.ShouldBe("css/fixture.css");
        File.Exists(found.Value.Path).ShouldBeTrue();
    }

    [Theory]
    [InlineData("../fixture.dll")]
    [InlineData("css/../../fixture.dll")]
    [InlineData("css/../css/fixture.css")]
    [InlineData("css//fixture.css")]
    [InlineData("C:/Windows/win.ini")]
    [InlineData("css/missing.css")]
    [InlineData("")]
    public async Task Only_recorded_files_are_served(string path)
    {
        var catalog = Catalog();
        await Install(catalog);

        catalog.ResolveContent(Assembly, path).ShouldBeNull();
    }

    [Fact]
    public async Task Modules_that_need_sign_in_a_tenant_or_are_disabled_are_not_served()
    {
        var catalog = Catalog();
        await Install(catalog);
        var settings = catalog.Get("Module.Fixture").Settings;

        await catalog.UpdateSettingsAsync("Module.Fixture", settings with { RequiresAuth = true }, "admin", CancellationToken.None);
        catalog.ResolveContent(Assembly, "css/fixture.css").ShouldBeNull();

        await catalog.UpdateSettingsAsync("Module.Fixture", settings with { AvailableToTenants = ["acme"] }, "admin", CancellationToken.None);
        catalog.ResolveContent(Assembly, "css/fixture.css").ShouldBeNull();

        await catalog.UpdateSettingsAsync("Module.Fixture", settings, "admin", CancellationToken.None);
        await catalog.SetEnabledAsync("Module.Fixture", false, "admin", CancellationToken.None);
        catalog.ResolveContent(Assembly, "css/fixture.css").ShouldBeNull();

        catalog.ResolveContent("soft.square.net.Other", "css/fixture.css").ShouldBeNull();
    }

    [Fact]
    public async Task The_active_version_is_served_and_follows_an_upgrade_or_rollback()
    {
        var catalog = Catalog();
        await Install(catalog);
        var first = catalog.Get("Module.Fixture").ActiveVersion;
        var before = catalog.ResolveContent(Assembly, "css/fixture.css")!.Value;

        // A second version with other content (as an upload of a newer build), then made the active one.
        var folder = Path.Combine(_root, "files", "Module.Fixture");
        var records = Path.Combine(_root, "client-modules.json");
        var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(records))!;
        var copy = json[0]!["versions"]![0]!.DeepClone();
        copy["version"] = "9.0.0";
        copy["assets"]!.AsArray().Single(a => (string)a!["path"]! == "css/fixture.css")!["sha256"] = "feed";
        json[0]!["versions"]!.AsArray().Add(copy);
        File.WriteAllText(records, json.ToJsonString());
        CopyFolder(Path.Combine(folder, first), Path.Combine(folder, "9.0.0"));
        File.WriteAllText(Path.Combine(folder, "9.0.0", "assets", "css", "fixture.css"), ".v9 {}");

        var fresh = Catalog(); // another replica reading the shared folder
        fresh.ResolveContent(Assembly, "css/fixture.css")!.Value.Path.ShouldBe(before.Path);

        await fresh.ActivateVersionAsync("Module.Fixture", "9.0.0", "admin", CancellationToken.None);
        var after = catalog.ResolveContent(Assembly, "css/fixture.css")!.Value;
        File.ReadAllText(after.Path).ShouldBe(".v9 {}");
        after.Asset.Sha256.ShouldBe("feed");

        await fresh.ActivateVersionAsync("Module.Fixture", first, "admin", CancellationToken.None);
        catalog.ResolveContent(Assembly, "css/fixture.css")!.Value.Asset.Sha256.ShouldBe(before.Asset.Sha256);
    }

    [Fact]
    public async Task Served_anonymously_with_its_type_an_etag_and_revalidation()
    {
        var catalog = Catalog();
        await Install(catalog);
        var sha = catalog.ResolveContent(Assembly, "css/fixture.css")!.Value.Asset.Sha256;
        await using var app = await Host(catalog);
        var http = app.GetTestClient();

        var css = await http.GetAsync($"/api/client-modules/content/{Assembly}/css/fixture.css");
        css.StatusCode.ShouldBe(HttpStatusCode.OK);
        css.Content.Headers.ContentType!.MediaType.ShouldBe("text/css");
        css.Headers.ETag!.Tag.ShouldBe($"\"{sha}\"");
        css.Headers.CacheControl!.Public.ShouldBeTrue();
        css.Headers.CacheControl.NoCache.ShouldBeTrue();
        css.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);

        var js = await http.GetAsync($"/api/client-modules/content/{Assembly}/js/module.js");
        js.Content.Headers.ContentType!.MediaType.ShouldBe("text/javascript");

        var again = new HttpRequestMessage(HttpMethod.Get, $"/api/client-modules/content/{Assembly}/css/fixture.css");
        again.Headers.IfNoneMatch.Add(new EntityTagHeaderValue($"\"{sha}\""));
        (await http.SendAsync(again)).StatusCode.ShouldBe(HttpStatusCode.NotModified);

        var head = await http.SendAsync(new HttpRequestMessage(HttpMethod.Head, $"/api/client-modules/content/{Assembly}/css/fixture.css"));
        head.StatusCode.ShouldBe(HttpStatusCode.OK);

        (await http.GetAsync($"/api/client-modules/content/{Assembly}/css/missing.css")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await http.GetAsync($"/api/client-modules/content/{Assembly}/css/%2E%2E/%2E%2E/fixture.dll")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await http.GetAsync($"/api/client-modules/content/{Assembly}/css%5C..%5C..%5Cclient-modules.json")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await http.PostAsync($"/api/client-modules/content/{Assembly}/css/fixture.css", null)).StatusCode.ShouldBe(HttpStatusCode.MethodNotAllowed);
    }

    /// <summary>The module's endpoints in a bare app: routing and authorization, no tenant or sign-in.</summary>
    private static async Task<WebApplication> Host(ClientModuleCatalog catalog)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddRouting().AddAuthorization().AddAuthentication();
        builder.Services.AddSingleton(catalog);
        builder.Services.AddSingleton<LocalClientModuleChanges>();
        builder.Services.AddSingleton<ITenantContext>(_ => throw new InvalidOperationException("not used"));
        builder.Services.AddSingleton<IAccessScopes>(_ => throw new InvalidOperationException("not used"));
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<IPermissionCatalog>(_ => throw new InvalidOperationException("not used"));
        builder.Services.AddSingleton<ServerModulePermissions>();
        var app = builder.Build();
        app.UseRouting();
        app.UseAuthorization();
        new ClientModulesEndpoints().AddRoutes(app.MapGroup("/api/client-modules"));
        await app.StartAsync();
        return app;
    }

    private static void CopyFolder(string from, string to)
    {
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }

    private sealed class Environment(string root) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Production";
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
