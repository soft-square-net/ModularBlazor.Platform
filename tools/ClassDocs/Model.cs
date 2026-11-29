using System.Text.Json.Serialization;

namespace ClassDocs;

/// <summary>Settings read from <c>docs/class-docs.json</c>.</summary>
public sealed class Config
{
    /// <summary>The Astro site folder, relative to the Platform repo root.</summary>
    public string DocsRoot { get; set; } = "docs/astro-modular-blazor-docs/curved-chasm";

    /// <summary>Folder (inside <see cref="DocsRoot"/>) that receives the generated pages.</summary>
    public string ContentDir { get; set; } = "src/content/docs/classes";

    /// <summary>The generated Starlight sidebar group (inside <see cref="DocsRoot"/>).</summary>
    public string SidebarFile { get; set; } = "src/class-docs-sidebar.json";

    /// <summary>Folder of the per-repository indexes, relative to the Platform repo root.</summary>
    public string IndexDir { get; set; } = "tools/ClassDocs/index";

    /// <summary>The site path of the tree (the URL slug of <see cref="ContentDir"/>).</summary>
    public string UrlBase { get; set; } = "classes";

    public List<RepoConfig> Repos { get; set; } = [];
}

/// <summary>One repository of the workspace and the projects to document in it.</summary>
public sealed class RepoConfig
{
    public string Name { get; set; } = "";
    public string Slug { get; set; } = "";

    /// <summary>Checkout folder, relative to the Platform repo root (overridable with <c>--root Name=path</c>).</summary>
    public string Root { get; set; } = ".";

    public string Github { get; set; } = "";
    public string Branch { get; set; } = "main";

    /// <summary>Glob patterns (relative to <see cref="Root"/>) of the .csproj files to document.</summary>
    public List<string> Include { get; set; } = [];
    public List<string> Exclude { get; set; } = [];

    /// <summary>
    /// MSBuild global properties for loading the projects; <c>{platform}</c> in a value is the Platform repo root
    /// (for example <c>"PlatformRoot": "{platform}/"</c> for projects that build against a Platform checkout).
    /// </summary>
    public Dictionary<string, string> Properties { get; set; } = [];
}

// ---------- Index: what other runs need to link to and from a repository (committed) ----------

public sealed class RepoIndex
{
    public string Repo { get; set; } = "";
    public string Slug { get; set; } = "";
    public List<TypeEntry> Types { get; set; } = [];
    public List<MemberEntry> Members { get; set; } = [];

    /// <summary>Outgoing references: unit id → ids of the code units it uses.</summary>
    public SortedDictionary<string, List<string>> Refs { get; set; } = new(StringComparer.Ordinal);
}

public sealed class TypeEntry
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Project { get; set; } = "";
    public string Namespace { get; set; } = "";

    /// <summary>Page path below the tree root, for example <c>platform/webapi/webapi-tenancy/tenantresolver</c>.</summary>
    public string Path { get; set; } = "";

    /// <summary>Whether the type has a <c>///</c> summary (coverage on the overview page).</summary>
    public bool Documented { get; set; }
}

public sealed class MemberEntry
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    public string TypeId { get; set; } = "";
    public string Anchor { get; set; } = "";
    public bool Documented { get; set; }
}

// ---------- Full model of the repositories analysed in this run (in memory only) ----------

public sealed class RepoModel
{
    public required RepoConfig Repo { get; init; }
    public List<TypeDoc> Types { get; } = [];

    /// <summary>Display names of symbols that are not documented code units (framework, NuGet).</summary>
    public Dictionary<string, string> ExternalNames { get; } = new(StringComparer.Ordinal);

    /// <summary>For a member id of an undocumented symbol: the id of its containing type.</summary>
    public Dictionary<string, string> ExternalTypeOf { get; } = new(StringComparer.Ordinal);
}

public sealed class SourcePart
{
    public string File { get; set; } = "";   // repo-relative, forward slashes
    public int StartLine { get; set; }
    public int EndLine { get; set; }
    public string Code { get; set; } = "";

    /// <summary>The code block's language: <c>csharp</c>, or <c>razor</c> for a component's .razor file.</summary>
    public string Language { get; set; } = "csharp";
}

public abstract class UnitDoc
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Signature { get; set; } = "";
    public string? DocXml { get; set; }
    public string? DocInheritedFrom { get; set; }
    public string? CodeComment { get; set; }
    public List<SourcePart> Sources { get; } = [];
    public HashSet<string> Uses { get; } = new(StringComparer.Ordinal);
}

public sealed class TypeDoc : UnitDoc
{
    public string Project { get; set; } = "";
    public string Namespace { get; set; } = "";
    public string Accessibility { get; set; } = "";
    public string Path { get; set; } = "";
    public string? BaseTypeId { get; set; }
    public List<string> InterfaceIds { get; } = [];
    public List<MemberDoc> Members { get; } = [];
}

public sealed class MemberDoc : UnitDoc
{
    public string Anchor { get; set; } = "";
    public string Accessibility { get; set; } = "";
    public bool IsStatic { get; set; }

    /// <summary>The members group the member is listed under (Constructors, Properties, ...).</summary>
    public string Group { get; set; } = "";
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    ReadCommentHandling = System.Text.Json.JsonCommentHandling.Skip, AllowTrailingCommas = true)]
[JsonSerializable(typeof(Config))]
[JsonSerializable(typeof(RepoIndex))]
internal partial class JsonCtx : JsonSerializerContext;
