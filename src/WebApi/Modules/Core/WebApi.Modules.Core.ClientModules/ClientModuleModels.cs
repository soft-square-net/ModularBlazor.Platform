using System.Text.Json.Serialization;

namespace soft.square.net.WebApi.Modules.Core.ClientModules;

/// <summary>How a client module's files are shipped. A .zip upload is stored as <see cref="Dll"/> plus extra assemblies.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ClientModuleKind>))]
public enum ClientModuleKind { Dll, NuPkg }

/// <summary>When the client app downloads a module.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ClientModuleLoadStrategy>))]
public enum ClientModuleLoadStrategy
{
    /// <summary>Before the first render (layouts, theme). Usually <c>RequiresAuth = false</c>.</summary>
    Startup,

    /// <summary>Routes and menu entries are known from the manifest; the code is downloaded on the first navigation to it.</summary>
    Lazy,

    /// <summary>Like <see cref="Lazy"/>, but the client downloads it in the background once the user is signed in.</summary>
    Preload
}

/// <summary>A menu entry. <see cref="Titles"/>: the title in other languages (culture → text), from the module's i18n files.</summary>
public sealed record ClientModuleNavItem(string Title, string Href, int Order = 100, IReadOnlyDictionary<string, string>? Titles = null);

/// <summary>
/// A menu group or link the module declares ([assembly: MenuGroup] / [assembly: MenuLink]), read when it is uploaded.
/// It is part of the module's code, so it is kept per version (the active version's are in the manifest), not in the
/// admin's settings.
/// </summary>
/// <param name="Id">"{moduleId}:{localId}".</param>
/// <param name="Kind">"group" or "link".</param>
/// <param name="Zone">"main", "secondary", "user", or another zone a layout shows.</param>
/// <param name="Href">Relative to the app base: a page of the module. Null: a group that only holds links.</param>
/// <param name="Parent">The id of the group it is in (this module's or another's); null: the zone's top level.</param>
/// <param name="Titles">The title in other languages (culture → text), from the module's i18n files.</param>
/// <param name="External">An absolute http(s) link. Modules cannot declare one; kept for links an admin adds.</param>
/// <param name="Badge">An API url ("api/...") the client asks for the entry's badge.</param>
/// <param name="BadgeRefresh">Seconds between two asks (15-3600); 0: the client's default.</param>
/// <param name="Permissions">
/// The user needs any one of them to see the entry; null or empty: everyone who gets the module. A member who holds none
/// of the module's permissions sees only the empty ones (declared <c>Permissions = []</c>, for everyone).
/// </param>
public sealed record ClientModuleMenuItem(
    string Id,
    string Kind,
    string Zone,
    string Title,
    string? Href = null,
    string? Parent = null,
    string? Icon = null,
    int Order = 100,
    IReadOnlyDictionary<string, string>? Titles = null,
    bool External = false,
    string? Badge = null,
    int BadgeRefresh = 0,
    IReadOnlyList<string>? Permissions = null);

/// <summary>
/// A header action, dock, context panel or studio dock panel the module declares ([assembly: HeaderAction / Dock /
/// ContextPanel / DockPanel]), read
/// when it is uploaded and kept per version like its menu. The client app's ShellContribution has the same shape.
/// </summary>
/// <param name="Id">"{moduleId}:{localId}".</param>
/// <param name="Kind">"header-action", "dock" or "context-panel".</param>
/// <param name="Component">Full name of the component type in the module's own assembly.</param>
/// <param name="ForRoutes">Context panels: page path patterns ('*' one segment, a final '**' the rest).</param>
/// <param name="ForContext">Context panels: page-context keys ("content.post").</param>
public sealed record ClientModuleContribution(
    string Id,
    string Kind,
    string Title,
    string Component,
    string? Icon = null,
    int Order = 100,
    IReadOnlyDictionary<string, string>? Titles = null,
    IReadOnlyList<string>? Permissions = null,
    string? Badge = null,
    int BadgeRefresh = 0,
    IReadOnlyList<string>? ForRoutes = null,
    IReadOnlyList<string>? ForContext = null)
{
    /// <summary>Dock panels: the studio key ("contentdesigner").</summary>
    public string? ForStudio { get; init; }

    /// <summary>Dock panels: "left", "right" or "bottom" for a tool pane; null for a document.</summary>
    public string? Area { get; init; }

    /// <summary>Dock panels: opens as a document tab in the centre.</summary>
    public bool Document { get; init; }
}

/// <summary>A dialog the module provides ([ClientDialog]): its id, default title and capabilities ("picker:asset").</summary>
/// <param name="Permissions">A user needs any one of them to be offered it by capability; null: everyone who gets the module.</param>
public sealed record ClientModuleDialog(string Id, string? Title = null, IReadOnlyList<string>? Provides = null,
    IReadOnlyList<string>? Permissions = null)
{
    /// <summary>The title in other languages (culture → text), from the module's i18n files.</summary>
    public IReadOnlyDictionary<string, string>? Titles { get; init; }
}

/// <summary>
/// A file handler the module declares ([assembly: FileHandler]): the File Browser's "Open with" entry for some file types,
/// opened as one of the module's dialogs.
/// </summary>
/// <param name="Id">"{moduleId}:{localId}".</param>
/// <param name="Dialog">The module's dialog that opens the file ("{moduleId}/{name}").</param>
/// <param name="Verb">"view", "edit" or "describe".</param>
/// <param name="MimeTypes">"type/subtype" or "type/*", lower case.</param>
/// <param name="Extensions">".png", lower case.</param>
/// <param name="Permissions">The user needs any one of them to be offered it; null: everyone who gets the module.</param>
/// <param name="Priority">Higher first.</param>
/// <param name="Multiple">It takes several files at once.</param>
public sealed record ClientModuleFileHandler(
    string Id,
    string Title,
    string Dialog,
    string Verb,
    IReadOnlyList<string>? MimeTypes = null,
    IReadOnlyList<string>? Extensions = null,
    IReadOnlyList<string>? Permissions = null,
    string? Icon = null,
    int Priority = 0,
    IReadOnlyDictionary<string, string>? Titles = null,
    bool Multiple = false);

/// <summary>What a layout of the module offers ([LayoutInfo] next to its [LayoutKey]).</summary>
/// <param name="Role">"app", "admin", "public", "auth" or "blank"; null when it did not say.</param>
public sealed record ClientModuleLayout(
    string Key,
    string? Role,
    IReadOnlyList<string> Sections,
    IReadOnlyList<string> Zones,
    IReadOnlyList<string> Contributions);

/// <summary>What an admin decides about a client module. Kept across versions: a new version keeps the module's settings.</summary>
public sealed record ClientModuleSettings
{
    public string? Name { get; init; }
    public string? Description { get; init; }
    public ClientModuleLoadStrategy LoadStrategy { get; init; } = ClientModuleLoadStrategy.Lazy;

    /// <summary>Not listed in the client's own module list (layouts, themes).</summary>
    public bool Hidden { get; init; }

    /// <summary>False: anonymous users get it too (layouts, the sign-in page's theme).</summary>
    public bool RequiresAuth { get; init; } = true;

    /// <summary>A token role the user must have.</summary>
    public string? RequiredRole { get; init; }

    /// <summary>Token roles that may use the module (any of them). Empty: every signed-in user.</summary>
    public IReadOnlyList<string> AvailableToRoles { get; init; } = [];

    /// <summary>Tenants that get the module. Empty: every tenant, and requests without a tenant.</summary>
    public IReadOnlyList<string> AvailableToTenants { get; init; } = [];

    /// <summary>Default layout key of the module's pages.</summary>
    public string? Layout { get; init; }

    /// <summary>First path segments the module's pages live under; navigating there loads the module.</summary>
    public IReadOnlyList<string> RoutePrefixes { get; init; } = [];

    /// <summary>Client modules (ids) loaded before this one. The manifest includes them whenever this module is included.</summary>
    public IReadOnlyList<string> Dependencies { get; init; } = [];

    public IReadOnlyList<string> Styles { get; init; } = [];
    public IReadOnlyList<string> Scripts { get; init; } = [];
    public IReadOnlyList<ClientModuleNavItem> Nav { get; init; } = [];
}

/// <summary>One stored file of a version: its name, SHA-256 (hex, lowercase) and size.</summary>
public sealed record ClientModuleFile(string Name, string Sha256, long Size);

/// <summary>An installed version. Files are stored under files/{id}/{version}/.</summary>
public sealed record ClientModuleVersion
{
    public required string Version { get; init; }
    public required ClientModuleKind Kind { get; init; }

    /// <summary>The .dll with [assembly: ClientModule], or the .nupkg.</summary>
    public required ClientModuleFile Primary { get; init; }

    /// <summary>Other assemblies of a .zip (or a seed folder), loaded before the primary one.</summary>
    public IReadOnlyList<ClientModuleFile> ExtraAssemblies { get; init; } = [];

    /// <summary>Identifies the content: equal hashes, same files.</summary>
    public required string PackageHash { get; init; }

    /// <summary>"upload" or "seed" (shipped with the WebApi release).</summary>
    public required string Source { get; init; }

    public DateTimeOffset UploadedAt { get; init; }
    public string? UploadedBy { get; init; }

    /// <summary>@page templates found in the module, for information.</summary>
    public IReadOnlyList<string> Routes { get; init; } = [];

    /// <summary>Layout keys ([LayoutKey]) the module provides.</summary>
    public IReadOnlyList<string> Layouts { get; init; } = [];

    /// <summary>The menu groups and links the module declares ([assembly: MenuGroup] / [MenuLink]).</summary>
    public IReadOnlyList<ClientModuleMenuItem> Menu { get; init; } = [];

    /// <summary>The header actions, docks and context panels the module declares.</summary>
    public IReadOnlyList<ClientModuleContribution> Contributions { get; init; } = [];

    /// <summary>The dialogs the module provides ([ClientDialog]), with their capabilities.</summary>
    public IReadOnlyList<ClientModuleDialog> Dialogs { get; init; } = [];

    /// <summary>The file handlers the module declares ([assembly: FileHandler]).</summary>
    public IReadOnlyList<ClientModuleFileHandler> FileHandlers { get; init; } = [];

    /// <summary>What the module's layouts offer ([LayoutInfo]); layouts without it are only in <see cref="Layouts"/>.</summary>
    public IReadOnlyList<ClientModuleLayout> LayoutDetails { get; init; } = [];

    /// <summary>The platform contracts (ModularBlazor.Abstractions) it was built against; null: it does not reference them.</summary>
    public string? PlatformVersion { get; init; }

    /// <summary>
    /// The primary assembly's name (soft.square.net.UI.MudTail): its files are also served at _content/{name}/ for
    /// public modules. Null: installed before it was recorded (the id with the platform's prefix is used then).
    /// </summary>
    public string? AssemblyName { get; init; }

    /// <summary>
    /// The <see cref="ClientModuleInspector.CurrentVersion"/> that read this version's routes, menu, dialogs, file handlers
    /// and the other facts taken from its assemblies. 0: installed before it was recorded. A version read by an older
    /// inspector is read again from its stored files on start, so a platform change to the inspector reaches modules
    /// that are already installed, without uploading them again.
    /// </summary>
    public int InspectorVersion { get; init; }

    /// <summary>
    /// The static files taken out of the package (wwwroot: css, js, fonts...), stored under files/{id}/{version}/assets/
    /// and served from real URLs. Null: installed before assets were extracted (done on the next start).
    /// </summary>
    public IReadOnlyList<ClientModuleAsset>? Assets { get; init; }

    /// <summary>Identifies <see cref="Assets"/> (paths and contents); their URLs change with it.</summary>
    public string? AssetsHash { get; init; }
}

/// <summary>A client module in the catalog.</summary>
public sealed class ClientModuleRecord
{
    public required string Id { get; init; }
    public ClientModuleSettings Settings { get; set; } = new();

    /// <summary>
    /// What the module's code declared when <see cref="Settings"/> were last taken from it (install, a new active version, a
    /// re-read). A setting that still equals this was not edited by an admin and follows the code; null for a record from before this was kept.
    /// </summary>
    public ClientModuleSettings? DetectedSettings { get; set; }

    /// <summary>Shipped with the WebApi release (CoreClientModules) and seeded on startup: it can be disabled, not deleted.</summary>
    public bool Core { get; set; }

    /// <summary>False: left out of every manifest; its files are not served.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>The version the manifest hands out.</summary>
    public required string ActiveVersion { get; set; }

    public List<ClientModuleVersion> Versions { get; set; } = [];
    public DateTimeOffset InstalledAt { get; init; }
    public DateTimeOffset UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }

    public ClientModuleVersion? Active => Versions.FirstOrDefault(v => v.Version == ActiveVersion);
}

/// <summary>
/// One module of the client manifest: the shape of the client app's module descriptor. URLs are relative to the
/// WebApi base address (the gateway) and carry the file's hash, so a cached copy is never stale.
/// </summary>
public sealed record ClientModuleDescriptor(
    string Id,
    string Name,
    string Version,
    string Kind, // "dll" or "nupkg", as the client's module catalog spells it
    string Url,
    string Sha256,
    IReadOnlyList<string> ExtraAssemblies,
    IReadOnlyList<string> ExtraSha256,
    ClientModuleLoadStrategy LoadStrategy,
    bool LoadOnStartup,
    bool Hidden,
    bool RequiresAuth,
    string? RequiredRole,
    IReadOnlyList<string> AvailableToRoles,
    IReadOnlyList<string> RoutePrefixes,
    string? Layout,
    IReadOnlyList<string> Dependencies,
    IReadOnlyList<string> Styles,
    IReadOnlyList<string> Scripts,
    IReadOnlyList<ClientModuleNavItem> Nav,
    IReadOnlyList<ClientModuleMenuItem> Menu,
    IReadOnlyList<ClientModuleContribution> Contributions,
    string? AssetBase = null,
    IReadOnlyDictionary<string, string>? AssetHashes = null,
    IReadOnlyList<string>? ProvidesLayouts = null)
{
    /// <summary>The dialogs it provides, so a caller can find one by capability before the module is downloaded.</summary>
    public IReadOnlyList<ClientModuleDialog> Dialogs { get; init; } = [];

    /// <summary>Its file handlers ("Open with"), so a File Browser can offer them before the module is downloaded.</summary>
    public IReadOnlyList<ClientModuleFileHandler> FileHandlers { get; init; } = [];
}

/// <summary>The modules the caller may use; <see cref="ETag"/> changes whenever the list does.</summary>
public sealed record ClientModuleManifest(string ETag, IReadOnlyList<ClientModuleDescriptor> Modules);

/// <summary>An uploaded package, checked and waiting for the admin to install or discard it.</summary>
public sealed record ClientModuleUpload
{
    public required string Token { get; init; }
    public required string FileName { get; init; }
    public required string Id { get; init; }
    public required string Version { get; init; }
    public required ClientModuleKind Kind { get; init; }

    /// <summary>Read from [assembly: ClientModule] (and client-module.json in a .zip): the settings of a new module.</summary>
    public required ClientModuleSettings Detected { get; init; }

    /// <summary>The installed module's settings, kept when this version is installed, unless the install request sends others.</summary>
    public ClientModuleSettings? Current { get; init; }

    public string? CurrentVersion { get; init; }
    public bool IsCore { get; init; }

    /// <summary>This version is installed already.</summary>
    public bool VersionExists { get; init; }

    /// <summary>...with exactly these files (installing again only applies settings and activation).</summary>
    public bool SamePackage { get; init; }

    /// <summary>The files that will be stored, the module's own first (a .nupkg is one file).</summary>
    public IReadOnlyList<ClientModuleFile> Files { get; init; } = [];
    public IReadOnlyList<string> Routes { get; init; } = [];
    public IReadOnlyList<string> Layouts { get; init; } = [];

    /// <summary>The menu groups and links the module declares.</summary>
    public IReadOnlyList<ClientModuleMenuItem> Menu { get; init; } = [];

    /// <summary>The header actions, docks and context panels the module declares.</summary>
    public IReadOnlyList<ClientModuleContribution> Contributions { get; init; } = [];

    /// <summary>The dialogs the module provides ([ClientDialog]), with their capabilities.</summary>
    public IReadOnlyList<ClientModuleDialog> Dialogs { get; init; } = [];

    /// <summary>The file handlers the module declares ([assembly: FileHandler]).</summary>
    public IReadOnlyList<ClientModuleFileHandler> FileHandlers { get; init; } = [];

    /// <summary>What the module's layouts offer ([LayoutInfo]).</summary>
    public IReadOnlyList<ClientModuleLayout> LayoutDetails { get; init; } = [];

    /// <summary>The platform contracts it was built against.</summary>
    public string? PlatformVersion { get; init; }
    public IReadOnlyList<string> Warnings { get; init; } = [];
    public DateTimeOffset ExpiresAt { get; init; }
}

/// <param name="Settings">Null: a new module gets the detected settings, an installed one keeps its own.</param>
/// <param name="Activate">Make this the version the manifest hands out (default true).</param>
/// <param name="Replace">The same version is installed with other files: replace them (default false: 409).</param>
public sealed record InstallClientModule(ClientModuleSettings? Settings = null, bool Activate = true, bool Replace = false);

/// <summary>A rule the catalog refuses; <see cref="StatusCode"/> is the HTTP answer.</summary>
public sealed class ClientModuleException(string message, int statusCode = 400) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}
