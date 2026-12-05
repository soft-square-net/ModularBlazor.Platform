using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using ClassDocs;
using Microsoft.Build.Locator;

// ClassDocs — generates the "App Classes Structure" tree of the Astro docs.
//
//   dotnet run --project tools/ClassDocs -- [--config docs/class-docs.json] [--repo Name]... [--root Name=path]... [--no-restore]
//
// Each run analyses the requested repositories (all configured ones by default), writes their pages and
// their index (tools/ClassDocs/index/<slug>.json), and rebuilds the overview page and the sidebar from all
// indexes. Links to and from repositories that were not analysed come from their committed index.

MSBuildLocator.RegisterDefaults();

var configPath = "docs/class-docs.json";
var onlyRepos = new List<string>();
var roots = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
var restore = true;
for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--config": configPath = args[++i]; break;
        case "--repo": onlyRepos.Add(args[++i]); break;
        case "--root":
            var pair = args[++i].Split('=', 2);
            roots[pair[0]] = pair[1];
            break;
        case "--no-restore": restore = false; break;
        default: Console.Error.WriteLine("Unknown argument " + args[i]); return 2;
    }
}

configPath = Path.GetFullPath(configPath);
var platformRoot = Path.GetDirectoryName(Path.GetDirectoryName(configPath))!; // <platform>/docs/class-docs.json
var config = JsonSerializer.Deserialize(File.ReadAllText(configPath), JsonCtx.Default.Config)!;
var docsRoot = Path.GetFullPath(Path.Combine(platformRoot, config.DocsRoot));
var contentDir = Path.Combine(docsRoot, config.ContentDir.Replace('/', Path.DirectorySeparatorChar));
var indexDir = Path.GetFullPath(Path.Combine(platformRoot, config.IndexDir));
Directory.CreateDirectory(indexDir);

var selected = config.Repos.Where(r => onlyRepos.Count == 0 || onlyRepos.Contains(r.Name, StringComparer.OrdinalIgnoreCase)).ToList();
if (selected.Count == 0) { Console.Error.WriteLine("No configured repository matches --repo."); return 2; }

var models = new List<RepoModel>();
foreach (var repo in selected)
{
    var root = Path.GetFullPath(Path.Combine(platformRoot, roots.GetValueOrDefault(repo.Name) ?? repo.Root));
    Console.WriteLine($"{repo.Name}: {root}");
    if (!Directory.Exists(root)) { Console.Error.WriteLine("  checkout not found, skipped"); continue; }

    var projects = FindProjects(root, repo);
    Console.WriteLine($"  {projects.Count} projects");
    if (restore)
    {
        var properties = string.Concat(repo.Properties.Select(p =>
            $" \"-p:{p.Key}={p.Value.Replace("{platform}", platformRoot.Replace('\\', '/').TrimEnd('/'))}\""));
        foreach (var project in projects)
            Run("dotnet", $"restore \"{project}\" --nologo -v q{properties}");
    }

    var model = await new Analyzer(repo, root, platformRoot, Console.WriteLine).AnalyzeAsync(projects);
    AssignPaths(model);
    models.Add(model);
    var index = ToIndex(model);
    File.WriteAllText(Path.Combine(indexDir, repo.Slug + ".json"), JsonSerializer.Serialize(index, JsonCtx.Default.RepoIndex) + "\n");
    Console.WriteLine($"  {model.Types.Count} types, {model.Types.Sum(t => t.Members.Count)} members");
}

// All indexes: the ones just written plus those committed for the other repositories.
var indexes = Directory.EnumerateFiles(indexDir, "*.json")
    .Select(f => JsonSerializer.Deserialize(File.ReadAllText(f), JsonCtx.Default.RepoIndex)!)
    .Where(i => config.Repos.Any(r => r.Slug == i.Slug))
    .ToList();

var renderer = new Renderer(config, indexes, models);
foreach (var model in models) renderer.WriteRepo(model, contentDir);
renderer.WriteOverview(contentDir, docsRoot);
renderer.WriteSidebar(Path.Combine(docsRoot, config.SidebarFile.Replace('/', Path.DirectorySeparatorChar)));
Console.WriteLine($"Pages written to {contentDir}");
return 0;

static List<string> FindProjects(string root, RepoConfig repo)
{
    static Regex Glob(string pattern) => new("^" + Regex.Escape(pattern.Replace('\\', '/'))
        .Replace(@"\*\*/", "(.*/)?").Replace(@"\*\*", ".*").Replace(@"\*", "[^/]*").Replace(@"\?", "[^/]") + "$", RegexOptions.IgnoreCase);
    var include = repo.Include.Select(Glob).ToList();
    var exclude = repo.Exclude.Select(Glob).ToList();
    var skipDirs = new[] { "/bin/", "/obj/", "/node_modules/", "/.git/", "/.claude/" };
    return Directory.EnumerateFiles(root, "*.csproj", SearchOption.AllDirectories)
        .Select(f => (Full: f, Rel: Path.GetRelativePath(root, f).Replace('\\', '/')))
        .Where(f => !skipDirs.Any(d => ("/" + f.Rel).Contains(d, StringComparison.OrdinalIgnoreCase)))
        .Where(f => include.Any(g => g.IsMatch(f.Rel)) && !exclude.Any(g => g.IsMatch(f.Rel)))
        .Select(f => f.Full).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
}

static void AssignPaths(RepoModel model)
{
    var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach (var type in model.Types.OrderBy(t => t.Label, StringComparer.Ordinal))
    {
        var folder = $"{model.Repo.Slug}/{Slug.Of(type.Project)}/{NamespaceFolder(type.Project, Names.ShortNamespace(type.Namespace))}";
        var path = $"{folder}/{Slug.Of(type.Label)}";
        for (var n = 2; !used.Add(path); n++) path = $"{folder}/{Slug.Of(type.Label)}-{n}";
        type.Path = path;
    }
}

// The namespace folder below its project folder: without the project's own name where it starts with it.
static string NamespaceFolder(string project, string ns)
{
    if (string.Equals(ns, project, StringComparison.OrdinalIgnoreCase)) return "root";
    return Slug.Of(ns.StartsWith(project + ".", StringComparison.OrdinalIgnoreCase) ? ns[(project.Length + 1)..] : ns);
}

static RepoIndex ToIndex(RepoModel model)
{
    var index = new RepoIndex { Repo = model.Repo.Name, Slug = model.Repo.Slug };
    foreach (var t in model.Types.OrderBy(t => t.Path, StringComparer.Ordinal))
    {
        index.Types.Add(new TypeEntry { Id = t.Id, Label = t.Label, Kind = t.Kind, Project = t.Project, Namespace = t.Namespace, Path = t.Path, Documented = HasDocs(t) });
        foreach (var m in t.Members)
            index.Members.Add(new MemberEntry { Id = m.Id, Label = m.Label, TypeId = t.Id, Anchor = m.Anchor, Documented = HasDocs(m) });
        foreach (var unit in t.Members.Cast<UnitDoc>().Prepend(t))
            if (unit.Uses.Count > 0) index.Refs[unit.Id] = unit.Uses.OrderBy(u => u, StringComparer.Ordinal).ToList();
    }
    return index;

    static bool HasDocs(UnitDoc u) => u.DocXml is not null && u.DocXml.Contains("<summary", StringComparison.Ordinal);
}

static void Run(string file, string arguments)
{
    using var process = Process.Start(new ProcessStartInfo(file, arguments) { UseShellExecute = false })!;
    process.WaitForExit();
    if (process.ExitCode != 0) Console.Error.WriteLine($"  ! {file} {arguments} exited with {process.ExitCode}");
}

public static class Names
{
    /// <summary>A namespace without the common <c>soft.square.net.</c> prefix (labels and folder names).</summary>
    public static string ShortNamespace(string ns) =>
        ns.StartsWith("soft.square.net.", StringComparison.Ordinal) ? ns["soft.square.net.".Length..] : ns;
}
