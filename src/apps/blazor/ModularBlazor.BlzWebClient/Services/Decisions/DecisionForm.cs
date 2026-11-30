using System.Globalization;
using System.Text;
using System.Text.Json;
using soft.square.net.WebApi.Contracts.Decisions;

namespace soft.square.net.ModularBlazor.BlzWebClient.Services.Decisions;

// The decision-task API's shapes (WebApi.Contracts Decisions/DecisionTasks.cs). The client does not reference the server's
// contracts; the field reader and validator (DecisionSchema) is the server's own source file, linked by the project.

public sealed record DecisionChoiceDto(string Key, Dictionary<string, string>? Titles, bool Destructive);

public sealed record DecisionAnswerDto(string Choice, string UserId, DateTimeOffset At, JsonElement? Fields);

public sealed record DecisionRunDto(string Module, string RunId);

public sealed record DecisionTaskDto(
    string Id,
    Dictionary<string, string>? Titles,
    List<DecisionChoiceDto>? Choices,
    string State,
    Dictionary<string, string>? Messages,
    JsonElement? Schema,
    DateTimeOffset? DueAt,
    DecisionRunDto? Run,
    bool CanAnswer,
    DecisionAnswerDto? Answer)
{
    public const string Open = "open";
    public const string Answered = "answered";
    public const string Cancelled = "cancelled";
}

public sealed record DecisionProblemDto(string? Code, string? State, List<DecisionFieldError>? Errors)
{
    public const string Closed = "closed";
    public const string Invalid = "invalid-answer";
}

/// <summary>Which task: the owning module's route prefix and the task's id there. Also the dialog's parameters.</summary>
public sealed record DecisionRef(string Module, string Id)
{
    /// <summary>The host's dialog; any module may open it: <c>ShowAsync(DecisionRef.DialogId, new { module, id })</c>.</summary>
    public const string DialogId = "platform/decision";

    private const string PagePrefix = "my-work/decisions/";

    /// <summary>
    /// Both parts go into an API address, and both may come from a link or a message: only plain names are used.
    /// </summary>
    public bool IsSafe =>
        Module is { Length: > 0 and <= 64 } && char.IsAsciiLetterOrDigit(Module[0]) &&
        Module.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') &&
        Id is { Length: > 0 and <= 128 } && Id.Any(c => c != '.') &&
        Id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or ':');

    public string Address => $"api/{Module}/decisions/{Uri.EscapeDataString(Id)}";

    /// <summary>
    /// The task a <c>decision.requested</c> message is about: from its page, else from its item
    /// (<c>module:decision:id</c>). Null when neither names one safely.
    /// </summary>
    public static DecisionRef? From(string? item, string? page)
    {
        if (page?.StartsWith(PagePrefix, StringComparison.Ordinal) == true)
        {
            var parts = page[PagePrefix.Length..].Split('/');
            if (parts.Length == 2 && new DecisionRef(parts[0], Uri.UnescapeDataString(parts[1])) is { IsSafe: true } fromPage)
                return fromPage;
        }
        var named = item?.Split(':', 3);
        return named is [var module, "decision", var id] && new DecisionRef(module, id) is { IsSafe: true } fromItem ? fromItem : null;
    }
}

/// <summary>The live message's payload.</summary>
public sealed record DecisionRequestedDto(string? Item, string? Title, string? Page, Dictionary<string, string>? Titles = null);

/// <summary>What the person has typed, and the answer it makes.</summary>
public sealed class DecisionForm
{
    private readonly Dictionary<string, string> _texts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, bool> _flags = new(StringComparer.Ordinal);

    private DecisionForm(IReadOnlyList<DecisionField> fields) => Fields = fields;

    public IReadOnlyList<DecisionField> Fields { get; }

    /// <summary>Null when the task asks for something this version of the client cannot show: it must not be answered.</summary>
    public static DecisionForm? TryCreate(JsonElement? schema) =>
        DecisionSchema.TryRead(schema, out var fields, out _) ? new DecisionForm(fields) : null;

    public string Text(string key) => _texts.GetValueOrDefault(key, "");

    public void SetText(string key, string? value) => _texts[key] = value ?? "";

    public bool Flag(string key) => _flags.GetValueOrDefault(key);

    public void SetFlag(string key, bool value) => _flags[key] = value;

    /// <summary>
    /// The fields as the API takes them, and what is already wrong with them (the server checks again). An untouched
    /// optional field is left out; a required yes/no left unticked answers "no".
    /// </summary>
    public (JsonElement? Fields, IReadOnlyList<DecisionFieldError> Errors) Build()
    {
        if (Fields.Count == 0) return (null, []);
        var values = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var field in Fields)
        {
            if (field.Kind == DecisionFieldKind.Boolean)
            {
                if (_flags.TryGetValue(field.Key, out var flag) || field.Required) values[field.Key] = flag;
                continue;
            }
            var text = Text(field.Key).Trim();
            if (text.Length == 0) continue;
            values[field.Key] = field.Kind switch
            {
                // What is not a number is sent as the text it is, so that the validator says so.
                DecisionFieldKind.Integer or DecisionFieldKind.Number =>
                    decimal.TryParse(Latin(text), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : text,
                DecisionFieldKind.DateTime => WithOffset(text),
                DecisionFieldKind.Multiline => text.Replace("\r\n", "\n"),
                _ => text
            };
        }
        var answer = JsonSerializer.SerializeToElement(values);
        return (answer, DecisionSchema.Validate(Fields, answer));
    }

    /// <summary>A date-and-time control gives local time without an offset: the browser's zone is added.</summary>
    private static string WithOffset(string text) =>
        DateTime.TryParseExact(text, ["yyyy-MM-dd'T'HH:mm", "yyyy-MM-dd'T'HH:mm:ss"], CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var local)
            ? new DateTimeOffset(local, TimeZoneInfo.Local.GetUtcOffset(local)).ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture)
            : text;

    /// <summary>Arabic-Indic and Persian digits and the Arabic decimal mark, as an Arabic keyboard types them.</summary>
    private static string Latin(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (var c in text)
            result.Append(c switch
            {
                >= '٠' and <= '٩' => (char)('0' + (c - '٠')),
                >= '۰' and <= '۹' => (char)('0' + (c - '۰')),
                '٫' => '.',
                _ => c
            });
        return result.ToString();
    }

    /// <summary>A text by language: the page's, else English, else any; <paramref name="fallback"/> when there is none.</summary>
    public static string Localized(IReadOnlyDictionary<string, string>? texts, string language, string fallback) =>
        MyWorkView.Title(texts, language) ?? MyWorkView.Title(texts, "en") ?? texts?.Values.FirstOrDefault() ?? fallback;
}
