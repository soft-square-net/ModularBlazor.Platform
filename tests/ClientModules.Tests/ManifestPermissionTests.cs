using System.Reflection;
using System.Security.Claims;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Providers;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Modules.Core.ClientModules;

namespace soft.square.net.ClientModules.Tests;

/// <summary>The manifest hides menu entries and shell contributions the caller has none of the permissions for.</summary>
public sealed class ManifestPermissionTests
{
    private static ClientModuleDescriptor Module(string id, ClientModuleMenuItem[] menu, ClientModuleContribution[]? contributions = null) =>
        new(id, id, "1.0.0", "dll", $"api/client-modules/files/{id}", "00", [], [], ClientModuleLoadStrategy.Lazy, false, false, false,
            null, [], [], null, [], [], [], [], menu, contributions ?? []);

    /// <summary>A module that needs sign-in, as modules usually do.</summary>
    private static ClientModuleDescriptor SignedIn(string id, params ClientModuleMenuItem[] menu) =>
        Module(id, menu) with { RequiresAuth = true };

    // No permissions: left out, as the inspector reads an attribute that doesn't name any.
    private static ClientModuleMenuItem Link(string id, string? parent = null, params string[] permissions) =>
        new(id, "link", "main", id, Href: id, Parent: parent, Permissions: permissions.Length > 0 ? permissions : null);

    private static ClientModuleMenuItem Group(string id, string? parent = null, params string[] permissions) =>
        new(id, "group", "main", id, Parent: parent, Permissions: permissions.Length > 0 ? permissions : null);

    private static ClientModuleContribution Dock(string id, params string[] permissions) =>
        new(id, "dock", id, "Fixture.Dock", Permissions: permissions);

    private static ModulePermissionSet Server(string id, params string[] permissions) =>
        new(id, id, permissions.Select(p => new PermissionDefinition(p)).ToList());

    private static IReadOnlyList<string> MenuIds(IEnumerable<ClientModuleDescriptor> modules) =>
        modules.SelectMany(m => m.Menu).Select(i => i.Id).ToList();

    /// <summary>The menu of a user who administers nothing and holds <paramref name="permissions"/>.</summary>
    private static IReadOnlyList<string> Seen(List<ClientModuleDescriptor> modules, ModulePermissionSet[] servers, params string[] permissions) =>
        MenuIds(ClientModuleCatalog.FilterByPermissions(modules, permissions.ToHashSet(), servers, ordinaryUser: true));

    [Fact]
    public void Entries_without_permissions_are_for_everyone()
    {
        var modules = new List<ClientModuleDescriptor> { Module("posts", [Link("posts.all"), Group("posts")]) };

        var filtered = ClientModuleCatalog.FilterByPermissions(modules, new HashSet<string>());

        filtered[0].ShouldBeSameAs(modules[0]);
    }

    [Fact]
    public void An_entry_needs_one_of_its_permissions()
    {
        var modules = new List<ClientModuleDescriptor>
        {
            Module("posts", [Link("posts.all"), Link("posts.new", null, "posts.write", "posts.admin"), Link("posts.trash", null, "posts.admin")])
        };

        MenuIds(ClientModuleCatalog.FilterByPermissions(modules, new HashSet<string> { "posts.write" }))
            .ShouldBe(["posts.all", "posts.new"]);
        MenuIds(ClientModuleCatalog.FilterByPermissions(modules, new HashSet<string> { "posts.admin" }))
            .ShouldBe(["posts.all", "posts.new", "posts.trash"]);
    }

    [Fact]
    public void A_module_whose_entries_name_permissions_the_caller_holds_none_of_leaves_the_menu_altogether()
    {
        var modules = new List<ClientModuleDescriptor>
        {
            Module("posts", [Link("posts.all"), Link("posts.new", null, "posts.write"), Link("posts.trash", null, "posts.admin")])
                with { Nav = [new ClientModuleNavItem("Posts", "posts")] },
            Module("help", [Link("help.home")])
        };

        var none = ClientModuleCatalog.FilterByPermissions(modules, new HashSet<string>());

        MenuIds(none).ShouldBe(["help.home"]);   // a module that names no permissions is for everyone
        none[0].Nav.ShouldBeEmpty();             // its old single entry would take the menu's place
        none[1].ShouldBeSameAs(modules[1]);
    }

    [Fact]
    public void A_hidden_group_hides_its_children_in_every_module_and_their_children()
    {
        var modules = new List<ClientModuleDescriptor>
        {
            Module("admin", [Group("admin", null, "platform.modules.manage"), Group("admin.content", "admin"), Link("admin.content.tags", "admin.content")]),
            Module("tenants", [Link("tenants.list", "admin"), Link("tenants.public")])
        };

        var filtered = ClientModuleCatalog.FilterByPermissions(modules, new HashSet<string>());

        MenuIds(filtered).ShouldBe(["tenants.public"]);
        MenuIds(ClientModuleCatalog.FilterByPermissions(modules, new HashSet<string> { "platform.modules.manage" }))
            .Count.ShouldBe(5);
    }

    [Fact]
    public void Contributions_need_one_of_their_permissions()
    {
        var modules = new List<ClientModuleDescriptor>
        {
            Module("chat", [], [Dock("chat.dock"), Dock("chat.moderation", "chat.moderate")])
        };

        ClientModuleCatalog.FilterByPermissions(modules, new HashSet<string>())[0].Contributions.Select(c => c.Id)
            .ShouldBe(["chat.dock"]);
        ClientModuleCatalog.FilterByPermissions(modules, new HashSet<string> { "chat.moderate" })[0].Contributions.Count
            .ShouldBe(2);
    }

    [Fact]
    public void Studio_dock_panels_need_one_of_their_permissions_and_keep_their_studio()
    {
        var status = new ClientModuleContribution("elsa:status", "dock-panel", "Workflow", "Elsa.Status", Permissions: ["elsa.read"])
            { ForStudio = "contentdesigner", Area = "right" };
        var modules = new List<ClientModuleDescriptor>
        {
            Module("elsa", [], [status, Dock("elsa.dock")]) with { Dialogs = [new("elsa/pick", null, ["picker:workflow"])] }
        };

        var anonymous = ClientModuleCatalog.FilterByPermissions(modules, new HashSet<string>())[0];
        anonymous.Contributions.Select(c => c.Id).ShouldBe(["elsa.dock"]);
        anonymous.Dialogs.ShouldHaveSingleItem().Id.ShouldBe("elsa/pick"); // `with` keeps the dialog list

        var granted = ClientModuleCatalog.FilterByPermissions(modules, new HashSet<string> { "elsa.read" })[0];
        granted.Contributions.Single(c => c.Id == "elsa:status").ForStudio.ShouldBe("contentdesigner");
    }

    [Fact]
    public void Studio_blocks_stay_for_users_without_their_permission_so_the_toolbox_can_show_them_disabled()
    {
        var ad = new ClientModuleContribution("ads:ad-slot", "studio-block", "Ad slot", "Ads.AdSlotEditor", Permissions: ["ads.place"])
            { ForStudio = "contentdesigner" };
        var modules = new List<ClientModuleDescriptor> { Module("ads", [], [ad, Dock("ads.dock", "ads.place")]) };

        var anonymous = ClientModuleCatalog.FilterByPermissions(modules, new HashSet<string>())[0];
        anonymous.Contributions.Select(c => c.Id).ShouldBe(["ads:ad-slot"]); // the dock is still left out
        anonymous.Contributions.Single().Permissions.ShouldBe(["ads.place"]);
    }

    [Fact]
    public void A_user_with_none_of_a_server_modules_permissions_sees_nothing_of_it_in_the_menu()
    {
        var modules = new List<ClientModuleDescriptor>
        {
            SignedIn("Module.Content", Group("content"), Link("content.list", "content"), Link("content.new", "content"))
                with { Nav = [new ClientModuleNavItem("Content", "content")] },
            SignedIn("Module.Help", Link("help.home"))   // no server module: for everyone
        };
        var servers = new[] { Server("content", "content.read", "content.write") };

        var none = ClientModuleCatalog.FilterByPermissions(modules, new HashSet<string>(), servers, ordinaryUser: true);

        MenuIds(none).ShouldBe(["help.home"]);
        none[0].Nav.ShouldBeEmpty();
        Seen(modules, servers, "content.write").Count.ShouldBe(4);
    }

    [Fact]
    public void Any_permission_of_the_server_module_shows_the_entries_that_name_none()
    {
        var modules = new List<ClientModuleDescriptor>
        {
            SignedIn("Module.Storage", Link("storage.files"), Link("storage.restores", null, "storage.restores.manage"))
        };
        var servers = new[] { Server("storage", "storage.access", "storage.restores.manage") };

        Seen(modules, servers, "storage.access").ShouldBe(["storage.files"]); // although the menu names another one
        Seen(modules, servers).ShouldBeEmpty();
        // An administrator with the same permission sees the same.
        MenuIds(ClientModuleCatalog.FilterByPermissions(modules, new HashSet<string> { "storage.access" }, servers))
            .ShouldBe(["storage.files"]);
    }

    [Fact]
    public void Entries_declared_for_everyone_stay_with_their_groups()
    {
        var modules = new List<ClientModuleDescriptor>
        {
            SignedIn("Module.Shifts", Group("shifts"), Link("shifts.mine", "shifts") with { Permissions = [] },
                Link("shifts.rota", "shifts"))
        };
        var servers = new[] { Server("shifts", "shifts.view", "shifts.manage") };

        Seen(modules, servers).ShouldBe(["shifts", "shifts.mine"]);
        Seen(modules, servers, "shifts.view").Count.ShouldBe(3);
    }

    [Fact]
    public void Server_permissions_alone_hide_nothing_from_admins_or_from_a_public_module()
    {
        var modules = new List<ClientModuleDescriptor>
        {
            SignedIn("Module.Content", Link("content.list")),
            Module("Module.Blog", [Link("blog.home")]),       // public
            SignedIn("Module.Site", Link("site.home"))        // its server module declares none
        };
        var servers = new[] { Server("content", "content.read"), Server("blog", "blog.write"), Server("site") };

        Seen(modules, servers).ShouldBe(["blog.home", "site.home"]);
        ClientModuleCatalog.FilterByPermissions(modules, new HashSet<string>(), servers).ShouldBe(modules);
    }

    [Theory]
    [InlineData("Module.Content", "content", true)]
    [InlineData("Module.ContentDesigner", "contentdesigner", true)]
    [InlineData("Module.ContentDesigner", "content", false)]
    [InlineData("WebApi.Modules.Audience.Admin", "audience", true)]
    [InlineData("ModularBlazor.Modules.Ads.Server.Admin", "ads", true)]
    [InlineData("Module.NewsRoom", "news-room", true)]
    public void A_client_module_goes_with_the_server_module_its_name_holds(string client, string server, bool expected) =>
        ClientModuleCatalog.Serves(client, server).ShouldBe(expected);

    [Theory]
    [InlineData(false, null, null, false)]                       // anonymous
    [InlineData(true, null, null, true)]
    [InlineData(true, PlatformRoles.Admin, null, false)]         // platform admin
    [InlineData(true, null, "access.grants.manage", false)]      // tenant admin
    public void Only_signed_in_users_who_administer_nothing_are_held_to_server_permissions(
        bool signedIn, string? role, string? permission, bool ordinary)
    {
        var claims = role is null ? Array.Empty<Claim>() : [new Claim(PlatformClaims.Role, role)];
        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, signedIn ? "test" : null));

        ClientModuleCatalog.IsOrdinaryUser(user, permission is null ? new HashSet<string>() : [permission]).ShouldBe(ordinary);
    }

    [Fact]
    public async Task An_installed_module_keeps_its_entries_for_everyone_for_a_user_with_no_rights_in_it()
    {
        var fixture = typeof(ManifestPermissionTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(a => a.Key == "FixtureModule").Value!;
        var root = Path.Combine(Path.GetTempPath(), "client-module-manifest-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            var catalog = new ClientModuleCatalog(Options.Create(new ClientModulesOptions { Path = root }), new Environment(root),
                NullLogger<ClientModuleCatalog>.Instance);
            var upload = await catalog.UploadAsync("fixture.dll", new MemoryStream(File.ReadAllBytes(fixture)), "test", CancellationToken.None);
            await catalog.InstallAsync(upload.Token, new InstallClientModule(new ClientModuleSettings
            {
                RequiresAuth = true, RoutePrefixes = ["fixture"]
            }, Replace: true), "test", CancellationToken.None);

            var user = new ClaimsPrincipal(new ClaimsIdentity([], "test"));
            var servers = new[] { Server("fixture", "fixture.posts.read", "fixture.write") };
            IReadOnlyList<string> Menu(params string[] permissions) =>
                MenuIds(catalog.Manifest(user, null, permissions.ToHashSet(), servers).Modules);

            Menu().ShouldBe(["Module.Fixture:everyone"]);
            Menu("fixture.write").ShouldBe(["Module.Fixture:open", "Module.Fixture:everyone"], ignoreOrder: true);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task The_server_modules_permissions_are_read_at_most_every_half_minute_and_kept_when_a_read_fails()
    {
        var catalog = new FakeCatalog(Server("platform", "platform.tenants.manage"), Server("content", "content.read"));
        var clock = new Clock();
        var list = new ServerModulePermissions(catalog, clock, NullLogger<ServerModulePermissions>.Instance);

        (await list.ListAsync(CancellationToken.None)).Select(s => s.ModuleId).ShouldBe(["content"]);
        await list.ListAsync(CancellationToken.None);
        catalog.Reads.ShouldBe(1);

        clock.Now += TimeSpan.FromSeconds(31);
        catalog.Fails = true;
        (await list.ListAsync(CancellationToken.None)).Select(s => s.ModuleId).ShouldBe(["content"]);
        catalog.Reads.ShouldBe(2);
    }

    [Fact]
    public void A_module_whose_own_data_gives_the_user_rights_keeps_its_menu()
    {
        var modules = new List<ClientModuleDescriptor>
        {
            SignedIn("Module.Organization", Group("organization"), Link("orgs", "organization"),
                Link("seeds", "organization", "org.seeds.manage")),
            SignedIn("Module.Content", Link("content.list"))
        };
        var servers = new[] { Server("organization", "org.read", "org.seeds.manage"), Server("content", "content.read") };

        var customerAdmin = ClientModuleCatalog.FilterByPermissions(modules, new HashSet<string>(), servers, ordinaryUser: true,
            ownRights: new HashSet<string> { "organization" });

        MenuIds(customerAdmin).ShouldBe(["organization", "orgs"]); // an entry that names a permission still needs it
        Seen(modules, servers).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_module_is_asked_only_about_a_user_who_would_lose_its_menu_and_no_answer_counts_as_rights()
    {
        var servers = new[] { Server("organization", "org.read"), Server("shifts", "shifts.view"), Server("storage", "storage.access") };
        var checks = new FakeChecks(
            new ProviderAnswer<ModuleAccessResult>("organization", "organization") { Result = new(false) },
            new ProviderAnswer<ModuleAccessResult>("shifts", "shifts") { Problem = "It did not answer within 5 seconds." },
            new ProviderAnswer<ModuleAccessResult>("storage", "storage") { Result = new(true) });
        var user = new ClaimsPrincipal(new ClaimsIdentity([], "test"));
        Task<IReadOnlySet<string>> Ask(ClaimsPrincipal who, params string[] permissions) =>
            ClientModulesEndpoints.OwnRightsAsync(who, permissions.ToHashSet(), servers, checks, CancellationToken.None);

        (await Ask(user, "storage.access")).ShouldBe(["shifts"]); // organization said no
        checks.Asked.ShouldBe(["organization", "shifts"]);        // the caller holds one of storage's permissions

        checks.Asked.Clear();
        (await Ask(user, PlatformPermissions.GrantsManage)).ShouldBeEmpty(); // a tenant admin
        (await Ask(new ClaimsPrincipal(new ClaimsIdentity()))).ShouldBeEmpty(); // nobody signed in
        checks.Asked.ShouldBeEmpty();
    }

    private sealed class FakeChecks(params ProviderAnswer<ModuleAccessResult>[] answers) : IModuleAccessChecks
    {
        public List<string> Asked { get; } = [];

        public Task<IReadOnlyList<ProviderAnswer<ModuleAccessResult>>> AskAsync(IReadOnlyCollection<string> moduleIds, CancellationToken ct = default)
        {
            Asked.AddRange(moduleIds);
            return Task.FromResult<IReadOnlyList<ProviderAnswer<ModuleAccessResult>>>([.. answers.Where(a => moduleIds.Contains(a.Module))]);
        }
    }

    private sealed class FakeCatalog(params ModulePermissionSet[] sets) : IPermissionCatalog
    {
        public int Reads { get; private set; }
        public bool Fails { get; set; }

        public Task<IReadOnlyList<ModulePermissionSet>> ListAsync(CancellationToken ct = default)
        {
            Reads++;
            return Fails ? throw new IOException("the module store is locked") : Task.FromResult<IReadOnlyList<ModulePermissionSet>>(sets);
        }
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Environment(string root) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Production";
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
