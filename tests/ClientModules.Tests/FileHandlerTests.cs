using System.Reflection;
using System.Text.Json;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.Files;
using soft.square.net.ModularBlazor.Abstractions.Shell;
using soft.square.net.Share.All;
using soft.square.net.WebApi.Modules.Core.ClientModules;

namespace soft.square.net.ClientModules.Tests;

/// <summary>
/// The "open with" registry: [assembly: FileHandler] read from a compiled module, filtered in the manifest by permission,
/// matched by MIME type and extension, ordered, and opened through IModuleDialogs as a window.
/// </summary>
public sealed class FileHandlerTests
{
    private static readonly Lazy<InspectedPackage> Package = new(() =>
    {
        var path = typeof(FileHandlerTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(a => a.Key == "FixtureModule").Value!;
        return ClientModuleInspector.Inspect(Path.GetFileName(path), File.ReadAllBytes(path));
    });

    private static InspectedPackage Fixture => Package.Value;

    [Fact]
    public void The_inspector_reads_file_handlers_and_checks_them()
    {
        Fixture.FileHandlers.Select(h => h.Id).ShouldBe(["Module.Fixture:edit-image", "Module.Fixture:view-any", "Module.Fixture:any-type"], ignoreOrder: true);

        var edit = Fixture.FileHandlers.Single(h => h.Id == "Module.Fixture:edit-image");
        edit.Title.ShouldBe("Edit image");
        edit.Dialog.ShouldBe("Module.Fixture/pick-file");
        edit.Verb.ShouldBe("edit"); // lower-cased
        edit.MimeTypes.ShouldBe(["image/png", "image/*"]);
        edit.Extensions.ShouldBe([".png", ".jpg"]); // the dot added
        edit.Permissions.ShouldBe(["fixture.files.write"]);
        edit.Icon.ShouldBe("image");
        edit.Priority.ShouldBe(1000); // clamped
        edit.Multiple.ShouldBeFalse();

        var view = Fixture.FileHandlers.Single(h => h.Id == "Module.Fixture:view-any");
        view.Verb.ShouldBe("view");
        view.Extensions.ShouldBeNull();
        view.Permissions.ShouldBeNull();
        view.Multiple.ShouldBeTrue();

        Fixture.Warnings.ShouldContain(w => w.StartsWith("FileHandler 'edit-image'") && w.Contains("'not a mime'"));
        Fixture.Warnings.ShouldContain(w => w.StartsWith("FileHandler 'edit-image'") && w.Contains("'*/png'"));
        Fixture.Warnings.ShouldContain(w => w.StartsWith("FileHandler 'edit-image'") && w.Contains("'.a b'"));
        Fixture.Warnings.ShouldContain(w => w.StartsWith("FileHandler 'foreign'") && w.Contains("not one of the module's dialogs"));
        Fixture.Warnings.ShouldContain(w => w.StartsWith("FileHandler 'no-types'") && w.Contains("no MIME type"));
        Fixture.Warnings.ShouldContain(w => w.StartsWith("FileHandler 'bad-verb'") && w.Contains("'print'"));
    }

    [Theory]
    [InlineData("image/png", "photo.png")]
    [InlineData("application/pdf", "report.pdf")]
    [InlineData("application/zip", "archive.zip")]
    [InlineData("model/gltf-binary", "chair.glb")]
    [InlineData("application/octet-stream", "no-extension")] // Storage's type for a file it was told none
    public void A_handler_for_any_type_is_kept_and_takes_every_typed_file(string mime, string name)
    {
        var declared = Fixture.FileHandlers.Single(h => h.Id == "Module.Fixture:any-type");
        declared.MimeTypes.ShouldBe(["*/*"]);
        Fixture.Warnings.ShouldNotContain(w => w.StartsWith("FileHandler 'any-type'"));

        // As the client reads it from the manifest.
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var handler = JsonSerializer.Deserialize<FileHandlerInfo>(JsonSerializer.Serialize(declared, web), web)!;
        handler.Matches(mime, name).ShouldBeTrue();
    }

    [Fact]
    public void The_manifest_leaves_out_handlers_the_caller_has_no_permission_for()
    {
        var module = new ClientModuleDescriptor("m", "m", "1.0.0", "dll", "api/client-modules/files/m", "00", [], [], ClientModuleLoadStrategy.Lazy,
            false, false, false, null, [], [], null, [], [], [], [], [], [])
        {
            FileHandlers =
            [
                new ClientModuleFileHandler("m:open", "Open", "m/view", "view", ["image/*"]),
                new ClientModuleFileHandler("m:edit", "Edit", "m/edit", "edit", ["image/*"], Permissions: ["m.write"]),
            ]
        };

        ClientModuleCatalog.FilterByPermissions([module], new HashSet<string>())[0].FileHandlers.Select(h => h.Id).ShouldBe(["m:open"]);
        ClientModuleCatalog.FilterByPermissions([module], new HashSet<string> { "m.write" })[0].ShouldBeSameAs(module);
    }

    [Theory]
    [InlineData("image/png", "x.bin", true)]
    [InlineData("IMAGE/PNG; charset=binary", null, true)]
    [InlineData("image/jpeg", null, true)]        // image/*
    [InlineData("imagex/png", null, false)]
    [InlineData("application/octet-stream", "Photo.Final.JPG", true)] // the extension decides
    [InlineData(null, "notes.txt", false)]
    [InlineData(null, "folder/archive", false)]
    [InlineData(null, ".png", false)]              // a dot file has no extension
    public void A_handler_matches_by_mime_type_or_extension(string? mime, string? name, bool matches)
    {
        var handler = new FileHandlerInfo("m:h", "H", "m/h", FileVerbs.Edit, ["image/png", "image/*"], [".jpg"]);
        handler.Matches(mime, name).ShouldBe(matches);
    }

    [Fact]
    public void Handlers_are_ordered_by_priority_then_verb_then_module_and_filtered_by_permission_and_verb()
    {
        FileHandlerInfo H(string id, string verb, int priority = 0, params string[] permissions) =>
            new(id, id, id.Replace(':', '/'), verb, ["image/*"], Permissions: permissions.Length == 0 ? null : permissions, Priority: priority);
        var handlers = new[]
        {
            H("b:describe", FileVerbs.Describe), H("a:edit", FileVerbs.Edit), H("z:view", FileVerbs.View), H("a:view", FileVerbs.View),
            H("c:special", FileVerbs.Edit, priority: 10), H("d:secret", FileVerbs.View, 0, "d.read"),
            new FileHandlerInfo("e:text", "Text", "e/text", FileVerbs.View, ["text/plain"]),
        };

        FileHandlerInfo.For(handlers, "image/png", "a.png", allowed: _ => false).Select(h => h.Id)
            .ShouldBe(["c:special", "a:view", "z:view", "a:edit", "b:describe"]);
        FileHandlerInfo.For(handlers, "image/png", "a.png", FileVerbs.View, allowed: p => p.Contains("d.read")).Select(h => h.Id)
            .ShouldBe(["a:view", "d:secret", "z:view"]);
    }

    [Fact]
    public async Task The_registry_opens_a_handler_as_a_window_with_the_file()
    {
        var dialogs = new RecordingDialogs();
        var permissions = new Permissions(loaded: true, "storage.write");
        var handlers = new List<FileHandlerInfo>
        {
            new("Module.Storage:view", "View", "Module.Storage/viewer", FileVerbs.View, ["image/*"]),
            new("Module.Storage:edit", "Edit image", "Module.Storage/image-editor", FileVerbs.Edit, ["image/*"], Permissions: ["storage.write"]),
            new("Module.Media:describe", "Describe", "Module.Media/describe", FileVerbs.Describe, ["image/*"], Permissions: ["media.write"]),
        };
        var registry = new FileHandlerRegistry(() => handlers, dialogs, permissions);
        var file = new FileRef("42", "photo.png", "image/png", 1024, "3");

        registry.For(file).Select(h => h.Id).ShouldBe(["Module.Storage:view", "Module.Storage:edit"]);
        registry.Default(file)!.Id.ShouldBe("Module.Storage:view");
        registry.Default(file, FileVerbs.Describe).ShouldBeNull();

        await registry.OpenAsync(registry.For(file, FileVerbs.Edit).Single(), file);
        var (id, parameters, options) = dialogs.Shown.Single();
        id.ShouldBe("Module.Storage/image-editor");
        options!.Window.ShouldNotBeNull();
        options.Window.StayOpenOnNavigation.ShouldBeTrue();
        var json = DialogResult.ToJson(parameters)!.Value;
        json.GetProperty("verb").GetString().ShouldBe("edit");
        json.GetProperty("file").GetProperty("id").GetString().ShouldBe("42");
        json.GetProperty("file").GetProperty("version").GetString().ShouldBe("3");
        json.GetProperty("file").GetProperty("source").GetString().ShouldBe("storage");

        await registry.OpenAsync(handlers[0], file, new DialogOptions { Window = WindowOptions.Modal });
        dialogs.Shown[1].Options!.Window!.IsModal.ShouldBeTrue(); // the caller's choice wins
    }

    [Fact]
    public void All_lists_every_handler_the_user_may_use_whatever_the_file()
    {
        var handlers = new List<FileHandlerInfo>
        {
            new("Module.Media:describe", "Describe", "Module.Media/describe", FileVerbs.Describe, ["image/*"], Permissions: ["media.access"]),
            new("Module.Storage:edit", "Edit image", "Module.Storage/image-editor", FileVerbs.Edit, ["image/png"]),
            new("Module.Storage:office", "Edit", "Module.Storage/office", FileVerbs.Edit, Extensions: [".docx"], Priority: 5),
            new("Module.Secret:view", "View", "Module.Secret/view", FileVerbs.View, ["*/*"], Permissions: ["secret.read"]),
        };
        IFileHandlers registry = new FileHandlerRegistry(() => handlers, new RecordingDialogs(), new Permissions(loaded: true, "media.access"));

        registry.All().Select(h => h.Id).ShouldBe(["Module.Storage:office", "Module.Storage:edit", "Module.Media:describe"]);
        registry.All(FileVerbs.Edit).Select(h => h.Id).ShouldBe(["Module.Storage:office", "Module.Storage:edit"]);
        new FileHandlerRegistry(() => handlers, new RecordingDialogs(), new Permissions(loaded: false)).All().Select(h => h.Id)
            .ShouldBe(["Module.Storage:office", "Module.Storage:edit"]); // permissions not loaded yet: only the free ones
    }

    [Fact]
    public async Task A_multiple_handler_opens_several_files_at_once_and_a_single_one_refuses_them()
    {
        var dialogs = new RecordingDialogs();
        var describe = new FileHandlerInfo("Module.Media:describe", "Describe", "Module.Media/describe", FileVerbs.Describe, ["image/*"], Multiple: true);
        var edit = new FileHandlerInfo("Module.Storage:edit", "Edit image", "Module.Storage/image-editor", FileVerbs.Edit, ["image/*"]);
        var pdfOnly = new FileHandlerInfo("Module.Pdf:describe", "Describe PDF", "Module.Pdf/describe", FileVerbs.Describe, ["application/pdf"], Multiple: true);
        IFileHandlers registry = new FileHandlerRegistry(() => [describe, edit, pdfOnly], dialogs);
        FileRef[] files = [new("1", "a.png", "image/png"), new("2", "b.jpg", "image/jpeg")];

        registry.For(files).Select(h => h.Id).ShouldBe(["Module.Media:describe"]);
        registry.For([files[0]]).Select(h => h.Id).ShouldBe(["Module.Storage:edit", "Module.Media:describe"]);
        registry.For([]).ShouldBeEmpty();

        await registry.OpenAsync(describe, files);
        var json = DialogResult.ToJson(dialogs.Shown.Single().Parameters)!.Value;
        json.GetProperty("file").GetProperty("id").GetString().ShouldBe("1");
        json.GetProperty("files").EnumerateArray().Select(f => f.GetProperty("id").GetString()).ShouldBe(["1", "2"]);
        var read = json.Deserialize<FileHandlerParameters>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        read.All.Select(f => f.Id).ShouldBe(["1", "2"]);
        new FileHandlerParameters(files[0], FileVerbs.Edit).All.ShouldBe([files[0]]);

        await Should.ThrowAsync<ArgumentException>(() => registry.OpenAsync(edit, files));
        await registry.OpenAsync(edit, [files[0]]); // one file: as before, no "files"
        DialogResult.ToJson(dialogs.Shown[1].Parameters)!.Value.GetProperty("files").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public void Before_the_permissions_are_loaded_handlers_that_need_one_are_not_offered()
    {
        var registry = new FileHandlerRegistry(
            () => [new FileHandlerInfo("m:edit", "Edit", "m/edit", FileVerbs.Edit, ["image/*"], Permissions: ["m.write"])],
            new RecordingDialogs(), new Permissions(loaded: false, "m.write"));
        registry.For(new FileRef("1", "a.png", "image/png")).ShouldBeEmpty();
    }

    [Fact]
    public void A_catalog_handler_round_trips_as_the_client_reads_it()
    {
        var server = new ClientModuleFileHandler("m:edit", "Edit", "m/edit", "edit", ["image/*"], [".png"], ["m.write"], "image", 7,
            new Dictionary<string, string> { ["ar"] = "تحرير" }, Multiple: true);
        var json = JsonSerializer.Serialize(server, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var client = JsonSerializer.Deserialize<FileHandlerInfo>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        client.Id.ShouldBe("m:edit");
        client.ModuleId.ShouldBe("m");
        client.Dialog.ShouldBe("m/edit");
        client.Priority.ShouldBe(7);
        client.Multiple.ShouldBeTrue();
        client.TitleIn(new System.Globalization.CultureInfo("ar-EG")).ShouldBe("تحرير");
        client.Matches(null, "x.PNG").ShouldBeTrue();
    }

    private sealed class RecordingDialogs : IModuleDialogs
    {
        public List<(string Id, object? Parameters, DialogOptions? Options)> Shown { get; } = [];

        public Task<DialogResult> ShowAsync(string dialogId, object? parameters = null, DialogOptions? options = null, CancellationToken cancellationToken = default)
        {
            Shown.Add((dialogId, parameters, options));
            return Task.FromResult(DialogResult.Ok(new FileHandlerResult(true, "4")));
        }

        public bool IsAvailable(string dialogId) => true;
    }

    private sealed class Permissions(bool loaded, params string[] held) : IUserPermissions
    {
        public bool IsLoaded => loaded;
        public bool Has(string permission) => held.Contains(permission);
        public bool HasAny(IEnumerable<string> permissions) => permissions.Any(Has);
        public event Action? Changed { add { } remove { } }
    }
}
