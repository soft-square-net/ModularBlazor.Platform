namespace soft.square.net.Share.All;

/// <summary>What a file handler does with a file ("open with"). A File Browser groups its menu by verb.</summary>
public static class FileVerbs
{
    /// <summary>Shows the file (a viewer, a player, a preview). The default action (double-click) is the first View handler.</summary>
    public const string View = "view";

    /// <summary>Changes the file (an image editor, an office editor); a save makes a new version.</summary>
    public const string Edit = "edit";

    /// <summary>Edits what is known about the file (Media's metadata: caption, credit, licence, keywords).</summary>
    public const string Describe = "describe";

    public static readonly IReadOnlyList<string> All = [View, Edit, Describe];

    /// <summary>The verb's place in a menu: View, Edit, Describe, then anything else.</summary>
    public static int Rank(string? verb) => verb is null ? All.Count : All.IndexOf(verb.ToLowerInvariant()) is var i and >= 0 ? i : All.Count;

    private static int IndexOf(this IReadOnlyList<string> list, string value)
    {
        for (var i = 0; i < list.Count; i++) if (list[i] == value) return i;
        return -1;
    }
}

/// <summary>
/// A file handler a module declares (<c>[assembly: FileHandler]</c>), read from its metadata when it is uploaded, so a
/// File Browser can offer "Open with" before the handler's module is downloaded. The handler opens as the module's
/// dialog <see cref="Dialog"/> (a window by default), which receives the file.
/// </summary>
/// <param name="Id">Unique across modules: "{moduleId}:{localId}", e.g. "Module.Storage:edit-image".</param>
/// <param name="Title">The English label ("Edit image"); <see cref="Titles"/> holds the other languages.</param>
/// <param name="Dialog">The dialog that opens the file, "{moduleId}/{name}" (one of the module's own [ClientDialog]s).</param>
/// <param name="Verb">One of <see cref="FileVerbs"/>.</param>
/// <param name="MimeTypes">"type/subtype", "type/*" or "*/*" (lower case). With <see cref="Extensions"/>, a file matches either.</param>
/// <param name="Extensions">".png" (lower case, with the dot).</param>
/// <param name="Permissions">The user needs any one of them to be offered the handler; null: everyone who gets the module.</param>
/// <param name="Icon">An icon name (Lucide).</param>
/// <param name="Priority">Higher first; a specific editor above a generic viewer. Default 0.</param>
/// <param name="Titles">The title in other languages, by culture name ("ar").</param>
/// <param name="Multiple">It takes several files at once (the dialog gets them all). Default false: one file.</param>
public sealed record FileHandlerInfo(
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
    bool Multiple = false)
{
    /// <summary>The module that declares it: the part of <see cref="Id"/> before ':'.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string ModuleId => Id.Split(':', 2)[0];

    /// <summary>The label in the current UI culture (ar-EG, then ar), else <see cref="Title"/>.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string LocalTitle => TitleIn(System.Globalization.CultureInfo.CurrentUICulture);

    public string TitleIn(System.Globalization.CultureInfo culture)
    {
        if (Titles is { Count: > 0 })
            for (var c = culture; !string.IsNullOrEmpty(c.Name); c = c.Parent)
                if (Titles.TryGetValue(c.Name, out var title) && !string.IsNullOrWhiteSpace(title)) return title;
        return Title;
    }

    /// <summary>
    /// Whether the handler takes a file of this MIME type or name: its MIME type matches one of <see cref="MimeTypes"/>
    /// ("image/png", "image/*" for any image, or "*/*" for any type), or its name ends with one of
    /// <see cref="Extensions"/>. A handler with neither takes no file.
    /// </summary>
    public bool Matches(string? mimeType, string? fileName)
    {
        var mime = NormalizeMime(mimeType);
        if (mime is not null && MimeTypes is { Count: > 0 } types)
        {
            var slash = mime.IndexOf('/');
            foreach (var t in types)
            {
                if (t == "*/*" || t == mime) return true;
                if (t.EndsWith("/*", StringComparison.Ordinal) && slash > 0 && string.CompareOrdinal(t, 0, mime, 0, slash + 1) == 0 && t.Length == slash + 2) return true;
            }
        }

        if (Extension(fileName) is { } ext && Extensions is { Count: > 0 } exts)
            foreach (var e in exts)
                if (string.Equals(e, ext, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>"image/png" from "Image/PNG; charset=x"; null when empty.</summary>
    public static string? NormalizeMime(string? mimeType)
    {
        if (string.IsNullOrWhiteSpace(mimeType)) return null;
        var semicolon = mimeType.IndexOf(';');
        return (semicolon >= 0 ? mimeType[..semicolon] : mimeType).Trim().ToLowerInvariant();
    }

    /// <summary>".png" from "photo.final.PNG"; null when the name has no extension.</summary>
    public static string? Extension(string? fileName)
    {
        if (string.IsNullOrEmpty(fileName)) return null;
        var name = fileName[(fileName.LastIndexOfAny(['/', '\\']) + 1)..];
        var dot = name.LastIndexOf('.');
        return dot > 0 && dot < name.Length - 1 ? name[dot..].ToLowerInvariant() : null;
    }

    /// <summary>
    /// The handlers that take the file, best first: <see cref="Priority"/> (higher first), then verb (View, Edit,
    /// Describe), module id, id. With <paramref name="verb"/>: only that verb's. <paramref name="allowed"/> filters by the
    /// user's permissions (any one of a handler's <see cref="Permissions"/>; none needed: allowed).
    /// </summary>
    public static IReadOnlyList<FileHandlerInfo> For(IEnumerable<FileHandlerInfo> handlers, string? mimeType, string? fileName,
        string? verb = null, Func<IReadOnlyList<string>, bool>? allowed = null) =>
        Ordered(handlers.Where(h => h.Matches(mimeType, fileName)), verb, allowed);

    /// <summary>
    /// The handlers of a verb (all verbs when null) that the user may use, whatever the file, in <see cref="For"/>'s order.
    /// </summary>
    public static IReadOnlyList<FileHandlerInfo> Ordered(IEnumerable<FileHandlerInfo> handlers, string? verb = null,
        Func<IReadOnlyList<string>, bool>? allowed = null) =>
        handlers
            .Where(h => verb is null || string.Equals(h.Verb, verb, StringComparison.OrdinalIgnoreCase))
            .Where(h => h.Permissions is not { Count: > 0 } p || allowed is null || allowed(p))
            .OrderByDescending(h => h.Priority)
            .ThenBy(h => FileVerbs.Rank(h.Verb))
            .ThenBy(h => h.ModuleId, StringComparer.OrdinalIgnoreCase)
            .ThenBy(h => h.Id, StringComparer.OrdinalIgnoreCase)
            .ToList();
}
