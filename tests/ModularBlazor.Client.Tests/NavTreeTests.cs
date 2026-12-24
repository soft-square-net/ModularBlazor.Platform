using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.Layouts.Default.Shell;
using soft.square.net.ModularBlazor.Abstractions.Menus;
using soft.square.net.Share.All;

namespace soft.square.net.ModularBlazor.Client.Tests;

/// <summary>The Default layout's drawer menu, expanded and as the collapsed (mini) rail.</summary>
public sealed class NavTreeTests : BunitContext
{
    private static readonly MenuNode Group = new(
        new MenuItem("M:admin", MenuItemKinds.Group, MenuZones.Main, "Administration", Href: "admin", Icon: "shield"),
        [new MenuNode(new MenuItem("M:members", MenuItemKinds.Link, MenuZones.Main, "Members", "admin/members", "M:admin"), [])]);

    private static readonly MenuNode NoIcon =
        new(new MenuItem("M:readers", MenuItemKinds.Link, MenuZones.Main, "Readers", "readers"), []);

    private static readonly MenuNode Contents =
        new(new MenuItem("C:contents", MenuItemKinds.Link, MenuZones.Main, "Contents", "contents"), []);

    private static readonly MenuNode Desk =
        new(new MenuItem("C:desk", MenuItemKinds.Link, MenuZones.Main, "My desk", "contents/desk"), []);

    public NavTreeTests()
    {
        Services.AddSingleton<IMenuService>(new Menus([Group, NoIcon, Contents, Desk]));
        Services.AddSingleton<IMenuBadges>(new NoBadges());
    }

    private IRenderedComponent<NavTree> RenderTree(bool mini, string? flyout = null) =>
        Render<NavTree>(p => p
            .Add(x => x.Zone, MenuZones.Main)
            .Add(x => x.OpenGroups, new HashSet<string>())
            .Add(x => x.Mini, mini)
            .Add(x => x.Flyout, flyout));

    [Fact]
    public void Expanded_a_group_with_its_own_page_has_a_link_and_a_chevron()
    {
        var tree = RenderTree(mini: false);

        tree.FindAll(".shell-nav-chevron").Count.ShouldBe(1);
        tree.Find(".shell-nav-row > a.shell-nav-link").GetAttribute("href").ShouldBe("admin");
    }

    [Fact]
    public void Mini_every_top_level_group_is_a_flyout_toggle_without_a_chevron()
    {
        var tree = RenderTree(mini: true, flyout: "M:admin");

        tree.FindAll(".shell-nav-chevron").ShouldBeEmpty();
        tree.Find("button.shell-nav-group").GetAttribute("aria-expanded").ShouldBe("true");
        // The group's own page moves to the flyout's title.
        tree.Find(".shell-flyout-title > a").GetAttribute("href").ShouldBe("admin");
    }

    [Fact]
    public void An_entry_without_an_icon_draws_the_neutral_placeholder_not_a_letter()
    {
        var tree = RenderTree(mini: true);

        var readers = tree.Find("a[href='readers'] .shell-icon");
        readers.ClassList.ShouldContain("shell-icon--placeholder");
        readers.QuerySelector("use")!.GetAttribute("href").ShouldBe("#mt-i-circle-dashed");
        tree.Find("button.shell-nav-group .shell-icon use").GetAttribute("href").ShouldBe("#mt-i-shield");
    }

    [Theory]
    [InlineData("contents", "contents")]
    [InlineData("contents/desk", "contents/desk")]
    [InlineData("contents/desk?new=1", "contents/desk")]
    [InlineData("contents/posts/5", "contents")]
    [InlineData("admin/members", "admin/members")]
    public void Only_the_entry_closest_to_the_page_is_current(string page, string entry)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(page);

        var tree = RenderTree(mini: false);

        tree.FindAll("[aria-current=page]").Select(a => a.GetAttribute("href")).ShouldBe([entry]);
    }

    private sealed class Menus(IReadOnlyList<MenuNode> nodes) : IMenuService
    {
        public IReadOnlyList<MenuNode> Zone(string zone) => zone == MenuZones.Main ? nodes : [];
        public event Action? Changed { add { } remove { } }
    }

    private sealed class NoBadges : IMenuBadges
    {
        public MenuBadge? Of(string entryId) => null;
        public void Set(string entryId, MenuBadge? badge) { }
        public Task RefreshAsync(string entryId) => Task.CompletedTask;
        public event Action? Changed { add { } remove { } }
    }
}
