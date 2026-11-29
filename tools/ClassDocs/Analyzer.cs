using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.MSBuild;

namespace ClassDocs;

/// <summary>
/// Loads a repository's projects with Roslyn and turns every type declared in their sources into a
/// <see cref="TypeDoc"/>: XML doc comments, source text and the symbols each type and member uses.
/// </summary>
public sealed class Analyzer(RepoConfig repo, string repoRoot, string platformRoot, Action<string> log)
{
    private static readonly SymbolDisplayFormat TypeLabelFormat = new(
        globalNamespaceStyle: SymbolDisplayGlobalNamespaceStyle.Omitted,
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypes,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes);

    private static readonly SymbolDisplayFormat FullTypeFormat = new(
        globalNamespaceStyle: SymbolDisplayGlobalNamespaceStyle.Omitted,
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes);

    private static readonly SymbolDisplayFormat MemberLabelFormat = new(
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameOnly,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
        memberOptions: SymbolDisplayMemberOptions.IncludeParameters,
        parameterOptions: SymbolDisplayParameterOptions.IncludeType | SymbolDisplayParameterOptions.IncludeParamsRefOut,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes);

    private static readonly SymbolDisplayFormat SignatureFormat = new(
        globalNamespaceStyle: SymbolDisplayGlobalNamespaceStyle.Omitted,
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypes,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters | SymbolDisplayGenericsOptions.IncludeTypeConstraints | SymbolDisplayGenericsOptions.IncludeVariance,
        memberOptions: SymbolDisplayMemberOptions.IncludeParameters | SymbolDisplayMemberOptions.IncludeType | SymbolDisplayMemberOptions.IncludeModifiers
            | SymbolDisplayMemberOptions.IncludeAccessibility | SymbolDisplayMemberOptions.IncludeRef | SymbolDisplayMemberOptions.IncludeConstantValue,
        kindOptions: SymbolDisplayKindOptions.IncludeMemberKeyword | SymbolDisplayKindOptions.IncludeTypeKeyword,
        propertyStyle: SymbolDisplayPropertyStyle.ShowReadWriteDescriptor,
        parameterOptions: SymbolDisplayParameterOptions.IncludeType | SymbolDisplayParameterOptions.IncludeName | SymbolDisplayParameterOptions.IncludeDefaultValue
            | SymbolDisplayParameterOptions.IncludeParamsRefOut | SymbolDisplayParameterOptions.IncludeExtensionThis,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes | SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers
            | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    private readonly Dictionary<SyntaxTree, SemanticModel> _models = [];

    public async Task<RepoModel> AnalyzeAsync(IReadOnlyList<string> projectFiles)
    {
        var model = new RepoModel { Repo = repo };
        var properties = new Dictionary<string, string> { ["Configuration"] = "Debug" };
        foreach (var (key, value) in repo.Properties)
            properties[key] = value.Replace("{platform}", platformRoot.Replace('\\', '/').TrimEnd('/'));
        using var workspace = MSBuildWorkspace.Create(properties);
#pragma warning disable CS0618 // WorkspaceFailed is the simplest way to surface load problems.
        workspace.WorkspaceFailed += (_, e) =>
        {
            if (e.Diagnostic.Kind == WorkspaceDiagnosticKind.Failure) log("    ! " + e.Diagnostic.Message);
        };
#pragma warning restore CS0618

        foreach (var file in projectFiles)
        {
            log($"  loading {Rel(file)}");
            if (workspace.CurrentSolution.Projects.Any(p => SamePath(p.FilePath, file))) continue;
            await workspace.OpenProjectAsync(file);
        }

        // Doc comments are only parsed when the compiler is asked to; force it for every project.
        var solution = workspace.CurrentSolution;
        foreach (var p in solution.Projects)
            if (p.ParseOptions is CSharpParseOptions po && po.DocumentationMode < DocumentationMode.Parse)
                solution = solution.WithProjectParseOptions(p.Id, po.WithDocumentationMode(DocumentationMode.Parse));

        var targets = projectFiles
            .Select(f => solution.Projects.FirstOrDefault(p => SamePath(p.FilePath, f)))
            .Where(p => p is not null).Cast<Project>().ToList();

        var types = new List<(INamedTypeSymbol Symbol, TypeDoc Doc, Compilation Compilation)>();
        foreach (var project in targets)
        {
            var compilation = await project.GetCompilationAsync() ?? throw new InvalidOperationException("No compilation for " + project.Name);
            var projectDir = Path.GetDirectoryName(project.FilePath!)!;
            var projectName = Path.GetFileNameWithoutExtension(project.FilePath!);
            var errors = compilation.GetDiagnostics().Count(d => d.Severity == DiagnosticSeverity.Error);
            var generated = compilation.SyntaxTrees.Count(t => RazorFile(t) is not null);
            log($"  {projectName}: {(errors == 0 ? "compiles" : errors + " compile errors (cross references may be incomplete)")}"
                + (generated > 0 ? $", {generated} Razor components" : ""));
            foreach (var error in compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Take(3))
                log("    " + error);

            foreach (var type in AllTypes(compilation.Assembly.GlobalNamespace))
            {
                if (!OwnLocations(type, projectDir).Any()) continue;
                var doc = CreateType(type, projectName, projectDir);
                types.Add((type, doc, compilation));
                model.Types.Add(doc);
            }
        }

        // Second pass: references, now that every documented unit is known.
        var documented = new HashSet<string>(model.Types.SelectMany(t => t.Members.Select(m => m.Id).Prepend(t.Id)), StringComparer.Ordinal);
        foreach (var (symbol, doc, compilation) in types)
            CollectReferences(symbol, doc, compilation, documented, model);

        return model;
    }

    private TypeDoc CreateType(INamedTypeSymbol type, string project, string projectDir)
    {
        var ns = type.ContainingNamespace is { IsGlobalNamespace: false } n ? n.ToDisplayString() : "(global)";
        var doc = new TypeDoc
        {
            Id = type.GetDocumentationCommentId()!,
            Label = type.ToDisplayString(TypeLabelFormat),
            Kind = TypeKind(type),
            Accessibility = Accessibility(type.DeclaredAccessibility),
            Signature = type.ToDisplayString(SignatureFormat),
            Project = project,
            Namespace = ns,
            BaseTypeId = type.BaseType is { SpecialType: SpecialType.None } bt && type.TypeKind == Microsoft.CodeAnalysis.TypeKind.Class
                ? bt.OriginalDefinition.GetDocumentationCommentId() : null,
        };
        doc.InterfaceIds.AddRange(type.Interfaces.Select(i => i.OriginalDefinition.GetDocumentationCommentId()!).Where(i => i is not null));
        FillDocs(doc, type);

        foreach (var reference in type.DeclaringSyntaxReferences)
        {
            var file = TypeFile(reference.SyntaxTree);
            if (file is null || !IsOwnFile(file, projectDir)) continue;
            if (!IsRazor(file)) doc.Sources.Add(Source(reference.GetSyntax()));
            else if (doc.Sources.All(s => s.File != Rel(file)))
            {
                var whole = WholeFile(file); // a component: its .razor file
                doc.Sources.Add(whole);
                // Fallback text: the first paragraph of the component's first @* ... *@ comment.
                var comment = System.Text.RegularExpressions.Regex.Match(whole.Code, @"@\*(.*?)\*@", System.Text.RegularExpressions.RegexOptions.Singleline);
                if (doc.CodeComment is null && comment.Success
                    && comment.Groups[1].Value.Trim().Split("\n\n")[0] is { Length: > 0 } first && !first.Contains("──") && !first.Contains("--"))
                    doc.CodeComment = System.Text.RegularExpressions.Regex.Replace(first, @"\s+", " ").Trim();
            }
        }

        var anchors = new HashSet<string>(StringComparer.Ordinal);
        foreach (var member in type.GetMembers())
        {
            if (!IsDocumentedMember(member) || !OwnLocations(member, projectDir).Any()) continue;
            var label = member.ToDisplayString(MemberLabelFormat);
            if (member is IMethodSymbol { MethodKind: MethodKind.StaticConstructor }) label = "static " + label;
            var md = new MemberDoc
            {
                Id = member.GetDocumentationCommentId()!,
                Label = label,
                Kind = MemberKind(member),
                Group = MemberGroup(member),
                Signature = member.ToDisplayString(SignatureFormat),
                Accessibility = Accessibility(member.DeclaredAccessibility),
                IsStatic = member.IsStatic,
                Anchor = Unique(anchors, "m-" + Slug.Of(label)),
            };
            FillDocs(md, member);
            foreach (var reference in member.DeclaringSyntaxReferences)
            {
                var node = MemberSourceNode(reference.GetSyntax());
                var file = MemberFile(node.GetLocation());
                if (file is null && RazorFile(reference.SyntaxTree) is not null)
                {
                    // @inject and similar: the declaration itself is not mapped, its name is.
                    var name = member.Locations.FirstOrDefault(l => l.SourceTree == reference.SyntaxTree);
                    if (name is not null && MemberFile(name) is { } razor && IsOwnFile(razor, projectDir))
                        md.Sources.Add(MappedSource(name.SourceTree!.GetRoot().FindNode(name.SourceSpan), razor));
                    continue;
                }
                if (file is null || !IsOwnFile(file, projectDir)) continue;
                md.Sources.Add(IsRazor(file) ? MappedSource(node, file) : Source(node));
            }
            doc.Members.Add(md);
        }

        return doc;
    }

    // ---------- doc comments ----------

    private static void FillDocs(UnitDoc doc, ISymbol symbol)
    {
        var xml = symbol.GetDocumentationCommentXml(expandIncludes: true);
        if (!string.IsNullOrWhiteSpace(xml) && xml.Contains("<inheritdoc", StringComparison.Ordinal))
        {
            var from = InheritedDocSource(symbol);
            if (from is not null)
            {
                xml = from.GetDocumentationCommentXml(expandIncludes: true);
                doc.DocInheritedFrom = from.GetDocumentationCommentId();
            }
        }
        doc.DocXml = string.IsNullOrWhiteSpace(xml) ? null : xml;

        // Fallback: plain // comments written right above the declaration.
        var syntax = symbol.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax();
        if (syntax is VariableDeclaratorSyntax { Parent.Parent: { } field }) syntax = field;
        if (syntax is null) return;
        var lines = new List<string>();
        foreach (var trivia in syntax.GetLeadingTrivia().Reverse())
        {
            if (trivia.IsKind(SyntaxKind.SingleLineCommentTrivia)) lines.Insert(0, trivia.ToString().TrimStart('/').Trim());
            else if (trivia.IsKind(SyntaxKind.WhitespaceTrivia) || trivia.IsKind(SyntaxKind.EndOfLineTrivia)) continue;
            else break;
        }
        if (lines.Count > 0) doc.CodeComment = string.Join(" ", lines);
    }

    private static ISymbol? InheritedDocSource(ISymbol symbol)
    {
        IEnumerable<ISymbol> candidates = symbol switch
        {
            INamedTypeSymbol t => new ISymbol?[] { t.BaseType }.Concat(t.Interfaces).OfType<ISymbol>(),
            IMethodSymbol { OverriddenMethod: { } o } => [o],
            IPropertySymbol { OverriddenProperty: { } o } => [o],
            IEventSymbol { OverriddenEvent: { } o } => [o],
            _ => symbol.ContainingType.AllInterfaces.SelectMany(i => i.GetMembers())
                .Where(m => SymbolEqualityComparer.Default.Equals(symbol.ContainingType.FindImplementationForInterfaceMember(m), symbol)),
        };
        foreach (var candidate in candidates)
        {
            var xml = candidate.GetDocumentationCommentXml();
            if (string.IsNullOrWhiteSpace(xml)) continue;
            return xml.Contains("<inheritdoc", StringComparison.Ordinal) ? InheritedDocSource(candidate) ?? candidate : candidate;
        }
        return null;
    }

    // ---------- references ----------

    private void CollectReferences(INamedTypeSymbol type, TypeDoc doc, Compilation compilation, HashSet<string> documented, RepoModel model)
    {
        // Type level: base list, attributes, constraints, record parameters.
        foreach (var reference in type.DeclaringSyntaxReferences)
        {
            if (!compilation.ContainsSyntaxTree(reference.SyntaxTree)) continue;
            var node = reference.GetSyntax();
            IEnumerable<SyntaxNode> parts = node switch
            {
                // A component's generated class: its markup (components, services, parameters) is code there too.
                _ when RazorFile(reference.SyntaxTree) is not null => [node],
                TypeDeclarationSyntax t => t.AttributeLists.Cast<SyntaxNode>()
                    .Concat(t.BaseList is null ? [] : [t.BaseList])
                    .Concat(t.ConstraintClauses)
                    .Concat(t.ParameterList is null ? [] : [t.ParameterList]),
                EnumDeclarationSyntax e => e.AttributeLists.Cast<SyntaxNode>().Concat(e.BaseList is null ? [] : [e.BaseList]),
                _ => [node],
            };
            foreach (var part in parts) AddUses(doc, doc.Id, part, compilation, documented, model);
        }

        foreach (var member in doc.Members)
        {
            var symbol = type.GetMembers().FirstOrDefault(m => m.GetDocumentationCommentId() == member.Id);
            if (symbol is null) continue;
            foreach (var reference in symbol.DeclaringSyntaxReferences)
            {
                if (!compilation.ContainsSyntaxTree(reference.SyntaxTree)) continue;
                var node = reference.GetSyntax();
                if (node is TypeDeclarationSyntax t) node = (SyntaxNode?)t.ParameterList ?? t; // primary constructor
                if (node is VariableDeclaratorSyntax { Parent.Parent: { } field }) node = field;
                AddUses(member, doc.Id, node, compilation, documented, model);
            }
        }
    }

    private void AddUses(UnitDoc unit, string ownTypeId, SyntaxNode root, Compilation compilation, HashSet<string> documented, RepoModel model)
    {
        if (!_models.TryGetValue(root.SyntaxTree, out var semantic))
            _models[root.SyntaxTree] = semantic = compilation.GetSemanticModel(root.SyntaxTree);

        foreach (var node in root.DescendantNodesAndSelf())
        {
            if (node is not (SimpleNameSyntax or BaseObjectCreationExpressionSyntax)) continue;
            var info = semantic.GetSymbolInfo(node);
            var symbol = Normalize(info.Symbol ?? info.CandidateSymbols.FirstOrDefault());
            if (symbol is null) continue;
            var id = symbol.GetDocumentationCommentId();
            if (id is null || id == unit.Id) continue;

            if (!documented.Contains(id))
            {
                var containing = symbol as INamedTypeSymbol ?? symbol.ContainingType;
                if (containing is null || containing.SpecialType != SpecialType.None || containing.OriginalDefinition.IsTupleType) continue;
                var typeId = containing.OriginalDefinition.GetDocumentationCommentId();
                if (typeId is null) continue;
                model.ExternalNames.TryAdd(typeId, containing.OriginalDefinition.ToDisplayString(FullTypeFormat));
                if (!ReferenceEquals(containing, symbol)) model.ExternalTypeOf.TryAdd(id, typeId);
                if (typeId == ownTypeId) continue;
            }
            unit.Uses.Add(id);
        }
    }

    private static ISymbol? Normalize(ISymbol? symbol)
    {
        switch (symbol)
        {
            case null or ILocalSymbol or IParameterSymbol or IRangeVariableSymbol or ILabelSymbol or IDiscardSymbol
                or INamespaceSymbol or ITypeParameterSymbol or IPreprocessingSymbol or IDynamicTypeSymbol:
                return null;
            case IAliasSymbol alias:
                return Normalize(alias.Target);
            case IArrayTypeSymbol array:
                return Normalize(array.ElementType);
            case IMethodSymbol method:
                if (method.MethodKind is MethodKind.LocalFunction or MethodKind.AnonymousFunction) return null;
                if (method.ReducedFrom is not null) method = method.ReducedFrom;
                if (method.AssociatedSymbol is not null && method.MethodKind is MethodKind.PropertyGet or MethodKind.PropertySet
                        or MethodKind.EventAdd or MethodKind.EventRemove or MethodKind.EventRaise)
                    return method.AssociatedSymbol.OriginalDefinition;
                return method.OriginalDefinition;
            case IFieldSymbol { AssociatedSymbol: { } associated }:
                return associated.OriginalDefinition;
            case INamedTypeSymbol named:
                if (named.IsTupleType || named.IsAnonymousType) return null;
                return named.OriginalDefinition;
            default:
                return symbol.OriginalDefinition;
        }
    }

    // ---------- helpers ----------

    private static IEnumerable<INamedTypeSymbol> AllTypes(INamespaceSymbol ns)
    {
        foreach (var type in ns.GetTypeMembers())
            foreach (var t in WithNested(type)) yield return t;
        foreach (var child in ns.GetNamespaceMembers())
            foreach (var t in AllTypes(child)) yield return t;
    }

    private static IEnumerable<INamedTypeSymbol> WithNested(INamedTypeSymbol type)
    {
        yield return type;
        foreach (var nested in type.GetTypeMembers())
            foreach (var t in WithNested(nested)) yield return t;
    }

    private static bool IsDocumentedMember(ISymbol member) => member switch
    {
        INamedTypeSymbol => false, // nested types get their own page
        _ when member.IsImplicitlyDeclared => false,
        IMethodSymbol m => m.MethodKind is not (MethodKind.PropertyGet or MethodKind.PropertySet or MethodKind.EventAdd
            or MethodKind.EventRemove or MethodKind.EventRaise),
        IFieldSymbol f => f.AssociatedSymbol is null,
        IPropertySymbol or IEventSymbol => true,
        _ => false,
    } && member.GetDocumentationCommentId() is not null;

    private IEnumerable<Location> OwnLocations(ISymbol symbol, string projectDir) =>
        symbol.Locations.Where(l => l.IsInSource
            && (symbol is INamedTypeSymbol ? TypeFile(l.SourceTree!) : MemberFile(l)) is { } file && IsOwnFile(file, projectDir));

    // ---------- Razor components ----------
    // A component's class is generated by the Razor source generator: its tree has no file on disk, but names the
    // .razor file in its "#pragma checksum" line, and members written in @code map back to it through #line.

    private readonly Dictionary<SyntaxTree, string?> _razorFiles = [];

    private static bool IsRazor(string file) => file.EndsWith(".razor", StringComparison.OrdinalIgnoreCase);

    /// <summary>The .razor file a generated tree was produced from, or null.</summary>
    private string? RazorFile(SyntaxTree tree)
    {
        if (_razorFiles.TryGetValue(tree, out var cached)) return cached;
        string? result = null;
        if (!File.Exists(tree.FilePath))
        {
            var match = System.Text.RegularExpressions.Regex.Match(tree.GetText().ToString(), "#pragma checksum \"([^\"]+\\.razor)\"");
            if (match.Success && File.Exists(match.Groups[1].Value)) result = Path.GetFullPath(match.Groups[1].Value);
        }
        return _razorFiles[tree] = result;
    }

    /// <summary>The file a type is written in: its .cs file, or the .razor file of a component.</summary>
    private string? TypeFile(SyntaxTree tree) => File.Exists(tree.FilePath) ? tree.FilePath : RazorFile(tree);

    /// <summary>The file a member is written in: its .cs file, or the .razor file when it is declared in @code (or @inject).</summary>
    private string? MemberFile(Location location)
    {
        var tree = location.SourceTree!;
        if (File.Exists(tree.FilePath)) return tree.FilePath;
        if (RazorFile(tree) is not { } razor) return null;
        var mapped = location.GetMappedLineSpan();
        return mapped.HasMappedPath && File.Exists(mapped.Path) && string.Equals(Path.GetFullPath(mapped.Path), razor, StringComparison.OrdinalIgnoreCase)
            ? razor : null;
    }

    private SourcePart WholeFile(string file)
    {
        var text = File.ReadAllText(file).Replace("\r\n", "\n").TrimEnd();
        return new SourcePart { File = Rel(file), StartLine = 1, EndLine = text.Count(c => c == '\n') + 1, Code = text, Language = "razor" };
    }

    private SourcePart MappedSource(SyntaxNode node, string file)
    {
        var span = node.SyntaxTree.GetMappedLineSpan(node.Span);
        var lines = File.ReadAllText(file).Replace("\r\n", "\n").Split('\n');
        var start = Math.Clamp(span.StartLinePosition.Line, 0, lines.Length - 1);
        var end = Math.Clamp(Math.Max(span.EndLinePosition.Line, start), start, lines.Length - 1);
        var slice = lines[start..(end + 1)];
        var indent = slice[0].Length - slice[0].TrimStart().Length;
        return new SourcePart
        {
            File = Rel(file),
            StartLine = start + 1,
            EndLine = end + 1,
            Code = string.Join("\n", slice.Select(l => l.Length >= indent && l[..indent].Trim().Length == 0 ? l[indent..] : l.TrimStart())).TrimEnd(),
        };
    }

    private static bool IsOwnFile(string path, string projectDir)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false; // generated sources have no file
        var full = Path.GetFullPath(path);
        if (!full.StartsWith(projectDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return false;
        var rel = full[(projectDir.Length + 1)..].Replace('\\', '/');
        return !rel.StartsWith("obj/", StringComparison.OrdinalIgnoreCase) && !rel.StartsWith("bin/", StringComparison.OrdinalIgnoreCase)
            && !rel.EndsWith(".g.cs", StringComparison.OrdinalIgnoreCase) && !rel.EndsWith(".generated.cs", StringComparison.OrdinalIgnoreCase)
            // EF Core migrations and designer files are generated code.
            && !rel.EndsWith(".Designer.cs", StringComparison.OrdinalIgnoreCase)
            && !("/" + rel).Contains("/Migrations/", StringComparison.OrdinalIgnoreCase);
    }

    private static SyntaxNode MemberSourceNode(SyntaxNode node) => node switch
    {
        VariableDeclaratorSyntax { Parent.Parent: { } field } => field,
        TypeDeclarationSyntax { ParameterList: { } parameters } => parameters, // primary constructor
        _ => node,
    };

    private SourcePart Source(SyntaxNode node)
    {
        var span = node.SyntaxTree.GetLineSpan(node.Span);
        var text = node.WithoutLeadingTrivia().WithoutTrailingTrivia().ToFullString();
        return new SourcePart
        {
            File = Rel(node.SyntaxTree.FilePath),
            StartLine = span.StartLinePosition.Line + 1,
            EndLine = span.EndLinePosition.Line + 1,
            Code = Dedent(text, span.StartLinePosition.Character),
        };
    }

    private static string Dedent(string text, int indent)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        for (var i = 1; i < lines.Length; i++)
        {
            var n = 0;
            while (n < indent && n < lines[i].Length && (lines[i][n] == ' ' || lines[i][n] == '\t')) n++;
            lines[i] = lines[i][n..];
        }
        return string.Join("\n", lines).TrimEnd();
    }

    private string Rel(string path) => Path.GetRelativePath(repoRoot, path).Replace('\\', '/');

    private static bool SamePath(string? a, string b) =>
        a is not null && string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

    private static string Unique(HashSet<string> used, string value)
    {
        var candidate = value;
        for (var i = 2; !used.Add(candidate); i++) candidate = value + "-" + i;
        return candidate;
    }

    private static string TypeKind(INamedTypeSymbol t)
    {
        var kind = t.TypeKind switch
        {
            Microsoft.CodeAnalysis.TypeKind.Interface => "interface",
            Microsoft.CodeAnalysis.TypeKind.Enum => "enum",
            Microsoft.CodeAnalysis.TypeKind.Delegate => "delegate",
            Microsoft.CodeAnalysis.TypeKind.Struct => t.IsRecord ? "record struct" : "struct",
            _ => t.IsRecord ? "record" : "class",
        };
        if (t.TypeKind == Microsoft.CodeAnalysis.TypeKind.Class)
        {
            if (t.IsStatic) kind = "static " + kind;
            else if (t.IsAbstract) kind = "abstract " + kind;
            else if (t.IsSealed) kind = "sealed " + kind;
        }
        return kind;
    }

    private static string MemberKind(ISymbol m) => m switch
    {
        IMethodSymbol { MethodKind: MethodKind.Constructor or MethodKind.StaticConstructor } => "constructor",
        IMethodSymbol { MethodKind: MethodKind.UserDefinedOperator or MethodKind.Conversion } => "operator",
        IMethodSymbol { MethodKind: MethodKind.Destructor } => "finalizer",
        IMethodSymbol { IsExtensionMethod: true } => "extension method",
        IMethodSymbol => "method",
        IPropertySymbol { IsIndexer: true } => "indexer",
        IPropertySymbol => "property",
        IFieldSymbol { ContainingType.TypeKind: Microsoft.CodeAnalysis.TypeKind.Enum } => "enum value",
        IFieldSymbol { IsConst: true } => "constant",
        IFieldSymbol => "field",
        IEventSymbol => "event",
        _ => "member",
    };

    private static string MemberGroup(ISymbol m) => MemberKind(m) switch
    {
        "constructor" or "finalizer" => "Constructors",
        "property" or "indexer" => "Properties",
        "method" or "extension method" or "operator" => "Methods",
        "enum value" => "Values",
        "constant" or "field" => "Fields",
        "event" => "Events",
        _ => "Other members",
    };

    private static string Accessibility(Microsoft.CodeAnalysis.Accessibility a) => a switch
    {
        Microsoft.CodeAnalysis.Accessibility.Public => "public",
        Microsoft.CodeAnalysis.Accessibility.Internal => "internal",
        Microsoft.CodeAnalysis.Accessibility.Protected => "protected",
        Microsoft.CodeAnalysis.Accessibility.ProtectedOrInternal => "protected internal",
        Microsoft.CodeAnalysis.Accessibility.ProtectedAndInternal => "private protected",
        _ => "private",
    };
}

/// <summary>URL-safe slugs (lowercase letters, digits and dashes).</summary>
public static class Slug
{
    public static string Of(string value)
    {
        var sb = new System.Text.StringBuilder(value.Length);
        foreach (var c in value.ToLowerInvariant())
        {
            if (c is >= 'a' and <= 'z' or >= '0' and <= '9') sb.Append(c);
            else if (sb.Length > 0 && sb[^1] != '-') sb.Append('-');
        }
        return sb.ToString().Trim('-') is { Length: > 0 } s ? s : "x";
    }
}
