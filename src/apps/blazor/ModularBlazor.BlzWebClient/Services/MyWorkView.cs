using System.Text;

namespace soft.square.net.ModularBlazor.BlzWebClient.Services;

// What the "My work" page (Pages/MyWork.razor) reads from GET /api/my-work (the mywork core module), and how it shows it.
// No dependency on the app, so the tests link this file.

public sealed record MyWorkListDto(List<MyWorkItemDto> Items, int Total, List<string>? ShiftIds, List<MyWorkUnitDto>? Units);

public sealed record MyWorkRefDto(string Module, string Type, string Id);

/// <param name="Kind"><c>user</c> (the caller), <c>shift</c>, <c>unit</c>, <c>role</c> or <c>approvers</c>.</param>
public sealed record MyWorkAssigneeDto(string Kind, string Id);

public sealed record MyWorkUnitDto(string UnitId, Dictionary<string, string>? Titles);

public sealed record MyWorkItemDto(
    MyWorkRefDto Item,
    string Title,
    string State,
    bool Closed,
    MyWorkAssigneeDto Assignee,
    DateTimeOffset? DueAt,
    string? UnitId,
    string? Page,
    DateTimeOffset ChangedAt,
    Dictionary<string, string>? TypeTitles = null,
    Dictionary<string, string>? StateTitles = null,
    Dictionary<string, string>? Titles = null,
    bool AlsoCanDecide = false);

/// <summary>The items of one state, as the page shows them.</summary>
/// <param name="Also">Decisions someone else is expected to take first, which the caller may take too.</param>
public sealed record MyWorkGroup(string Label, bool Closed, IReadOnlyList<MyWorkItemDto> Items, bool Also = false);

public static class MyWorkView
{
    /// <summary>
    /// A readable name of a module's state or type name: <c>InProgress</c>, <c>in-progress</c> and <c>in_progress</c> are
    /// all "In progress". A run of capitals stays (<c>AMPReady</c> is "AMP ready").
    /// </summary>
    public static string Readable(string name)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (c is '-' or '_' or '.' or ' ')
            {
                Add();
                continue;
            }
            // A new word at "aB" and before the last capital of "ABc".
            if (word.Length > 0 && char.IsUpper(c)
                && (!char.IsUpper(name[i - 1]) || (i + 1 < name.Length && char.IsLower(name[i + 1]))))
                Add();
            word.Append(c);
        }
        Add();
        if (words.Count == 0) return name;

        for (var i = 0; i < words.Count; i++)
            if (!IsAcronym(words[i])) words[i] = words[i].ToLowerInvariant();
        words[0] = char.ToUpperInvariant(words[0][0]) + words[0][1..];
        return string.Join(' ', words);

        void Add()
        {
            if (word.Length > 0) words.Add(word.ToString());
            word.Clear();
        }

        static bool IsAcronym(string text) => text.Length > 1 && text.All(c => !char.IsLower(c)) && text.Any(char.IsUpper);
    }

    /// <summary>
    /// An item's title in a language: its module's title in that language (<c>ar-eg</c>, else <c>ar</c>), else the one
    /// title every item has.
    /// </summary>
    public static string ItemTitle(MyWorkItemDto item, string language) => ItemTitle(item.Titles, item.Title, language);

    /// <summary>The same choice for anything else that carries an item's titles, like the "a decision is waiting" notice.</summary>
    public static string ItemTitle(IReadOnlyDictionary<string, string>? titles, string title, string language) =>
        Title(titles, language)
        ?? (language.IndexOf('-') is > 0 and var dash ? Title(titles, language[..dash]) : null)
        ?? title;

    /// <summary>The text of <paramref name="titles"/> in a language (<c>ar</c>), or null.</summary>
    public static string? Title(IReadOnlyDictionary<string, string>? titles, string language) =>
        titles?.FirstOrDefault(t => string.Equals(t.Key, language, StringComparison.OrdinalIgnoreCase)).Value is { Length: > 0 } title
            ? title
            : null;

    /// <summary>
    /// A name to show: the owner's title in the language, else the readable form of the module's own name, translated
    /// when the app has the words (<paramref name="translate"/> returns its argument when it has none).
    /// </summary>
    public static string Label(IReadOnlyDictionary<string, string>? titles, string name, string language, Func<string, string> translate) =>
        Title(titles, language) ?? translate(Readable(name));

    /// <summary>
    /// The items grouped by the state's shown name (two modules' "in-progress" and "InProgress" are one group), in the
    /// order the groups first appear in the list (newest change first), closed ones after the open ones. Open items the
    /// caller may only "also" decide (<see cref="MyWorkItemDto.AlsoCanDecide"/>) form one group of their own, named
    /// <paramref name="alsoLabel"/>, after the other open ones.
    /// </summary>
    public static IReadOnlyList<MyWorkGroup> Group(IEnumerable<MyWorkItemDto> items, Func<MyWorkItemDto, string> stateLabel,
        string alsoLabel = "I can also decide") =>
        items.GroupBy(i => IsAlso(i)
                ? (Label: alsoLabel, Closed: false, Also: true)
                : (Label: stateLabel(i), i.Closed, Also: false))
            .Select(g => new MyWorkGroup(g.Key.Label, g.Key.Closed, g.ToList(), g.Key.Also))
            .OrderBy(g => g.Closed)
            .ThenBy(g => g.Also)
            .ToList();

    private static bool IsAlso(MyWorkItemDto item) => item.AlsoCanDecide && !item.Closed;

    /// <summary>
    /// The address to link an item to, or null for none. The server accepts only pages of the app when a module declares
    /// one; checked again here, so a link never leaves the app.
    /// </summary>
    public static string? SafePage(string? page)
    {
        if (string.IsNullOrWhiteSpace(page) || page[0] == '/' || page.Contains('\\') || page.Any(c => char.IsControl(c) || char.IsWhiteSpace(c)))
            return null;
        var segments = page.Split('?', '#')[0].Split('/');
        return segments[0].Length == 0 || segments[0].Contains(':') || segments.Contains("..") ? null : page;
    }

    /// <summary>The skip of the last page of <paramref name="total"/> items, <paramref name="pageSize"/> a page.</summary>
    public static int LastPageSkip(int total, int pageSize) => total <= 0 ? 0 : (total - 1) / pageSize * pageSize;
}
