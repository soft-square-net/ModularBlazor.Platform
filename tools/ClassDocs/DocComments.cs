using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ClassDocs;

/// <summary>
/// The parts of a <c>///</c> comment the pages show, already converted to Markdown.
/// </summary>
/// <remarks>
/// Mapping: <c>&lt;summary&gt;</c> → Purpose; <c>&lt;serves&gt;</c> (or, without it, <c>&lt;remarks&gt;</c>) → What it serves;
/// every <c>&lt;note&gt;</c> (plus <c>&lt;remarks&gt;</c> when <c>&lt;serves&gt;</c> is present) → Important notes.
/// </remarks>
public sealed class DocBlock
{
    public string? Purpose { get; init; }
    public string? Serves { get; init; }
    public List<string> Notes { get; } = [];
    public List<(string Name, string Text)> Params { get; } = [];
    public List<(string Name, string Text)> TypeParams { get; } = [];
    public string? Returns { get; init; }
    public string? Value { get; init; }
    public List<(string Cref, string Text)> Exceptions { get; } = [];
    public List<string> Examples { get; } = [];
    public List<string> SeeAlso { get; } = [];

    public bool IsEmpty => Purpose is null && Serves is null && Notes.Count == 0;

    /// <summary>Parses the XML Roslyn returns for a symbol; <paramref name="cref"/> renders a cref id as Markdown.</summary>
    public static DocBlock Parse(string? xml, Func<string, string> cref)
    {
        if (string.IsNullOrWhiteSpace(xml)) return new DocBlock();
        XElement root;
        try { root = XElement.Parse(xml.Trim().StartsWith("<member", StringComparison.Ordinal) ? xml : "<member>" + xml + "</member>"); }
        catch { return new DocBlock { Purpose = Escape(xml) }; }

        string? One(string name) => root.Element(name) is { } e && Md(e, cref) is { Length: > 0 } s ? s : null;

        var serves = One("serves");
        var remarks = One("remarks");
        var block = new DocBlock
        {
            Purpose = One("summary"),
            Serves = serves ?? remarks,
            Returns = One("returns"),
            Value = One("value"),
        };
        foreach (var note in root.Elements("note")) if (Md(note, cref) is { Length: > 0 } s) block.Notes.Add(s);
        if (serves is not null && remarks is not null) block.Notes.Add(remarks);
        foreach (var p in root.Elements("param")) block.Params.Add(((string?)p.Attribute("name") ?? "", Md(p, cref)));
        foreach (var p in root.Elements("typeparam")) block.TypeParams.Add(((string?)p.Attribute("name") ?? "", Md(p, cref)));
        foreach (var e in root.Elements("exception")) block.Exceptions.Add(((string?)e.Attribute("cref") ?? "", Md(e, cref)));
        foreach (var e in root.Elements("example")) if (Md(e, cref) is { Length: > 0 } s) block.Examples.Add(s);
        foreach (var e in root.Elements("seealso"))
            block.SeeAlso.Add(e.Attribute("cref") is { } c ? cref(c.Value) : e.Attribute("href") is { } h ? $"[{Text(e, h.Value)}]({h.Value})" : Md(e, cref));
        return block;
    }

    private static string Md(XElement element, Func<string, string> cref)
    {
        var sb = new StringBuilder();
        foreach (var node in element.Nodes()) Write(node, sb, cref);
        var text = Regex.Replace(sb.ToString(), @"[ \t]*\n[ \t]*\n\s*", "\n\n");
        return text.Trim();
    }

    private static void Write(XNode node, StringBuilder sb, Func<string, string> cref)
    {
        switch (node)
        {
            case XText t:
                sb.Append(Escape(Regex.Replace(t.Value, @"\s+", " ")));
                return;
            case XElement e:
                switch (e.Name.LocalName)
                {
                    case "see" or "seealso" when e.Attribute("cref") is { } c:
                        sb.Append(e.IsEmpty || e.Value.Length == 0 ? cref(c.Value) : Regex.Replace(cref(c.Value), @"^\[`[^`]*`\]", $"[{Escape(e.Value)}]"));
                        return;
                    case "see" or "seealso" when e.Attribute("href") is { } h:
                        sb.Append($"[{Text(e, h.Value)}]({h.Value})");
                        return;
                    case "see" when e.Attribute("langword") is { } l:
                        sb.Append('`').Append(l.Value).Append('`');
                        return;
                    case "a" when e.Attribute("href") is { } href:
                        sb.Append($"[{Text(e, href.Value)}]({href.Value})");
                        return;
                    case "paramref" or "typeparamref":
                        sb.Append('`').Append((string?)e.Attribute("name")).Append('`');
                        return;
                    case "c":
                        sb.Append('`').Append(e.Value.Replace('`', '\'')).Append('`');
                        return;
                    case "code":
                        sb.Append("\n\n```csharp\n").Append(DedentBlock(e.Value)).Append("\n```\n\n");
                        return;
                    case "para":
                        sb.Append("\n\n");
                        foreach (var child in e.Nodes()) Write(child, sb, cref);
                        sb.Append("\n\n");
                        return;
                    case "br":
                        sb.Append("  \n");
                        return;
                    case "b" or "strong":
                        sb.Append("**"); foreach (var child in e.Nodes()) Write(child, sb, cref); sb.Append("**");
                        return;
                    case "i" or "em":
                        sb.Append('*'); foreach (var child in e.Nodes()) Write(child, sb, cref); sb.Append('*');
                        return;
                    case "list":
                        sb.Append("\n\n");
                        var numbered = (string?)e.Attribute("type") == "number";
                        var i = 1;
                        foreach (var item in e.Elements("item"))
                        {
                            sb.Append(numbered ? $"{i++}. " : "- ");
                            var term = item.Element("term");
                            var description = item.Element("description");
                            if (term is not null)
                            {
                                sb.Append("**"); foreach (var child in term.Nodes()) Write(child, sb, cref); sb.Append("**");
                                if (description is not null) sb.Append(" — ");
                            }
                            foreach (var child in (description ?? (term is null ? item : null))?.Nodes() ?? []) Write(child, sb, cref);
                            sb.Append('\n');
                        }
                        sb.Append('\n');
                        return;
                    case "inheritdoc":
                        return;
                    default:
                        foreach (var child in e.Nodes()) Write(child, sb, cref);
                        return;
                }
        }
    }

    private static string Text(XElement e, string fallback) => e.Value.Trim() is { Length: > 0 } v ? Escape(v) : fallback;

    private static string DedentBlock(string code)
    {
        var lines = code.Replace("\r\n", "\n").Trim('\n').Split('\n');
        var indent = lines.Where(l => l.Trim().Length > 0).Select(l => l.Length - l.TrimStart().Length).DefaultIfEmpty(0).Min();
        return string.Join("\n", lines.Select(l => l.Length >= indent ? l[indent..] : l.TrimStart())).TrimEnd();
    }

    /// <summary>Escapes text so Markdown does not read it as HTML (generic type names).</summary>
    public static string Escape(string text) => text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
}
