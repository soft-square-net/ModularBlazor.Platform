using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace soft.square.net.WebApi.Contracts.Decisions;

/// <summary>What one field of a decision task takes.</summary>
public enum DecisionFieldKind
{
    Text,
    /// <summary>Text on several lines (<c>"x-multiline": true</c>).</summary>
    Multiline,
    /// <summary><c>"format": "date"</c>: <c>2026-11-29</c>.</summary>
    Date,
    /// <summary><c>"format": "date-time"</c>: with an offset.</summary>
    DateTime,
    /// <summary><c>"format": "uri"</c>: an http or https address.</summary>
    Url,
    Integer,
    Number,
    Boolean,
    /// <summary><c>"enum"</c> of strings.</summary>
    Choice
}

/// <summary>One field, read from the schema.</summary>
public sealed record DecisionField(string Key, DecisionFieldKind Kind, bool Required)
{
    /// <summary>The label by language: <c>x-titles</c>, else <c>title</c> as <c>en</c>.</summary>
    public IReadOnlyDictionary<string, string> Titles { get; init; } = new Dictionary<string, string>();

    /// <summary><c>x-descriptions</c>, else <c>description</c> as <c>en</c>.</summary>
    public IReadOnlyDictionary<string, string> Descriptions { get; init; } = new Dictionary<string, string>();

    public int? MinLength { get; init; }
    public int? MaxLength { get; init; }
    public decimal? Minimum { get; init; }
    public decimal? Maximum { get; init; }

    /// <summary>A choice's values.</summary>
    public IReadOnlyList<string> Options { get; init; } = [];

    /// <summary>A choice value's label by language (<c>x-enumTitles</c>); a value without one is shown as it is.</summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> OptionTitles { get; init; } =
        new Dictionary<string, IReadOnlyDictionary<string, string>>();
}

/// <summary>One thing wrong with an answer.</summary>
/// <param name="Field">The field's key; <see cref="ChoiceField"/> for the choice; empty for the answer as a whole.</param>
/// <param name="Code">
/// <c>required</c>, <c>unknown-field</c>, <c>wrong-type</c>, <c>too-short</c>, <c>too-long</c>, <c>too-small</c>,
/// <c>too-large</c>, <c>not-a-date</c>, <c>not-a-url</c>, <c>not-an-option</c> or <c>unknown-choice</c>.
/// </param>
public sealed record DecisionFieldError(string Field, string Code)
{
    public const string ChoiceField = "$choice";
}

/// <summary>
/// The part of JSON Schema a decision task's fields may use, written as the DynamicFields dialect writes values: an
/// object of simple properties. The platform's own reader and validator, with no dependency on DynamicFields.
/// <para>
/// <b>Everything else is refused</b>, keyword by keyword: a keyword that is not read here could say something about
/// answers that nothing would check. Nested objects, lists, references (<c>refKind</c>, <c>x-lookup</c>), rich text and
/// patterns are such things. Annotations that say nothing about answers are allowed and ignored.
/// </para>
/// </summary>
public static partial class DecisionSchema
{
    public const int MaxFields = 20;
    public const int MaxOptions = 50;
    /// <summary>The longest text answer, also when the schema allows more.</summary>
    public const int MaxText = 4000;
    public const int MaxSchemaChars = 32_000;
    private const int MaxAddress = 2048;

    private static readonly HashSet<string> RootKeywords =
        ["$schema", "$id", "title", "description", "type", "properties", "required", "additionalProperties", "x-titles", "x-descriptions"];

    private static readonly HashSet<string> PropertyKeywords =
    [
        "type", "title", "description", "enum", "format", "minLength", "maxLength", "minimum", "maximum", "pattern",
        "x-titles", "x-descriptions", "x-enumTitles", "x-multiline",
        // DynamicFields annotations that constrain nothing.
        "translatable", "x-schemaOrg", "x-group", "x-index", "schemaOrg", "group", "index"
    ];

    // DynamicFields writes this pattern with "format": "uri"; an address is checked for http(s) here anyway.
    private const string HttpPattern = "^https?://";

    /// <summary>
    /// The schema's fields in order, or why it cannot be used. <paramref name="schema"/> null (or JSON null) means no
    /// fields. Use it when a task is <b>defined</b> (a workflow is published), so an unsupported schema never reaches a
    /// person.
    /// </summary>
    public static bool TryRead(JsonElement? schema, out IReadOnlyList<DecisionField> fields, out IReadOnlyList<string> problems)
    {
        var found = new List<string>();
        var result = new List<DecisionField>();
        fields = result;
        problems = found;
        if (schema is not { } root || root.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return true;
        if (root.ValueKind != JsonValueKind.Object)
        {
            found.Add("The fields must be a JSON Schema object.");
            return false;
        }
        if (root.GetRawText().Length > MaxSchemaChars)
        {
            found.Add($"The schema is longer than {MaxSchemaChars} characters.");
            return false;
        }

        Unknown(root, RootKeywords, "the schema", found);
        if (!root.TryGetProperty("type", out var type) || !Is(type, "object")) found.Add("The schema's type must be \"object\".");
        if (root.TryGetProperty("additionalProperties", out var more) && more.ValueKind != JsonValueKind.False)
            found.Add("additionalProperties may only be false.");

        var required = new HashSet<string>(StringComparer.Ordinal);
        if (root.TryGetProperty("required", out var names))
        {
            if (names.ValueKind != JsonValueKind.Array || names.EnumerateArray().Any(n => n.ValueKind != JsonValueKind.String))
                found.Add("required must be a list of field names.");
            else
                foreach (var name in names.EnumerateArray()) required.Add(name.GetString()!);
        }

        if (!root.TryGetProperty("properties", out var properties) || properties.ValueKind != JsonValueKind.Object)
            found.Add("The schema needs a properties object.");
        else
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in properties.EnumerateObject())
            {
                if (!seen.Add(property.Name)) found.Add($"Field '{property.Name}' is there twice.");
                else if (!FieldKey().IsMatch(property.Name))
                    found.Add($"Field '{property.Name}': a name is a letter, then at most 63 letters, digits, '-' or '_'.");
                else if (ReadField(property.Name, property.Value, required.Contains(property.Name), found) is { } field)
                    result.Add(field);
            }
            if (seen.Count > MaxFields) found.Add($"At most {MaxFields} fields.");
            foreach (var name in required.Where(n => !seen.Contains(n)))
                found.Add($"required names '{name}', which is not a field.");
        }

        if (found.Count == 0) return true;
        result.Clear();
        return false;
    }

    /// <summary>
    /// What is wrong with an answer; empty when it fits. <paramref name="answer"/> null counts as an empty object. A
    /// field sent as null or an empty string is not answered.
    /// </summary>
    public static IReadOnlyList<DecisionFieldError> Validate(IReadOnlyList<DecisionField> fields, JsonElement? answer)
    {
        var errors = new List<DecisionFieldError>();
        var values = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (answer is { } given && given.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined))
        {
            if (given.ValueKind != JsonValueKind.Object) return [new DecisionFieldError("", "wrong-type")];
            foreach (var property in given.EnumerateObject())
            {
                if (fields.All(f => f.Key != property.Name) || !values.TryAdd(property.Name, property.Value))
                    errors.Add(new(property.Name, "unknown-field"));
            }
        }

        foreach (var field in fields)
        {
            if (!values.TryGetValue(field.Key, out var value) || value.ValueKind == JsonValueKind.Null ||
                (value.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(value.GetString())))
            {
                if (field.Required) errors.Add(new(field.Key, "required"));
            }
            else if (Check(field, value) is { } code) errors.Add(new(field.Key, code));
        }
        return errors;
    }

    /// <summary>The answered fields only (no nulls or empty strings), to keep and hand on.</summary>
    public static IReadOnlyDictionary<string, JsonElement> Answered(JsonElement? answer)
    {
        var result = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (answer is not { ValueKind: JsonValueKind.Object } given) return result;
        foreach (var property in given.EnumerateObject())
            if (property.Value.ValueKind != JsonValueKind.Null &&
                !(property.Value.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(property.Value.GetString())))
                result[property.Name] = property.Value.Clone();
        return result;
    }

    private static string? Check(DecisionField field, JsonElement value)
    {
        switch (field.Kind)
        {
            case DecisionFieldKind.Boolean:
                return value.ValueKind is JsonValueKind.True or JsonValueKind.False ? null : "wrong-type";
            case DecisionFieldKind.Integer or DecisionFieldKind.Number:
                if (value.ValueKind != JsonValueKind.Number || !value.TryGetDecimal(out var number)) return "wrong-type";
                if (field.Kind == DecisionFieldKind.Integer && number != decimal.Truncate(number)) return "wrong-type";
                if (number < field.Minimum) return "too-small";
                return number > field.Maximum ? "too-large" : null;
        }

        if (value.ValueKind != JsonValueKind.String) return "wrong-type";
        var text = value.GetString()!;
        // JSON Schema counts characters (code points), not UTF-16 units.
        var length = text.EnumerateRunes().Count();
        var limit = field.Kind == DecisionFieldKind.Url ? MaxAddress : MaxText;
        if (length > Math.Min(field.MaxLength ?? limit, limit)) return "too-long";
        if (length < field.MinLength) return "too-short";
        return field.Kind switch
        {
            DecisionFieldKind.Choice => field.Options.Contains(text, StringComparer.Ordinal) ? null : "not-an-option",
            DecisionFieldKind.Date => DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
                ? null : "not-a-date",
            DecisionFieldKind.DateTime => Instant().IsMatch(text) &&
                DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ? null : "not-a-date",
            DecisionFieldKind.Url => Uri.TryCreate(text, UriKind.Absolute, out var uri) &&
                (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) ? null : "not-a-url",
            _ => null
        };
    }

    private static DecisionField? ReadField(string key, JsonElement schema, bool required, List<string> problems)
    {
        var at = $"Field '{key}'";
        if (schema.ValueKind != JsonValueKind.Object)
        {
            problems.Add($"{at} must be a schema object.");
            return null;
        }
        var before = problems.Count;
        Unknown(schema, PropertyKeywords, at, problems);

        var type = schema.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
        if (schema.TryGetProperty("type", out t) && type is null) problems.Add($"{at}: type must be one name.");
        var format = schema.TryGetProperty("format", out var f) ? f.ValueKind == JsonValueKind.String ? f.GetString() : "?" : null;
        var multiline = schema.TryGetProperty("x-multiline", out var m) && m.ValueKind == JsonValueKind.True;

        IReadOnlyList<string> options = [];
        DecisionFieldKind? kind = null;
        if (schema.TryGetProperty("enum", out var list))
        {
            if (type is not (null or "string") || format is not null || list.ValueKind != JsonValueKind.Array ||
                list.EnumerateArray().Any(o => o.ValueKind != JsonValueKind.String || o.GetString() is not { Length: > 0 and <= MaxText } text || string.IsNullOrWhiteSpace(text)))
                problems.Add($"{at}: a choice is an enum of non-empty strings.");
            else
            {
                options = [.. list.EnumerateArray().Select(o => o.GetString()!)];
                if (options.Count is 0 or > MaxOptions || options.Distinct(StringComparer.Ordinal).Count() != options.Count)
                    problems.Add($"{at}: a choice has 1 to {MaxOptions} different values.");
                kind = DecisionFieldKind.Choice;
            }
        }
        else
        {
            kind = (type, format) switch
            {
                ("string", null) => multiline ? DecisionFieldKind.Multiline : DecisionFieldKind.Text,
                ("string", "date") => DecisionFieldKind.Date,
                ("string", "date-time") => DecisionFieldKind.DateTime,
                ("string", "uri") => DecisionFieldKind.Url,
                ("integer", null) => DecisionFieldKind.Integer,
                ("number", null) => DecisionFieldKind.Number,
                ("boolean", null) => DecisionFieldKind.Boolean,
                _ => null
            };
            if (kind is null)
                problems.Add($"{at}: the type '{type ?? "(none)"}'{(format is null ? "" : $" with format '{format}'")} is not supported " +
                             "(string, string with format date, date-time or uri, integer, number, boolean, or an enum of strings).");
        }

        if (schema.TryGetProperty("pattern", out var pattern) &&
            !(kind == DecisionFieldKind.Url && Is(pattern, HttpPattern)))
            problems.Add($"{at}: pattern is not supported.");

        var textual = kind is DecisionFieldKind.Text or DecisionFieldKind.Multiline or DecisionFieldKind.Url;
        var numeric = kind is DecisionFieldKind.Integer or DecisionFieldKind.Number;
        var minLength = Length(schema, "minLength", textual, at, problems);
        var maxLength = Length(schema, "maxLength", textual, at, problems);
        var minimum = Bound(schema, "minimum", numeric, at, problems);
        var maximum = Bound(schema, "maximum", numeric, at, problems);
        if (minLength > MaxText || minLength > maxLength) problems.Add($"{at}: no answer can have this length.");
        if (minimum > maximum) problems.Add($"{at}: no number fits these bounds.");

        var titles = Texts(schema, "x-titles", "title", at, problems);
        var descriptions = Texts(schema, "x-descriptions", "description", at, problems);
        var optionTitles = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);
        if (schema.TryGetProperty("x-enumTitles", out var labels))
        {
            if (labels.ValueKind != JsonValueKind.Object) problems.Add($"{at}: x-enumTitles must map values to texts by language.");
            else
                foreach (var label in labels.EnumerateObject())
                    if (ByLanguage(label.Value) is { } map) optionTitles[label.Name] = map;
                    else problems.Add($"{at}: x-enumTitles['{label.Name}'] must be texts by language.");
        }

        if (problems.Count != before || kind is null) return null;
        return new DecisionField(key, kind.Value, required)
        {
            Titles = titles, Descriptions = descriptions, MinLength = minLength, MaxLength = maxLength,
            Minimum = minimum, Maximum = maximum, Options = options, OptionTitles = optionTitles
        };
    }

    private static void Unknown(JsonElement schema, HashSet<string> allowed, string at, List<string> problems)
    {
        foreach (var keyword in schema.EnumerateObject())
            if (!allowed.Contains(keyword.Name))
                problems.Add($"{char.ToUpperInvariant(at[0])}{at[1..]}: '{keyword.Name}' is not supported in a decision task.");
    }

    private static int? Length(JsonElement schema, string name, bool applies, string at, List<string> problems)
    {
        if (!schema.TryGetProperty(name, out var value)) return null;
        if (applies && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var length) && length >= 0) return length;
        problems.Add($"{at}: {name} is a whole number, for text only.");
        return null;
    }

    private static decimal? Bound(JsonElement schema, string name, bool applies, string at, List<string> problems)
    {
        if (!schema.TryGetProperty(name, out var value)) return null;
        if (applies && value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var bound)) return bound;
        problems.Add($"{at}: {name} is a number, for numbers only.");
        return null;
    }

    private static IReadOnlyDictionary<string, string> Texts(JsonElement schema, string byLanguage, string plain, string at, List<string> problems)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (schema.TryGetProperty(plain, out var single))
        {
            if (single.ValueKind == JsonValueKind.String) result["en"] = single.GetString()!;
            else problems.Add($"{at}: {plain} must be a text.");
        }
        if (schema.TryGetProperty(byLanguage, out var many))
        {
            if (ByLanguage(many) is not { } map) problems.Add($"{at}: {byLanguage} must be texts by language.");
            else
                foreach (var (language, text) in map) result[language] = text;
        }
        return result;
    }

    private static Dictionary<string, string>? ByLanguage(JsonElement value) =>
        value.ValueKind == JsonValueKind.Object && value.EnumerateObject().All(p => p.Value.ValueKind == JsonValueKind.String)
            ? value.EnumerateObject().GroupBy(p => p.Name).ToDictionary(g => g.Key, g => g.Last().Value.GetString()!, StringComparer.Ordinal)
            : null;

    private static bool Is(JsonElement value, string text) => value.ValueKind == JsonValueKind.String && value.GetString() == text;

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_-]{0,63}\z")]
    private static partial Regex FieldKey();

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}[Tt]\d{2}:\d{2}(:\d{2}(\.\d+)?)?([Zz]|[+-]\d{2}:\d{2})\z")]
    private static partial Regex Instant();
}
