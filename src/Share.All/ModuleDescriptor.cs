using System.ComponentModel.DataAnnotations;

namespace soft.square.net.Share.All;

public enum ModuleKind
{
    /// <summary>A single assembly served as a file.</summary>
    Dll,

    /// <summary>A NuGet package; everything under lib/&lt;tfm&gt;/ is loaded.</summary>
    NuPkg
}

/// <summary>
/// A menu entry contributed by a module. Href is relative to the app base. <see cref="Titles"/> holds the title in other
/// languages (culture → text, read from the module's i18n files when it is uploaded); <see cref="Title"/> is the English one.
/// </summary>
public sealed record ModuleNavItem(string Title, string Href, int Order = 100, IReadOnlyDictionary<string, string>? Titles = null)
{
    /// <summary>The title in the current UI culture (ar-EG, then ar), else <see cref="Title"/>.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string LocalTitle => TitleIn(System.Globalization.CultureInfo.CurrentUICulture);

    public string TitleIn(System.Globalization.CultureInfo culture)
    {
        if (Titles is { Count: > 0 })
            for (var c = culture; !string.IsNullOrEmpty(c.Name); c = c.Parent)
                if (Titles.TryGetValue(c.Name, out var title) && !string.IsNullOrWhiteSpace(title)) return title;
        return Title;
    }
}

/// <summary>Metadata the host needs to know about a module before its code is downloaded.</summary>
public sealed class ModuleDescriptor
{
    [Key]
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Version { get; set; } = "1.0.0";
    public ModuleKind Kind { get; set; } = ModuleKind.Dll;

    /// <summary>Where to download the .dll / .nupkg from (relative to the app base or absolute).</summary>
    public string Url { get; set; } = "";

    /// <summary>Optional hex SHA-256 of the downloaded file; the load fails if it does not match.</summary>
    public string? Sha256 { get; set; }

    /// <summary>True: loaded before the app starts. False: loaded the first time a route needs it.</summary>
    public bool LoadOnStartup { get; set; }

    /// <summary>Hide the module's nav items (layout-only modules, plumbing).</summary>
    public bool Hidden { get; set; }

    public bool RequiresAuth { get; set; }
    public string? RequiredRole { get; set; }

    /// <summary>Base-relative URL prefixes (no leading slash) that trigger loading, e.g. "reports".</summary>
    public string[] RoutePrefixes { get; set; } = [];

    /// <summary>Layout key used for this module's pages (see LayoutKeyAttribute).</summary>
    public string? Layout { get; set; }

    /// <summary>Ids of modules that must be loaded first (layout modules, shared libraries).</summary>
    public string[] Dependencies { get; set; } = [];

    /// <summary>Extra private assemblies (urls) for a Dll module that has its own dependencies.</summary>
    public string[] ExtraAssemblies { get; set; } = [];

    /// <summary>
    /// Stylesheets. Dll modules: urls. NuPkg modules: paths inside the package's staticwebassets/ folder.
    /// </summary>
    public string[] Styles { get; set; } = [];
    public string[] Scripts { get; set; } = [];

    public ModuleNavItem[] Nav { get; set; } = [];

    /// <summary>The module's menu groups and links (its MenuGroup and MenuLink attributes), in every zone.</summary>
    public MenuItem[] Menu { get; set; } = [];

    /// <summary>What the module adds to the layout besides menus: header actions, docks, context panels.</summary>
    public ShellContribution[] Contributions { get; set; } = [];

    /// <summary>
    /// The dialogs the module provides ([ClientDialog]), with their capabilities, so IModuleDialogs can find one by
    /// capability before the module is downloaded. Empty from a server older than this list.
    /// </summary>
    public ModuleDialogInfo[] Dialogs { get; set; } = [];

    /// <summary>
    /// The module's file handlers ([assembly: FileHandler]): "Open with" entries a File Browser lists before the module is
    /// downloaded. Empty from a server older than this list.
    /// </summary>
    public FileHandlerInfo[] FileHandlers { get; set; } = [];

    /// <summary>
    /// Where the server serves the module's static files (relative to the WebApi base address; a path under the
    /// module's wwwroot is appended). Null: the files are taken from the module's own package and handed to the
    /// browser from memory (an older server, or the cached manifest while the WebApi cannot be reached).
    /// </summary>
    public string? AssetBase { get; set; }

    /// <summary>SHA-256 (hex) of the styles and scripts the client activates, by path: checked by the browser (integrity).</summary>
    public Dictionary<string, string>? AssetHashes { get; set; }

    /// <summary>
    /// The layout keys ([LayoutKey]) the module provides. A page that asks for one of them loads this module first, so
    /// a layout module need not be a startup module or a dependency of the modules that use it.
    /// </summary>
    public string[]? ProvidesLayouts { get; set; }
}

public sealed class ModuleManifest
{
    public List<ModuleDescriptor> Modules { get; set; } = [];
}
