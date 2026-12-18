using soft.square.net.ModularBlazor.Abstractions;

// Default settings of this module: read by the WebApi's client-modules core module when it is seeded or uploaded.
// Every signed-in user gets the module: tenant admins need its Members page, and the access token carries platform
// roles only, so no role here could name them. The identity service checks every call of that page; the other pages the
// area links to check their own. The menu group below is the platform admins'; the host links Members for tenant admins.
[assembly: ClientModule(Name = "Administration",
    Layout = "admin", RoutePrefixes = new[] { "admin" }, Dependencies = new[] { "Layouts.Admin" }, Styles = new[] { "admin.css" },
    NavTitle = "Administration", NavHref = "admin", NavOrder = 90)]

// Its menu: an "Administration" group in the secondary menu, which other modules' admin pages join with
// Parent = "Module.Admin:admin" (Module.Tenants does). It replaces the single NavTitle entry above in hosts that read it.
[assembly: MenuGroup("admin", "Administration", Href = "admin", Zone = "secondary", Order = 90, Icon = "shield",
    Permissions = new[] { "platform.modules.manage" })]
[assembly: MenuLink("members", "Members", "admin/members", Parent = "admin", Order = 20)]
