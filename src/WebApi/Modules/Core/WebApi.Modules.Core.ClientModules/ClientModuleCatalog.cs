using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Security;

namespace soft.square.net.WebApi.Modules.Core.ClientModules;

/// <summary>
/// The client module catalog (singleton). A stand-in for a table and a blob store, like the host's module catalog:
/// <c>{Path}/client-modules.json</c> holds the records, <c>{Path}/files/{id}/{version}/</c> the files, and
/// <c>{Path}/uploads/{token}/</c> packages waiting to be installed. Every replica shares the folder; changes happen
/// under a cross-process lock file, reads use the last saved file (replaced atomically).
/// </summary>
internal sealed class ClientModuleCatalog
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private static readonly TimeSpan UploadLifetime = TimeSpan.FromHours(1);

    private readonly ClientModulesOptions _options;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<ClientModuleCatalog> _log;
    private readonly string _records;
    private readonly string _files;
    private readonly string _uploads;
    private (DateTime Written, long Length, IReadOnlyList<ClientModuleRecord> Records)? _cache;
    private readonly Lazy<byte[]> _assetKey;

    public ClientModuleCatalog(IOptions<ClientModulesOptions> options, IHostEnvironment environment, ILogger<ClientModuleCatalog> log)
    {
        _options = options.Value;
        _environment = environment;
        _log = log;
        Root = Path.GetFullPath(_options.Path, environment.ContentRootPath);
        _records = Path.Combine(Root, "client-modules.json");
        _files = Path.Combine(Root, "files");
        _uploads = Path.Combine(Root, "uploads");
        Directory.CreateDirectory(_files);
        Directory.CreateDirectory(_uploads);
        _assetKey = new Lazy<byte[]>(LoadAssetKey);
    }

    public string Root { get; }

    // ================================================================ reading

    public IReadOnlyList<ClientModuleRecord> List()
    {
        var info = new FileInfo(_records);
        if (!info.Exists) return [];
        if (_cache is { } cache && cache.Written == info.LastWriteTimeUtc && cache.Length == info.Length) return cache.Records;

        for (var attempt = 0; ; attempt++)
        {
            try
            {
                var records = (IReadOnlyList<ClientModuleRecord>)(JsonSerializer.Deserialize<List<ClientModuleRecord>>(File.ReadAllText(_records), Json) ?? []);
                _cache = (info.LastWriteTimeUtc, info.Length, records);
                return records;
            }
            catch (IOException) when (attempt < 20) // being replaced by another replica
            {
                Thread.Sleep(25);
            }
        }
    }

    public ClientModuleRecord Get(string id) =>
        List().FirstOrDefault(r => r.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
        ?? throw new ClientModuleException($"There is no client module '{id}'.", 404);

    // ================================================================ manifest

    /// <summary>
    /// The modules this caller may use: enabled, for the caller's tenant, and (unless public) allowed by the caller's roles;
    /// plus every enabled module they depend on, whoever the caller is.
    /// </summary>
    public IReadOnlyList<ClientModuleRecord> Visible(ClaimsPrincipal user, string? tenant)
    {
        var records = List().Where(r => r.Enabled && r.Active is not null).ToDictionary(r => r.Id, StringComparer.OrdinalIgnoreCase);
        var roles = RolesOf(user);
        var signedIn = user.Identity?.IsAuthenticated == true;

        bool Allowed(ClientModuleRecord r)
        {
            var s = r.Settings;
            if (s.AvailableToTenants.Count > 0 && (tenant is null || !s.AvailableToTenants.Contains(tenant, StringComparer.OrdinalIgnoreCase))) return false;
            if (!s.RequiresAuth) return true;
            if (!signedIn) return false;
            if (!string.IsNullOrEmpty(s.RequiredRole) && !roles.Contains(s.RequiredRole)) return false;
            return s.AvailableToRoles.Count == 0 || s.AvailableToRoles.Any(roles.Contains);
        }

        var visible = new Dictionary<string, ClientModuleRecord>(StringComparer.OrdinalIgnoreCase);
        void Add(ClientModuleRecord r)
        {
            if (!visible.TryAdd(r.Id, r)) return;
            foreach (var dependency in r.Settings.Dependencies)
                if (records.TryGetValue(dependency, out var d)) Add(d);
        }
        foreach (var record in records.Values.Where(Allowed)) Add(record);

        return visible.Values.OrderBy(r => r.Settings.LoadStrategy != ClientModuleLoadStrategy.Startup).ThenBy(r => r.Id, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// The modules the caller may use, with only the menu entries and shell contributions their <paramref name="permissions"/>
    /// allow (an entry that names permissions needs one of them). A signed-in user who administers nothing also gets no
    /// menu of a module whose permissions they hold none of, per <paramref name="serverModules"/>, unless the module says
    /// its own data gives them rights (<paramref name="ownRights"/>). The ETag hashes the filtered list, so it changes when
    /// the caller's rights do.
    /// </summary>
    public ClientModuleManifest Manifest(ClaimsPrincipal user, string? tenant, IReadOnlySet<string> permissions,
        IReadOnlyList<ModulePermissionSet>? serverModules = null, IReadOnlySet<string>? ownRights = null)
    {
        var modules = FilterByPermissions(Visible(user, tenant).Select(Describe).ToList(), permissions, serverModules,
            IsOrdinaryUser(user, permissions), ownRights);
        var etag = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(modules, Json)))[..32];
        return new ClientModuleManifest(etag, modules);
    }

    /// <summary>
    /// Signed in, and neither a platform admin (the role) nor a tenant admin (who grants permissions): a user whose menu
    /// follows the server modules' permissions. Admins lose only what their entries name, as before.
    /// </summary>
    internal static bool IsOrdinaryUser(ClaimsPrincipal user, IReadOnlySet<string> permissions) =>
        user.Identity?.IsAuthenticated == true
        && !RolesOf(user).Contains(PlatformRoles.Admin) && !permissions.Contains(PlatformPermissions.GrantsManage);

    private static HashSet<string> RolesOf(ClaimsPrincipal user) =>
        user.FindAll(PlatformClaims.Role).Concat(user.FindAll(ClaimTypes.Role)).Select(c => c.Value).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// Whether a client module's screens are a server module's: the server module's id is part of the client module's, as
    /// the platform names them ("Module.Content" and "content", "ModularBlazor.Modules.Ads.Server.Admin" and "ads";
    /// dashes and underscores don't count). A module named that way needs to declare nothing.
    /// </summary>
    internal static bool Serves(string clientModule, string serverModule)
    {
        static string Parts(string id) => $".{id.Replace("-", "").Replace("_", "")}.";
        return Parts(clientModule).Contains(Parts(serverModule), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Leaves out what the caller's permissions don't open:
    /// <list type="bullet">
    /// <item>menu entries, contributions and file handlers naming permissions of which the caller holds none, and every
    /// menu entry inside a left-out group (of any module), so a hidden group's links do not surface at the top;</item>
    /// <item>a module's whole menu when the caller holds none of its permissions: those its menu names and those of its
    /// server modules (<see cref="Serves"/>). Server permissions alone hide a menu only from an
    /// <paramref name="ordinaryUser"/>, and never a public module's, and not one of the server modules in
    /// <paramref name="ownRights"/> (their data gives the caller rights). Entries declared to need none
    /// (<c>Permissions = []</c>) stay, with the groups over them.</item>
    /// </list>
    /// </summary>
    internal static List<ClientModuleDescriptor> FilterByPermissions(List<ClientModuleDescriptor> modules, IReadOnlySet<string> permissions,
        IReadOnlyList<ModulePermissionSet>? serverModules = null, bool ordinaryUser = false, IReadOnlySet<string>? ownRights = null)
    {
        bool Allowed(IReadOnlyList<string>? needed) => needed is not { Count: > 0 } || needed.Any(permissions.Contains);

        var hidden = modules.SelectMany(m => m.Menu).Where(i => !Allowed(i.Permissions)).Select(i => i.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool grew;
        do
        {
            grew = false;
            foreach (var item in modules.SelectMany(m => m.Menu))
                if (item.Parent is { } parent && hidden.Contains(parent) && hidden.Add(item.Id)) grew = true;
        } while (grew);

        return modules.Select(m =>
        {
            // A module of whose permissions the caller holds none shows nothing in the menu: its entries that name none
            // go too, and so do its old single NavTitle/NavHref entries (they would take the menu's place). A public
            // module is for whoever gets it.
            var named = m.Menu.SelectMany(i => i.Permissions ?? []).ToList();
            var served = (serverModules ?? []).Where(s => Serves(m.Id, s.ModuleId)).ToList();
            var declared = served.SelectMany(s => s.Permissions).Select(p => p.Name).ToList();
            var gated = named.Count > 0 || (ordinaryUser && m.RequiresAuth && declared.Count > 0);
            var noAccess = gated && !named.Concat(declared).Any(permissions.Contains)
                && !served.Any(s => ownRights?.Contains(s.ModuleId) == true);
            var menu = m.Menu.Where(i => !hidden.Contains(i.Id)).ToList();
            if (noAccess) menu = ForEveryone(menu);
            var nav = noAccess ? [] : m.Nav;
            // A studio block stays for a user without its permission: the studio shows its toolbox entry disabled with the
            // reason (the server refuses the save anyway) instead of hiding it.
            var contributions = m.Contributions.Where(c => c.Kind == "studio-block" || Allowed(c.Permissions)).ToList();
            var handlers = m.FileHandlers.Where(h => Allowed(h.Permissions)).ToList();
            return menu.Count == m.Menu.Count && nav.Count == m.Nav.Count && contributions.Count == m.Contributions.Count
                   && handlers.Count == m.FileHandlers.Count
                ? m
                : m with { Menu = menu, Nav = nav, Contributions = contributions, FileHandlers = handlers };
        }).ToList();
    }

    /// <summary>The entries declared to need no permission (<c>Permissions = []</c>), with the groups over them.</summary>
    private static List<ClientModuleMenuItem> ForEveryone(List<ClientModuleMenuItem> menu)
    {
        var keep = menu.Where(i => i.Permissions is { Count: 0 }).Select(i => i.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (var grew = keep.Count > 0; grew;)
        {
            grew = false;
            foreach (var item in menu.Where(i => keep.Contains(i.Id)))
                if (item.Parent is { } parent) grew |= keep.Add(parent);
        }
        return menu.Where(i => keep.Contains(i.Id)).ToList();
    }

    private ClientModuleDescriptor Describe(ClientModuleRecord r)
    {
        var v = r.Active!;
        var s = r.Settings;
        var served = v.Assets is { Count: > 0 } && v.AssetsHash is not null;
        return new ClientModuleDescriptor(
            r.Id, s.Name ?? r.Id, v.Version,
            v.Kind == ClientModuleKind.NuPkg ? "nupkg" : "dll",
            FileUrl(r.Id, v.Version, v.Primary), v.Primary.Sha256,
            v.ExtraAssemblies.Select(f => FileUrl(r.Id, v.Version, f)).ToList(),
            v.ExtraAssemblies.Select(f => f.Sha256).ToList(),
            s.LoadStrategy, s.LoadStrategy == ClientModuleLoadStrategy.Startup,
            s.Hidden, s.RequiresAuth, s.RequiredRole, s.AvailableToRoles, s.RoutePrefixes, s.Layout,
            s.Dependencies, s.Styles, s.Scripts, s.Nav, v.Menu, v.Contributions,
            served ? AssetBase(r.Id, v) : null,
            served ? AssetHashes(v.Assets!, s) : null,
            v.Layouts.Count > 0 ? v.Layouts : null)
        {
            Dialogs = v.Dialogs,
            FileHandlers = v.FileHandlers
        };
    }

    /// <summary>
    /// The folder URL of a version's assets, relative to the WebApi base address: files/{id}/{version}/{token}/. The
    /// token changes with the assets (a rebuild with the same version gets new URLs) and is keyed with this catalog's
    /// secret, so only callers who were given the manifest know it. The browser imports from it without the user's
    /// token (import() cannot send one): module code is not a secret, the data behind its API calls is.
    /// </summary>
    private string AssetBase(string id, ClientModuleVersion v) =>
        $"api/client-modules/files/{Uri.EscapeDataString(id)}/{Uri.EscapeDataString(v.Version)}/{AssetToken(id, v.Version, v.AssetsHash!)}/";

    /// <summary>The hashes the client checks (integrity) for the files it activates itself: styles, scripts, the entry script.</summary>
    private static Dictionary<string, string> AssetHashes(IReadOnlyList<ClientModuleAsset> assets, ClientModuleSettings s)
    {
        var wanted = s.Styles.Concat(s.Scripts).Append(EntryScript)
            .Select(ClientModuleAssets.Normalize).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        return assets.Where(a => wanted.Contains(a.Path)).ToDictionary(a => a.Path, a => a.Sha256, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The script the client runs when a module declares none (as ActiveModuleService does).</summary>
    private const string EntryScript = "js/module.js";

    private string AssetToken(string id, string version, string assetsHash) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(_assetKey.Value, Encoding.UTF8.GetBytes($"{id.ToLowerInvariant()}\n{version}\n{assetsHash}")))[..24];

    /// <summary>
    /// A version's asset for a URL from the manifest (<see cref="AssetBase"/> + path), or null (404). Not filtered by
    /// the caller (scripts are imported without the user's token): the token proves the URL came from a manifest.
    /// </summary>
    public (string Path, ClientModuleAsset Asset, bool Public)? ResolveAsset(string id, string version, string token, string path)
    {
        var record = List().FirstOrDefault(r => r.Enabled && r.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        var stored = record?.Versions.FirstOrDefault(v => v.Version == version);
        if (record is null || stored?.Assets is null || stored.AssetsHash is null) return null;
        var expected = Encoding.ASCII.GetBytes(AssetToken(record.Id, version, stored.AssetsHash));
        if (!CryptographicOperations.FixedTimeEquals(expected, Encoding.ASCII.GetBytes(token))) return null;
        if (ClientModuleAssets.Normalize(path) is not { } normalized) return null;
        var asset = stored.Assets.FirstOrDefault(a => a.Path.Equals(normalized, StringComparison.OrdinalIgnoreCase));
        if (asset is null) return null;
        var file = Path.Combine(_files, record.Id, version, ClientModuleAssets.Folder, asset.Path);
        return File.Exists(file) ? (file, asset, !record.Settings.RequiresAuth && record.Settings.AvailableToTenants.Count == 0) : null;
    }

    /// <summary>The prefix of the platform's assembly names: module "UI.MudTail" is assembly soft.square.net.UI.MudTail.</summary>
    private const string AssemblyPrefix = "soft.square.net.";

    /// <summary>
    /// A file of a public module's active version, by the address Razor class libraries use
    /// (<c>_content/{packageId}/{path}</c>), or null (404). <paramref name="packageId"/> is the module's assembly name
    /// (<c>soft.square.net.UI.MudTail</c>; for versions installed before it was recorded, the id with that prefix) or
    /// its id. Only enabled modules that need no
    /// sign-in and no particular tenant: the ones an anonymous caller already gets in the manifest. The path is
    /// looked up in the version's recorded files, never used to probe the disk.
    /// </summary>
    public (string Path, ClientModuleAsset Asset)? ResolveContent(string packageId, string path)
    {
        if (ClientModuleAssets.Normalize(path) is not { } normalized) return null;
        var record = List()
            .Where(r => r.Enabled && r.Active is not null && !r.Settings.RequiresAuth && r.Settings.AvailableToTenants.Count == 0)
            .Select(r => (Record: r, Rank: PackageRank(r, packageId)))
            .Where(m => m.Rank > 0)
            .OrderBy(m => m.Rank)
            .Select(m => m.Record)
            .FirstOrDefault();
        var version = record?.Active;
        var asset = version?.Assets?.FirstOrDefault(a => a.Path.Equals(normalized, StringComparison.OrdinalIgnoreCase));
        if (record is null || version is null || asset is null) return null;

        var folder = Path.GetFullPath(Path.Combine(_files, record.Id, version.Version, ClientModuleAssets.Folder)) + Path.DirectorySeparatorChar;
        var file = Path.GetFullPath(Path.Combine(folder, asset.Path));
        return file.StartsWith(folder, StringComparison.OrdinalIgnoreCase) && File.Exists(file) ? (file, asset) : null;
    }

    /// <summary>1: the assembly name, 2: the id; 0: not this module. An assembly name wins over another module's id.</summary>
    private static int PackageRank(ClientModuleRecord record, string packageId)
    {
        var assembly = record.Active!.AssemblyName ?? AssemblyPrefix + record.Id;
        if (packageId.Equals(assembly, StringComparison.OrdinalIgnoreCase)) return 1;
        return packageId.Equals(record.Id, StringComparison.OrdinalIgnoreCase) ? 2 : 0;
    }

    /// <summary>The catalog's secret for asset URLs: one random key in the catalog folder, shared by every replica.</summary>
    private byte[] LoadAssetKey()
    {
        var path = Path.Combine(Root, "asset-urls.key");
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                if (File.Exists(path) && File.ReadAllBytes(path) is { Length: 32 } existing) return existing;
                var key = RandomNumberGenerator.GetBytes(32);
                using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)) stream.Write(key);
                return key;
            }
            catch (IOException) when (attempt < 40) // another replica is writing it
            {
                Thread.Sleep(25);
            }
        }
    }

    /// <summary>
    /// Takes the assets out of versions installed before assets were extracted (or whose extraction is missing), so
    /// every module gets real URLs without being uploaded again. Runs on start; idempotent.
    /// </summary>
    public async Task<int> ExtractMissingAssetsAsync(CancellationToken ct)
    {
        if (!List().Any(r => r.Versions.Any(v => v.Assets is null))) return 0;
        return await ChangeAsync(records =>
        {
            var count = 0;
            foreach (var record in records)
                for (var i = 0; i < record.Versions.Count; i++)
                {
                    var v = record.Versions[i];
                    if (v.Assets is not null) continue;
                    var folder = Path.Combine(_files, record.Id, v.Version);
                    var stored = new[] { v.Primary }.Concat(v.ExtraAssemblies).Select(f => Path.Combine(folder, f.Name)).ToList();
                    if (!stored.All(File.Exists)) continue;
                    try
                    {
                        var assets = ClientModuleAssets.Extract(v.Kind, stored.Select(p => (Path.GetFileName(p), File.ReadAllBytes(p))));
                        var described = WriteAssets(folder, assets);
                        record.Versions[i] = v with { Assets = described, AssetsHash = ClientModuleAssets.SetHash(described) };
                    }
                    catch (ClientModuleException e)
                    {
                        _log.LogWarning("Client module {Module} {Version}: assets not served from URLs ({Reason}).", record.Id, v.Version, e.Message);
                        record.Versions[i] = v with { Assets = [], AssetsHash = null };
                    }
                    count++;
                }
            if (count > 0) _log.LogInformation("Extracted the static files of {Count} client module versions.", count);
            return count;
        }, ct);
    }

    /// <summary>
    /// Reads again the versions that an older inspector read (<see cref="ClientModuleVersion.InspectorVersion"/>), from
    /// the files stored for them, and replaces what the inspector derives: routes, layouts, menu, contributions, dialogs,
    /// file handlers, layout details, platform version; and, for the active version, merges the settings the code declares into the
    /// record's settings (an admin's edits stay, see <see cref="ClientModuleSettingsMerge"/>). The files and the assets are not touched.
    /// A version whose files are missing, or whose files no longer give the same id and hash, is left as it is. Runs on
    /// start; idempotent. Returns how many versions were read again.
    /// </summary>
    public async Task<int> ReinspectStaleVersionsAsync(CancellationToken ct)
    {
        if (!List().Any(r => r.Versions.Any(v => v.InspectorVersion < ClientModuleInspector.CurrentVersion))) return 0;
        return await ChangeAsync(records =>
        {
            var count = 0;
            foreach (var record in records)
                for (var i = 0; i < record.Versions.Count; i++)
                {
                    var v = record.Versions[i];
                    if (v.InspectorVersion >= ClientModuleInspector.CurrentVersion) continue;
                    var folder = Path.Combine(_files, record.Id, v.Version);
                    var names = new[] { v.Primary }.Concat(v.ExtraAssemblies).Select(f => f.Name).ToList();
                    if (!names.All(n => File.Exists(Path.Combine(folder, n)))) continue;
                    try
                    {
                        var package = ClientModuleInspector.Reinspect(v.Kind,
                            [.. names.Select(n => new PackageFile(n, File.ReadAllBytes(Path.Combine(folder, n))))]);
                        if (!package.Id.Equals(record.Id, StringComparison.OrdinalIgnoreCase) || package.PackageHash != v.PackageHash)
                        {
                            _log.LogWarning("Client module {Module} {Version}: not read again, its stored files no longer match the record.", record.Id, v.Version);
                            continue;
                        }
                        if (record.ActiveVersion == v.Version)
                        {
                            record.Settings = Validate(ClientModuleSettingsMerge.Merge(record.Settings, record.DetectedSettings, package.Detected), record.Id);
                            record.DetectedSettings = package.Detected;
                        }
                        record.Versions[i] = v with
                        {
                            Routes = package.Routes,
                            Layouts = package.Layouts,
                            Menu = package.Menu,
                            Contributions = package.Contributions,
                            Dialogs = package.Dialogs,
                            FileHandlers = package.FileHandlers,
                            LayoutDetails = package.LayoutDetails,
                            PlatformVersion = package.PlatformVersion,
                            AssemblyName = package.AssemblyName ?? v.AssemblyName,
                            InspectorVersion = ClientModuleInspector.CurrentVersion
                        };
                        count++;
                    }
                    catch (ClientModuleException e)
                    {
                        _log.LogWarning("Client module {Module} {Version}: not read again ({Reason}).", record.Id, v.Version, e.Message);
                    }
                }
            if (count > 0) _log.LogInformation("Read again {Count} client module versions that an older inspector had read.", count);
            return count;
        }, ct);
    }

    /// <summary>Writes a version's assets to {folder}/assets (replacing what is there) and describes them.</summary>
    private static List<ClientModuleAsset> WriteAssets(string folder, IReadOnlyList<(string Path, byte[] Content)> assets)
    {
        var target = Path.Combine(folder, ClientModuleAssets.Folder);
        var staging = target + ".new-" + Guid.NewGuid().ToString("N")[..8];
        Directory.CreateDirectory(staging);
        foreach (var (path, content) in assets)
        {
            var file = Path.Combine(staging, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, content);
        }
        FolderSwap.Replace(staging, target);
        return assets.Select(a => ClientModuleAssets.Describe(a.Path, a.Content)).ToList();
    }

    /// <summary>Relative to the WebApi base address. The hash makes the URL change whenever the content does.</summary>
    private static string FileUrl(string id, string version, ClientModuleFile file) =>
        $"api/client-modules/files/{Uri.EscapeDataString(id)}/{Uri.EscapeDataString(version)}/{Uri.EscapeDataString(file.Name)}?sha256={file.Sha256}";

    /// <summary>A stored file the caller may download, or null (404: unknown, or not for this caller).</summary>
    public (string Path, ClientModuleFile File, bool Public)? ResolveFile(ClaimsPrincipal user, string? tenant, string id, string version, string name)
    {
        var record = Visible(user, tenant).FirstOrDefault(r => r.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        var stored = record?.Versions.FirstOrDefault(v => v.Version == version);
        var file = stored is null ? null : new[] { stored.Primary }.Concat(stored.ExtraAssemblies).FirstOrDefault(f => f.Name == name);
        if (record is null || file is null) return null;
        var path = VersionFolder(record.Id, version, file.Name);
        return File.Exists(path) ? (path, file, !record.Settings.RequiresAuth) : null;
    }

    // ================================================================ upload → install

    public async Task<ClientModuleUpload> UploadAsync(string fileName, Stream content, string? user, CancellationToken ct)
    {
        CleanExpiredUploads();
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, ct);
        if (buffer.Length > _options.MaxPackageMegabytes * 1024L * 1024L)
            throw new ClientModuleException($"The package is larger than {_options.MaxPackageMegabytes} MB.", 413);

        var package = ClientModuleInspector.Inspect(fileName, buffer.ToArray());
        var token = Guid.NewGuid().ToString("N");
        var folder = Path.Combine(_uploads, token);
        Directory.CreateDirectory(folder);
        foreach (var file in package.Files) await File.WriteAllBytesAsync(Path.Combine(folder, file.Name), file.Content, ct);

        var staged = new StagedUpload(Describe(package, token, Path.GetFileName(fileName)), package.PackageHash, package.AssemblyName);
        await File.WriteAllTextAsync(Path.Combine(folder, "upload.json"), JsonSerializer.Serialize(staged, Json), ct);
        return Refresh(staged);
    }

    public ClientModuleUpload GetUpload(string token) => Refresh(ReadStaged(token));

    public void DiscardUpload(string token)
    {
        ReadStaged(token);
        Directory.Delete(Path.Combine(_uploads, token), recursive: true);
    }

    public async Task<ClientModuleRecord> InstallAsync(string token, InstallClientModule request, string? user, CancellationToken ct)
    {
        var staged = ReadStaged(token);
        var folder = Path.Combine(_uploads, token);
        var files = new List<PackageFile>();
        foreach (var f in staged.Upload.Files) files.Add(new PackageFile(f.Name, await File.ReadAllBytesAsync(Path.Combine(folder, f.Name), ct)));
        var u = staged.Upload;
        var package = new InspectedPackage(u.Kind, u.Id, u.Version, u.Detected, files, u.Routes, u.Layouts, u.Menu, u.Warnings)
        {
            Contributions = u.Contributions,
            Dialogs = u.Dialogs,
            FileHandlers = u.FileHandlers,
            LayoutDetails = u.LayoutDetails,
            PlatformVersion = u.PlatformVersion,
            AssemblyName = staged.AssemblyName
        };
        if (package.PackageHash != staged.PackageHash) throw new ClientModuleException("The upload's files changed; upload the package again.", 409);

        var record = await ChangeAsync(records =>
        {
            // A module whose dependencies are not installed would be listed, then fail in every browser that loads it.
            var existing = records.FirstOrDefault(r => r.Id.Equals(package.Id, StringComparison.OrdinalIgnoreCase));
            var missing = MissingDependencies(records, request.Settings ?? existing?.Settings ?? package.Detected);
            if (missing.Count > 0)
                throw new ClientModuleException(
                    $"'{package.Id}' depends on {string.Join(", ", missing.Select(m => $"'{m}'"))}, which is not installed. Install it first, or remove it from the dependencies.", 409);
            return AddVersion(records, package, request.Settings, request.Activate, request.Replace, core: false, "upload", user);
        }, ct);
        Directory.Delete(folder, recursive: true);
        _log.LogInformation("Client module {Module} {Version} installed by {User}", record.Id, package.Version, user);
        return record;
    }

    private static ClientModuleUpload Describe(InspectedPackage package, string token, string fileName) =>
        new()
        {
            Token = token,
            FileName = fileName,
            Id = package.Id,
            Version = package.Version,
            Kind = package.Kind,
            Detected = package.Detected,
            Files = package.Files.Select(f => f.Describe()).ToList(),
            Routes = package.Routes,
            Layouts = package.Layouts,
            Menu = package.Menu,
            Contributions = package.Contributions,
            Dialogs = package.Dialogs,
            FileHandlers = package.FileHandlers,
            LayoutDetails = package.LayoutDetails,
            PlatformVersion = package.PlatformVersion,
            Warnings = package.Warnings,
            ExpiresAt = DateTimeOffset.UtcNow + UploadLifetime
        };

    /// <summary>The upload compared with the catalog as it is now.</summary>
    private ClientModuleUpload Refresh(StagedUpload staged)
    {
        var records = List();
        var existing = records.FirstOrDefault(r => r.Id.Equals(staged.Upload.Id, StringComparison.OrdinalIgnoreCase));
        var version = existing?.Versions.FirstOrDefault(v => v.Version == staged.Upload.Version);
        var missing = MissingDependencies(records, existing?.Settings ?? staged.Upload.Detected);
        return staged.Upload with
        {
            Warnings = missing.Count == 0
                ? staged.Upload.Warnings
                : [.. staged.Upload.Warnings, $"Depends on {string.Join(", ", missing)}, which is not installed: install it first."],
            Current = existing?.Settings,
            CurrentVersion = existing?.ActiveVersion,
            IsCore = existing?.Core ?? false,
            VersionExists = version is not null,
            SamePackage = version?.PackageHash == staged.PackageHash
        };
    }

    private StagedUpload ReadStaged(string token)
    {
        var file = Guid.TryParseExact(token, "N", out _) ? Path.Combine(_uploads, token, "upload.json") : null;
        if (file is null || !File.Exists(file)) throw new ClientModuleException($"There is no upload '{token}' (it may have expired).", 404);
        var staged = JsonSerializer.Deserialize<StagedUpload>(File.ReadAllText(file), Json)!;
        if (staged.Upload.ExpiresAt < DateTimeOffset.UtcNow) throw new ClientModuleException($"The upload '{token}' has expired; upload the package again.", 404);
        return staged;
    }

    private void CleanExpiredUploads()
    {
        foreach (var folder in Directory.EnumerateDirectories(_uploads))
            try
            {
                if (Directory.GetCreationTimeUtc(folder) < DateTime.UtcNow - UploadLifetime - TimeSpan.FromMinutes(5))
                    Directory.Delete(folder, recursive: true);
            }
            catch (IOException) { /* another replica is cleaning it */ }
    }

    /// <summary>An upload on disk; AssemblyName stays out of the API's upload description.</summary>
    private sealed record StagedUpload(ClientModuleUpload Upload, string PackageHash, string? AssemblyName = null);

    // ================================================================ admin changes

    public Task<ClientModuleRecord> UpdateSettingsAsync(string id, ClientModuleSettings settings, string? user, CancellationToken ct) =>
        ChangeAsync(records =>
        {
            var record = Find(records, id);
            record.Settings = Validate(settings, record.Id);
            return Touch(record, user);
        }, ct);

    public Task<ClientModuleRecord> SetEnabledAsync(string id, bool enabled, string? user, CancellationToken ct) =>
        ChangeAsync(records =>
        {
            var record = Find(records, id);
            record.Enabled = enabled;
            return Touch(record, user);
        }, ct);

    public Task<ClientModuleRecord> ActivateVersionAsync(string id, string version, string? user, CancellationToken ct) =>
        ChangeAsync(records =>
        {
            var record = Find(records, id);
            if (record.Versions.All(v => v.Version != version))
                throw new ClientModuleException($"Client module '{record.Id}' has no version {version}.", 404);
            record.ActiveVersion = version;
            return Touch(record, user);
        }, ct);

    public Task<ClientModuleRecord> DeleteVersionAsync(string id, string version, string? user, CancellationToken ct) =>
        ChangeAsync(records =>
        {
            var record = Find(records, id);
            var stored = record.Versions.FirstOrDefault(v => v.Version == version)
                         ?? throw new ClientModuleException($"Client module '{record.Id}' has no version {version}.", 404);
            if (record.ActiveVersion == version)
                throw new ClientModuleException($"Version {version} is the active one; activate another version first, or delete the module.", 409);
            record.Versions.Remove(stored);
            DeleteFolder(Path.Combine(_files, record.Id, version));
            return Touch(record, user);
        }, ct);

    public Task DeleteAsync(string id, CancellationToken ct) =>
        ChangeAsync(records =>
        {
            var record = Find(records, id);
            if (record.Core) throw new ClientModuleException($"'{record.Id}' is a core client module (shipped with the WebApi): disable it instead.", 409);
            var dependents = records.Where(r => r.Settings.Dependencies.Contains(record.Id, StringComparer.OrdinalIgnoreCase)).Select(r => r.Id).ToList();
            if (dependents.Count > 0)
                throw new ClientModuleException($"{string.Join(", ", dependents)} depend on '{record.Id}'; change or delete them first.", 409);
            records.Remove(record);
            DeleteFolder(Path.Combine(_files, record.Id));
            return record;
        }, ct);

    // ================================================================ seeding

    /// <summary>
    /// Installs the client modules shipped with the WebApi release: every .dll / .nupkg / .zip in the seed folder, and
    /// every sub-folder (its assemblies form one module, like a .zip). A seeded module is Core. When the shipped files
    /// change, the new content becomes the active version and the admin's settings are kept. Idempotent; runs on every replica.
    /// </summary>
    public async Task SeedAsync(CancellationToken ct)
    {
        var source = Path.GetFullPath(_options.SeedPath, AppContext.BaseDirectory);
        if (!Directory.Exists(source)) return;

        var packages = new List<InspectedPackage>();
        foreach (var path in Directory.EnumerateFileSystemEntries(source).Order(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                if (Directory.Exists(path)) packages.Add(ClientModuleInspector.InspectFolder(path));
                else if (Path.GetExtension(path).ToLowerInvariant() is ".dll" or ".nupkg" or ".zip")
                    packages.Add(ClientModuleInspector.Inspect(Path.GetFileName(path), await File.ReadAllBytesAsync(path, ct)));
            }
            catch (ClientModuleException e)
            {
                _log.LogWarning("Core client module {Path} skipped: {Reason}", path, e.Message);
            }
        }
        if (packages.Count == 0) return;

        await ChangeAsync(records =>
        {
            foreach (var package in packages)
            {
                var existing = records.FirstOrDefault(r => r.Id.Equals(package.Id, StringComparison.OrdinalIgnoreCase));
                if (existing is { Core: false })
                {
                    _log.LogWarning("Core client module {Module} not seeded: an uploaded module has that id.", package.Id);
                    continue;
                }
                if (existing?.Active?.PackageHash == package.PackageHash)
                {
                    // Same files; still make sure the dependencies they need are listed (see AddVersion).
                    var needed = package.Detected.Dependencies
                        .Where(d => !existing.Settings.Dependencies.Contains(d, StringComparer.OrdinalIgnoreCase)).ToList();
                    if (needed.Count > 0)
                        existing.Settings = existing.Settings with { Dependencies = [.. existing.Settings.Dependencies, .. needed] };
                    continue;
                }

                var record = AddVersion(records, package, settings: null, activate: true, replace: true, core: true, "seed", user: null);
                // Older shipped versions are not needed any more; uploaded ones stay for rollback.
                foreach (var old in record.Versions.Where(v => v.Source == "seed" && v.Version != record.ActiveVersion).ToList())
                {
                    record.Versions.Remove(old);
                    DeleteFolder(Path.Combine(_files, record.Id, old.Version));
                }
                _log.LogInformation("Seeded core client module {Module} {Version}", record.Id, record.ActiveVersion);
            }
            // A core module this release no longer ships (moved to its own repo, for example) keeps its files and
            // settings but becomes an ordinary module, so an admin can delete it or upload a newer version.
            foreach (var record in records.Where(r => r.Core && !packages.Any(p => p.Id.Equals(r.Id, StringComparison.OrdinalIgnoreCase))))
            {
                record.Core = false;
                _log.LogInformation("Client module {Module} is no longer shipped with the WebApi: kept as an ordinary module.", record.Id);
            }
            return true;
        }, ct);
    }

    /// <summary>
    /// Development only: installs the client modules named in <c>ClientModules:Local:{id}</c> (a .dll, .nupkg or .zip
    /// file, or a folder whose assemblies form one module) from a build output, like an upload, so a module repo's
    /// playground shows its UI without uploading it. Installed again when the files change, as the active version
    /// (same version: replaced); the admin's settings are kept. Dependencies among them are installed first.
    /// Runs on activation and, while the WebApi runs, after every rebuild (<see cref="LocalClientModuleWatcher"/>).
    /// Returns the ids of the modules installed again (their files changed).
    /// </summary>
    public async Task<IReadOnlyList<string>> SeedLocalAsync(CancellationToken ct)
    {
        if (!_environment.IsDevelopment())
        {
            if (_options.Local.Count > 0) _log.LogWarning("ClientModules:Local is ignored outside Development.");
            return [];
        }
        if (_options.Local.Count == 0) return [];

        var packages = new List<InspectedPackage>();
        foreach (var (id, configured) in _options.Local)
        {
            if (string.IsNullOrWhiteSpace(configured)) continue;
            var path = Path.GetFullPath(configured, _environment.ContentRootPath);
            try
            {
                var package = Directory.Exists(path) ? ClientModuleInspector.InspectFolder(path)
                    : File.Exists(path) ? ClientModuleInspector.Inspect(Path.GetFileName(path), await File.ReadAllBytesAsync(path, ct))
                    : null;
                if (package is null)
                {
                    _log.LogWarning("Local client module {Module}: {Path} does not exist (build the module first).", id, path);
                    continue;
                }
                if (!package.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
                    _log.LogWarning("Local client module {Module}: {Path} holds module {Actual}; installed under that id.", id, path, package.Id);
                packages.Add(package);
            }
            catch (ClientModuleException e)
            {
                _log.LogWarning("Local client module {Module} skipped: {Reason}", id, e.Message);
            }
        }
        if (packages.Count == 0) return [];

        // Dependencies first, so each module finds what it lists (a cycle keeps the configured order).
        var ordered = new List<InspectedPackage>();
        void Visit(InspectedPackage p, HashSet<string> path)
        {
            if (ordered.Contains(p) || !path.Add(p.Id)) return;
            foreach (var dependency in p.Detected.Dependencies)
                if (packages.FirstOrDefault(d => d.Id.Equals(dependency, StringComparison.OrdinalIgnoreCase)) is { } d) Visit(d, path);
            ordered.Add(p);
        }
        foreach (var package in packages) Visit(package, new HashSet<string>(StringComparer.OrdinalIgnoreCase));

        var installed = new List<string>();
        await ChangeAsync(records =>
        {
            foreach (var package in ordered)
            {
                var existing = records.FirstOrDefault(r => r.Id.Equals(package.Id, StringComparison.OrdinalIgnoreCase));
                if (existing is { Core: true })
                {
                    _log.LogWarning("Local client module {Module} not installed: a core module has that id.", package.Id);
                    continue;
                }
                if (existing?.Active?.PackageHash == package.PackageHash) continue;

                var record = AddVersion(records, package, settings: null, activate: true, replace: true, core: false, "local", user: null);
                var missing = MissingDependencies(records, record.Settings);
                if (missing.Count > 0)
                    _log.LogWarning("Local client module {Module} depends on {Missing}, which is not installed.", record.Id, string.Join(", ", missing));
                _log.LogInformation("Installed local client module {Module} {Version}", record.Id, record.ActiveVersion);
                installed.Add(record.Id);
            }
            return true;
        }, ct);
        return installed;
    }

    /// <summary>Development with <see cref="ClientModulesOptions.Local"/> set: rebuilds reload in the browsers.</summary>
    public bool LocalReloadEnabled => _environment.IsDevelopment() && _options.Local.Count > 0;

    /// <summary>The <see cref="ClientModulesOptions.Local"/> paths (files or folders), as full paths (Development only).</summary>
    public IReadOnlyList<string> LocalPaths() =>
        !_environment.IsDevelopment() ? []
        : _options.Local.Values.Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => Path.GetFullPath(p, _environment.ContentRootPath))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    // ================================================================ helpers

    private static List<string> MissingDependencies(IEnumerable<ClientModuleRecord> records, ClientModuleSettings settings) =>
        (settings.Dependencies ?? [])
            .Where(d => !records.Any(r => r.Id.Equals(d, StringComparison.OrdinalIgnoreCase)))
            .ToList();

    private ClientModuleRecord AddVersion(List<ClientModuleRecord> records, InspectedPackage package, ClientModuleSettings? settings,
        bool activate, bool replace, bool core, string source, string? user)
    {
        var now = DateTimeOffset.UtcNow;
        var record = records.FirstOrDefault(r => r.Id.Equals(package.Id, StringComparison.OrdinalIgnoreCase));
        if (record is { Core: true } && !core)
            throw new ClientModuleException($"'{record.Id}' is a core client module: it is updated with the WebApi release, not by upload.", 409);

        var existing = record?.Versions.FirstOrDefault(v => v.Version == package.Version);
        if (existing is not null && existing.PackageHash != package.PackageHash && !replace)
            throw new ClientModuleException(
                $"Version {package.Version} of '{package.Id}' is installed with other files. Raise the module's version, or install with replace = true.", 409);

        var (assets, assetsHash) = (existing?.Assets, existing?.AssetsHash);
        if (existing?.PackageHash != package.PackageHash)
        {
            // The static files, served from real URLs; a package over the limits keeps the client's in-memory path.
            IReadOnlyList<(string Path, byte[] Content)> extracted;
            try { extracted = ClientModuleAssets.Extract(package.Kind, package.Files.Select(f => (f.Name, f.Content))); }
            catch (ClientModuleException e)
            {
                _log.LogWarning("Client module {Module} {Version}: assets not served from URLs ({Reason}).", package.Id, package.Version, e.Message);
                extracted = [];
            }

            // Write the files next to the target, then swap folders: readers never see half a version.
            var target = Path.Combine(_files, package.Id, package.Version);
            var staging = target + ".new-" + Guid.NewGuid().ToString("N")[..8];
            Directory.CreateDirectory(staging);
            foreach (var file in package.Files) File.WriteAllBytes(Path.Combine(staging, file.Name), file.Content);
            var described = WriteAssets(staging, extracted);
            (assets, assetsHash) = (described, described.Count > 0 ? ClientModuleAssets.SetHash(described) : null);
            FolderSwap.Replace(staging, target);
        }

        var version = new ClientModuleVersion
        {
            Version = package.Version,
            Kind = package.Kind,
            Primary = package.Files[0].Describe(),
            ExtraAssemblies = package.Kind == ClientModuleKind.Dll ? package.Files.Skip(1).Select(f => f.Describe()).ToList() : [],
            PackageHash = package.PackageHash,
            Source = source,
            UploadedAt = existing?.PackageHash == package.PackageHash ? existing.UploadedAt : now,
            UploadedBy = existing?.PackageHash == package.PackageHash ? existing.UploadedBy : user,
            Routes = package.Routes,
            Layouts = package.Layouts,
            Menu = package.Menu,
            Contributions = package.Contributions,
            Dialogs = package.Dialogs,
            FileHandlers = package.FileHandlers,
            LayoutDetails = package.LayoutDetails,
            PlatformVersion = package.PlatformVersion,
            AssemblyName = package.AssemblyName,
            InspectorVersion = ClientModuleInspector.CurrentVersion,
            Assets = assets,
            AssetsHash = assetsHash
        };

        if (record is null)
        {
            record = new ClientModuleRecord
            {
                Id = package.Id,
                Settings = Validate(settings ?? package.Detected, package.Id),
                DetectedSettings = package.Detected,
                Core = core,
                ActiveVersion = package.Version,
                InstalledAt = now
            };
            records.Add(record);
        }
        else
        {
            if (settings is not null) record.Settings = Validate(settings, record.Id);
            else if (activate)
            {
                // What the new code declares (a release that needs another module, a new style) reaches the record; what an admin
                // edited stays (see ClientModuleSettingsMerge).
                record.Settings = Validate(ClientModuleSettingsMerge.Merge(record.Settings, record.DetectedSettings, package.Detected), record.Id);
            }
            if (activate)
            {
                record.ActiveVersion = package.Version;
                record.DetectedSettings = package.Detected;
            }
        }

        record.Versions.RemoveAll(v => v.Version == package.Version);
        record.Versions.Add(version);
        record.Versions.Sort((a, b) => b.UploadedAt.CompareTo(a.UploadedAt));
        return Touch(record, user);
    }

    private static ClientModuleSettings Validate(ClientModuleSettings settings, string id)
    {
        static IReadOnlyList<string> Clean(IReadOnlyList<string>? values) =>
            (values ?? []).Select(v => v.Trim()).Where(v => v.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        var dependencies = Clean(settings.Dependencies);
        if (dependencies.Contains(id, StringComparer.OrdinalIgnoreCase))
            throw new ClientModuleException("A module cannot depend on itself.");
        var prefixes = Clean(settings.RoutePrefixes).Select(p => p.Trim('/')).ToList();

        return settings with
        {
            Name = string.IsNullOrWhiteSpace(settings.Name) ? null : settings.Name.Trim(),
            Description = string.IsNullOrWhiteSpace(settings.Description) ? null : settings.Description.Trim(),
            RequiredRole = string.IsNullOrWhiteSpace(settings.RequiredRole) ? null : settings.RequiredRole.Trim(),
            Layout = string.IsNullOrWhiteSpace(settings.Layout) ? null : settings.Layout.Trim(),
            AvailableToRoles = Clean(settings.AvailableToRoles),
            AvailableToTenants = Clean(settings.AvailableToTenants),
            RoutePrefixes = prefixes,
            Dependencies = dependencies,
            Styles = Clean(settings.Styles),
            Scripts = Clean(settings.Scripts),
            Nav = (settings.Nav ?? []).Where(n => !string.IsNullOrWhiteSpace(n.Title) && !string.IsNullOrWhiteSpace(n.Href)).ToList()
        };
    }

    private static ClientModuleRecord Find(List<ClientModuleRecord> records, string id) =>
        records.FirstOrDefault(r => r.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
        ?? throw new ClientModuleException($"There is no client module '{id}'.", 404);

    private static ClientModuleRecord Touch(ClientModuleRecord record, string? user)
    {
        record.UpdatedAt = DateTimeOffset.UtcNow;
        record.UpdatedBy = user;
        return record;
    }

    private string VersionFolder(string id, string version, string file) => Path.Combine(_files, id, version, file);

    private static void DeleteFolder(string folder)
    {
        FolderSwap.Delete(folder);
    }

    /// <summary>Reads the records fresh, applies the change and saves, all under the lock.</summary>
    private async Task<T> ChangeAsync<T>(Func<List<ClientModuleRecord>, T> change, CancellationToken ct)
    {
        using var _ = await LockAsync(ct);
        var records = File.Exists(_records)
            ? JsonSerializer.Deserialize<List<ClientModuleRecord>>(await File.ReadAllTextAsync(_records, ct), Json) ?? []
            : [];
        var result = change(records);
        var temp = _records + ".tmp";
        await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(records.OrderBy(r => r.Id, StringComparer.OrdinalIgnoreCase).ToList(), Json), Encoding.UTF8, ct);
        File.Move(temp, _records, overwrite: true);
        _cache = null;
        return result;
    }

    private async Task<IDisposable> LockAsync(CancellationToken ct)
    {
        var lockPath = _records + ".lock";
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && attempt < 400) // ~10 s
            {
                await Task.Delay(25, ct);
            }
        }
    }
}
