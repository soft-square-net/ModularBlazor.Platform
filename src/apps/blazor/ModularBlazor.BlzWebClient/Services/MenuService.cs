using soft.square.net.ModularBlazor.Abstractions.Menus;
using soft.square.net.ModularBlazor.Abstractions.Shell;
using soft.square.net.Share.All;

namespace soft.square.net.ModularBlazor.BlzWebClient.Services;

/// <summary>
/// The menus (IMenuService), built from the module catalog: every module the user may see brings its menu groups and
/// links (MenuGroup / MenuLink, read from its metadata on upload), so they are there before its code is downloaded and
/// go with it when it leaves the catalog (deactivated, deleted, no longer for this user). Rebuilt whenever the catalog
/// changes.
/// <list type="bullet">
/// <item>"My work" (Pages/MyWork.razor) is in the main menu of everyone signed in to a tenant.</item>
/// <item>A module's old single entry (ClientModule NavTitle/NavHref) is a link in the main menu, unless the module
/// declares a menu of its own.</item>
/// <item>The app's own admin pages (module management) go in the secondary menu.</item>
/// <item>A child is shown in its parent's zone; a parent that is not there (its module is not in the catalog) puts the
/// child at the top of its own zone. A group with nothing in it and no link of its own is left out.</item>
/// <item>Order: Order, then the title in the current language.</item>
/// <item>On top: the administrators' changes (<see cref="MenuCustomizations"/>), and the menus admin page in the
/// secondary menu for those who may use it.</item>
/// </list>
/// </summary>
public sealed class MenuService : IMenuService, IDisposable
{
  /// <summary>The menus admin page (Pages/Menus.razor).</summary>
  public const string AdminPage = "menus";

  /// <summary>The configuration packs page (Pages/Packs.razor), for the tenant's admins.</summary>
  public const string PacksPage = "packs";

  /// <summary>The API payloads page (Pages/ApiPayloads.razor): request and response examples of the OpenAPI documents, drawn as JSON diagrams.</summary>
  public const string ApiPayloadsPage = "api-payloads";

  /// <summary>The permission of the tenant's admins, which the packs page needs.</summary>
  public const string TenantAdminPermission = "access.grants.manage";

  /// <summary>The tenant's mail page (Pages/Mail.razor), for those who hold one of the mail permissions.</summary>
  public const string MailPage = "mail";

  /// <summary>Each member's mail choices (Pages/MailPreferences.razor), in the user menu once the user's permissions are known.</summary>
  public const string MailPreferencesPage = "mail/preferences";

  /// <summary>The signed-in user's account (Pages/Account.razor), in the user menu once the user's permissions are known.</summary>
  public const string AccountPage = "account";

  /// <summary>Module.Admin's members page, linked here for tenant admins (the module's own menu is the platform admins').</summary>
  public const string MembersPage = "admin/members";

  /// <summary>The "My work" page (Pages/MyWork.razor).</summary>
  public const string WorkPage = "my-work";

  private readonly ModuleManager _modules;
  private readonly MenuCustomizations _customizations;
  private readonly MenuBadgeService _badges;
  private Dictionary<string, IReadOnlyList<MenuNode>>? _zones; // built on first use after a change
  private string? _culture;                                    // ...in this UI culture (the titles' order depends on it)

  private readonly IUserPermissions? _permissions;
  private readonly ShellHome? _home;
  private readonly TenantAdminStatus? _tenantAdmin;

  public MenuService(ModuleManager modules, MenuCustomizations customizations, MenuBadgeService badges, IUserPermissions? permissions = null,
      ShellHome? home = null, TenantAdminStatus? tenantAdmin = null)
  {
    _tenantAdmin = tenantAdmin;
    if (tenantAdmin is not null) tenantAdmin.Changed += OnCatalogChanged;
    _permissions = permissions;
    _home = home;
    if (permissions is not null) permissions.Changed += OnCatalogChanged;
    _modules = modules;
    _customizations = customizations;
    _badges = badges;
    _modules.Changed += OnCatalogChanged;
    _customizations.Changed += OnCatalogChanged;
  }

  /// <summary>The modules' and the app's own entries, before the administrators' changes (for the admin page).</summary>
  public IReadOnlyList<MenuItem> ModuleItems() => Items(withCustomizations: false);

  public event Action? Changed;

  public IReadOnlyList<MenuNode> Zone(string zone)
  {
    var culture = System.Globalization.CultureInfo.CurrentUICulture.Name;
    if (_zones is null || _culture != culture)
    {
      var items = Items();
      (_zones, _culture) = (Build(items), culture);
      _badges.Track(items); // the entries with a Badge url, as they are now
    }
    return _zones.GetValueOrDefault(zone.ToLowerInvariant()) ?? [];
  }

  private void OnCatalogChanged()
  {
    _zones = null;
    Changed?.Invoke();
  }

  public void Dispose()
  {
    _modules.Changed -= OnCatalogChanged;
    _customizations.Changed -= OnCatalogChanged;
    if (_permissions is not null) _permissions.Changed -= OnCatalogChanged;
    if (_tenantAdmin is not null) _tenantAdmin.Changed -= OnCatalogChanged;
  }

  /// <summary>Every entry the catalog brings, ids unique (the first one wins), then the administrators' changes.</summary>
  private List<MenuItem> Items(bool withCustomizations = true)
  {
    var items = new List<MenuItem>();
    foreach (var module in _modules.Catalog.Where(d => !d.Hidden))
    {
      if (module.Menu.Length > 0) items.AddRange(module.Menu);
      else
        items.AddRange(module.Nav.Select((n, i) =>
            new MenuItem($"{module.Id}:nav-{i}", MenuItemKinds.Link, MenuZones.Main, n.Title, n.Href, Order: n.Order, Titles: n.Titles)));
    }
    if (_modules.HasWorkList)
    {
      var work = ModuleManager.HostNavItem("My work", WorkPage, 5);
      items.Add(new MenuItem($"host:{WorkPage}", MenuItemKinds.Link, MenuZones.Main, work.Title, work.Href, Icon: "list-todo", Order: work.Order,
          Titles: work.Titles));
    }
    items.AddRange(_modules.HostNav.Select(n =>
        new MenuItem($"host:{n.Href}", MenuItemKinds.Link, MenuZones.Secondary, n.Title, n.Href, Icon: HostIcon(n.Href), Order: n.Order,
            Titles: n.Titles)));
    if (_home?.IsSet == true)
    {
      // Another page is the home page, so the module list that was there has a link of its own.
      var page = ModuleManager.HostNavItem("Module status", ShellHome.ModuleStatusPage, 905);
      items.Add(new MenuItem($"host:{ShellHome.ModuleStatusPage}", MenuItemKinds.Link, MenuZones.Secondary, page.Title, page.Href, Icon: "puzzle",
          Order: page.Order, Titles: page.Titles));
    }
    if (_customizations.CanManage)
    {
      var page = ModuleManager.HostNavItem("Menus", AdminPage, 912);
      items.Add(new MenuItem($"host:{AdminPage}", MenuItemKinds.Link, MenuZones.Secondary, page.Title, page.Href, Icon: "menu", Order: page.Order,
          Titles: page.Titles));
    }
    if (_tenantAdmin?.IsTenantAdmin == true && _modules.Catalog.Any(d => d.Id == "Module.Admin"))
    {
      var page = ModuleManager.HostNavItem("Members", MembersPage, 910);
      items.Add(new MenuItem($"host:{MembersPage}", MenuItemKinds.Link, MenuZones.Secondary, page.Title, page.Href, Icon: "shield",
          Order: page.Order, Titles: page.Titles));
    }
    if (_permissions?.Has(TenantAdminPermission) == true)
    {
      var page = ModuleManager.HostNavItem("Configuration packs", PacksPage, 913);
      items.Add(new MenuItem($"host:{PacksPage}", MenuItemKinds.Link, MenuZones.Secondary, page.Title, page.Href, Icon: "package", Order: page.Order,
          Titles: page.Titles));
    }
    if (_permissions?.Has(TenantAdminPermission) == true)
    {
      var page = ModuleManager.HostNavItem("API payloads", ApiPayloadsPage, 915);
      items.Add(new MenuItem($"host:{ApiPayloadsPage}", MenuItemKinds.Link, MenuZones.Secondary, page.Title, page.Href, Icon: "code", Order: page.Order,
          Titles: page.Titles));
    }
    if (_permissions?.HasAny(MailApi.AnyPermission) == true)
    {
      var page = ModuleManager.HostNavItem("Mail", MailPage, 914);
      items.Add(new MenuItem($"host:{MailPage}", MenuItemKinds.Link, MenuZones.Secondary, page.Title, page.Href, Icon: "mail", Order: page.Order,
          Titles: page.Titles));
    }
    if (_permissions?.IsLoaded == true)
    {
      var account = ModuleManager.HostNavItem("My account", AccountPage, 40);
      items.Add(new MenuItem("host:account", MenuItemKinds.Link, MenuZones.User, account.Title, account.Href, Icon: "user", Order: account.Order,
          Titles: account.Titles));
      var page = ModuleManager.HostNavItem("Mail choices", MailPreferencesPage, 50);
      items.Add(new MenuItem("host:mail-preferences", MenuItemKinds.Link, MenuZones.User, page.Title, page.Href, Icon: "mail", Order: page.Order,
          Titles: page.Titles));
    }
    var unique = items.DistinctBy(i => i.Id, StringComparer.OrdinalIgnoreCase).ToList();
    return withCustomizations ? MenuCustomizations.Apply(unique, _customizations.Current) : unique;
  }

  /// <summary>The icons of the app's own admin pages (Lucide names the shell's sprite carries); null: the placeholder.</summary>
  private static string? HostIcon(string href) => href switch
  {
    "host-modules" => "server",
    "client-modules" => "puzzle",
    _ => null
  };

  /// <summary>The zones' trees. Pure: public for tests.</summary>
  public static Dictionary<string, IReadOnlyList<MenuNode>> Build(IReadOnlyList<MenuItem> items)
  {
    var byId = items.ToDictionary(i => i.Id, StringComparer.OrdinalIgnoreCase);

    MenuItem? GroupOver(MenuItem item) =>
        item.Parent is { } p && byId.TryGetValue(p, out var parent) && parent.IsGroup ? parent : null;

    // The group each entry is shown in: its parent when that is a group in the catalog, unless the entry is in a cycle
    // (A in B, B in A): then none, the top of its own zone. What is under a group of a cycle stays under it.
    string? ParentOf(MenuItem item)
    {
      if (GroupOver(item) is not { } parent) return null;
      var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
      for (var current = parent; current is not null && seen.Add(current.Id); current = GroupOver(current))
        if (current.Id.Equals(item.Id, StringComparison.OrdinalIgnoreCase)) return null;
      return parent.Id;
    }

    var parents = items.ToDictionary(i => i.Id, ParentOf, StringComparer.OrdinalIgnoreCase);
    var children = items.Where(i => parents[i.Id] is not null)
        .GroupBy(i => parents[i.Id]!, StringComparer.OrdinalIgnoreCase)
        .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

    MenuNode? Node(MenuItem item)
    {
      var kids = Sorted(children.GetValueOrDefault(item.Id) ?? []).Select(Node).OfType<MenuNode>().ToList();
      // A group with nothing in it (its modules are not in the catalog) and no page of its own: left out.
      return item.IsGroup && kids.Count == 0 && string.IsNullOrEmpty(item.Href) ? null : new MenuNode(item, kids);
    }

    return Sorted(items.Where(i => parents[i.Id] is null))
        .Select(Node).OfType<MenuNode>()
        .GroupBy(n => n.Item.Zone.ToLowerInvariant())
        .ToDictionary(g => g.Key, g => (IReadOnlyList<MenuNode>)g.ToList(), StringComparer.OrdinalIgnoreCase);
  }

  private static IEnumerable<MenuItem> Sorted(IEnumerable<MenuItem> items) =>
      items.OrderBy(i => i.Order).ThenBy(i => i.LocalTitle, StringComparer.CurrentCultureIgnoreCase).ThenBy(i => i.Id, StringComparer.Ordinal);
}
