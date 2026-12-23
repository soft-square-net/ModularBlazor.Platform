using System.Reflection;
using System.Text.Json.Nodes;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.Core.ClientModules;

namespace soft.square.net.ClientModules.Tests;

/// <summary>
/// A platform change to what the inspector reads reaches modules that are already installed: a version read by an
/// older inspector is read again from its stored files on start, and the admin's settings stay as they are.
/// </summary>
public sealed class ReinspectTests : IDisposable
{
    private static readonly string FixturePath = typeof(ReinspectTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(a => a.Key == "FixtureModule").Value!;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "client-module-reinspect-" + Guid.NewGuid().ToString("N")[..8]);

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private ClientModuleCatalog Catalog() => new(
        Options.Create(new ClientModulesOptions { Path = _root }),
        new Environment(_root),
        NullLogger<ClientModuleCatalog>.Instance);

    private static async Task InstallFixture(ClientModuleCatalog catalog)
    {
        var upload = await catalog.UploadAsync("fixture.dll", new MemoryStream(File.ReadAllBytes(FixturePath)), "test", CancellationToken.None);
        await catalog.InstallAsync(upload.Token, new InstallClientModule(new ClientModuleSettings
        {
            Name = "Named by the admin", RequiresAuth = false, RoutePrefixes = ["fixture"]
        }, Replace: true), "test", CancellationToken.None);
    }

    /// <summary>Makes the stored record look as if an older inspector had read it: no layouts, no platform version, version 0.</summary>
    private void MakeStale()
    {
        var path = Path.Combine(_root, "client-modules.json");
        var records = JsonNode.Parse(File.ReadAllText(path))!.AsArray();
        foreach (var version in records.SelectMany(r => r!["versions"]!.AsArray()))
        {
            version!["layouts"] = new JsonArray();
            version["layoutDetails"] = new JsonArray();
            version["inspectorVersion"] = 0;
        }
        File.WriteAllText(path, records.ToJsonString());
    }

    [Fact]
    public async Task A_version_read_by_an_older_inspector_is_read_again_and_the_admins_settings_stay()
    {
        await InstallFixture(Catalog());
        var before = Catalog().List().Single().Active!;
        before.InspectorVersion.ShouldBe(ClientModuleInspector.CurrentVersion);
        before.Layouts.ShouldNotBeEmpty();

        MakeStale();
        var stale = Catalog();
        stale.List().Single().Active!.Layouts.ShouldBeEmpty();

        (await stale.ReinspectStaleVersionsAsync(CancellationToken.None)).ShouldBe(1);

        var after = Catalog().List().Single();
        after.Active!.Layouts.ShouldBe(before.Layouts);
        after.Active.InspectorVersion.ShouldBe(ClientModuleInspector.CurrentVersion);
        after.Settings.Name.ShouldBe("Named by the admin");
        after.Settings.RoutePrefixes.ShouldBe(["fixture"]);
    }

    /// <summary>Stored record as an older platform kept it: a baseline of what the code declared, and the admin's name.</summary>
    private void SetNames(string? baseline, string current)
    {
        var path = Path.Combine(_root, "client-modules.json");
        var records = JsonNode.Parse(File.ReadAllText(path))!.AsArray();
        foreach (var record in records)
        {
            record!["settings"]!["name"] = current;
            var detected = JsonNode.Parse(record["settings"]!.ToJsonString())!;
            detected["name"] = baseline;
            record["detectedSettings"] = detected;
        }
        File.WriteAllText(path, records.ToJsonString());
        MakeStale();
    }

    [Fact]
    public async Task A_setting_the_admin_did_not_edit_follows_the_code_when_the_module_is_read_again()
    {
        await InstallFixture(Catalog());
        SetNames(baseline: "Old name", current: "Old name"); // never edited

        await Catalog().ReinspectStaleVersionsAsync(CancellationToken.None);

        Catalog().List().Single().Settings.Name.ShouldNotBe("Old name");
        Catalog().List().Single().DetectedSettings.ShouldNotBeNull();
    }

    [Fact]
    public async Task A_setting_the_admin_edited_stays_when_the_module_is_read_again()
    {
        await InstallFixture(Catalog());
        SetNames(baseline: "Old name", current: "Admin's name");

        await Catalog().ReinspectStaleVersionsAsync(CancellationToken.None);

        Catalog().List().Single().Settings.Name.ShouldBe("Admin's name");
    }

    [Fact]
    public async Task Reading_again_is_done_once_and_a_current_version_is_left_alone()
    {
        await InstallFixture(Catalog());
        (await Catalog().ReinspectStaleVersionsAsync(CancellationToken.None)).ShouldBe(0);

        MakeStale();
        (await Catalog().ReinspectStaleVersionsAsync(CancellationToken.None)).ShouldBe(1);
        (await Catalog().ReinspectStaleVersionsAsync(CancellationToken.None)).ShouldBe(0);
    }

    [Fact]
    public async Task A_version_whose_stored_files_are_gone_is_skipped_without_failing()
    {
        await InstallFixture(Catalog());
        MakeStale();
        Directory.Delete(Path.Combine(_root, "files"), recursive: true);

        (await Catalog().ReinspectStaleVersionsAsync(CancellationToken.None)).ShouldBe(0);
        Catalog().List().Single().Active!.Layouts.ShouldBeEmpty();
    }

    private sealed class Environment(string root) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Production";
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
