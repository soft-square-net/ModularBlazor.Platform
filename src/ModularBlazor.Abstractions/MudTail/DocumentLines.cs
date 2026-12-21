using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace soft.square.net.ModularBlazor.Abstractions.MudTail;

/// <summary>What a column of <see cref="MudTailLinesGrid"/> holds.</summary>
public enum DocumentColumnType
{
    /// <summary>Free text: a description, a unit.</summary>
    Text,

    /// <summary>A code chosen from a list (F9). Needs <see cref="DocumentColumn.List"/> to be checked and chosen from.</summary>
    Code,

    /// <summary>A quantity: three decimals unless <see cref="DocumentColumn.Decimals"/> says otherwise.</summary>
    Number,

    /// <summary>Money, with the grid's decimals.</summary>
    Amount,

    /// <summary>0 to 100, two decimals unless <see cref="DocumentColumn.Decimals"/> says otherwise.</summary>
    Percent,

    /// <summary>Calculated and read-only; see <see cref="DocumentColumn.Of"/>.</summary>
    Total,
}

/// <summary>How the grid calculates a line from the columns that have a role.</summary>
public enum DocumentColumnRole
{
    Quantity,
    Price,

    /// <summary>A percent taken off quantity × price.</summary>
    Discount,

    /// <summary>A code whose list items carry a <c>rate</c> (in percent): the tax on the net.</summary>
    Tax,
}

/// <summary>Which sum a <see cref="DocumentColumnType.Total"/> column shows.</summary>
public enum DocumentTotalOf
{
    Net,
    Tax,
    Gross,
}

/// <summary>
/// A column the page defines. The role gives a column its type (quantity: number, price: amount, discount: percent,
/// tax: code); net = quantity × price × (1 − discount ÷ 100) and tax = net × rate ÷ 100, each rounded half away from zero to
/// the grid's decimals line by line, so the lines add up to the document.
/// </summary>
public sealed record DocumentColumn
{
    /// <summary>Letters, digits, _ or -, starting with a letter. The key of the column in <see cref="DocumentLine.Values"/>.</summary>
    public required string Key { get; init; }

    public string? Title { get; init; }

    /// <summary>Default: the role's type, else text.</summary>
    public DocumentColumnType? Type { get; init; }

    public DocumentColumnRole? Role { get; init; }

    /// <summary>For a code column: the name of its list in <see cref="MudTailLinesGrid.Lists"/>.</summary>
    public string? List { get; init; }

    /// <summary>For a code column: what choosing an item copies into the line's empty columns, as column key → item field (name, price, tax, or one of its own).</summary>
    public IReadOnlyDictionary<string, string>? Fill { get; init; }

    /// <summary>For a code column: shows the item's name in a column of its own.</summary>
    public bool ShowName { get; init; }

    /// <summary>For a total column: the net (default), the tax or the gross.</summary>
    public DocumentTotalOf? Of { get; init; }

    /// <summary>Decimals of a number or percent column (0 to 8).</summary>
    public int? Decimals { get; init; }

    /// <summary>Needed to save the line.</summary>
    public bool Required { get; init; }

    /// <summary>Needed to post the document.</summary>
    public bool PostRequired { get; init; }

    /// <summary>Width in 4-pixel units; 0 shares what is left.</summary>
    public int Width { get; init; }
}

/// <summary>An item of a list a code column chooses from. <paramref name="Data"/> are its other fields: price, tax, rate.</summary>
public sealed record DocumentListItem(string Code, string Name, IReadOnlyDictionary<string, string>? Data = null);

/// <summary>
/// One line of a document. <see cref="Values"/> are the columns' contents as text, numbers with a decimal point
/// ("450.00"), so no decimal passes through a double. Net, tax and total are what the grid calculated; they are only set on lines it gives you.
/// </summary>
public sealed record DocumentLine
{
    /// <summary>Your own key of the line, given back as it was; null for a line added in the grid.</summary>
    public string? Id { get; init; }

    public IReadOnlyDictionary<string, string> Values { get; init; } = new Dictionary<string, string>();

    /// <summary>The line can be read, not changed or deleted.</summary>
    public bool Locked { get; init; }

    public decimal? Net { get; init; }
    public decimal? Tax { get; init; }
    public decimal? Total { get; init; }

    public string Text(string key) => Values.GetValueOrDefault(key) ?? "";

    /// <summary>A number column's value, or null when it is empty.</summary>
    public decimal? Decimal(string key) =>
        decimal.TryParse(Values.GetValueOrDefault(key), NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : null;

    /// <summary>The line with one more value; for building lines from your own data.</summary>
    public DocumentLine With(string key, string? value) =>
        this with { Values = new Dictionary<string, string>(Values) { [key] = value ?? "" } };

    public bool Equals(DocumentLine? other) =>
        other is not null && Id == other.Id && Locked == other.Locked && Net == other.Net && Tax == other.Tax && Total == other.Total
        && Values.Count == other.Values.Count && Values.All(v => other.Values.TryGetValue(v.Key, out var o) && o == v.Value);

    public override int GetHashCode() => HashCode.Combine(Id, Locked, Values.Count);
}

/// <summary>The sums of a document without its blank lines.</summary>
public sealed record DocumentTotals(int Lines, decimal Net, decimal Tax, decimal Total);

/// <summary>The lines as they are in the grid, without the blank ones.</summary>
public sealed record DocumentLines(IReadOnlyList<DocumentLine> Rows, DocumentTotals Totals);

/// <summary>Why the grid refused to save or post. <see cref="JournalProblem.Field"/> is the column's key.</summary>
public sealed record DocumentRefusal(IReadOnlyList<JournalProblem> Errors, DocumentTotals Totals);

/// <summary>Reads and writes the lines grid's JSON.</summary>
internal static class DocumentJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static T? Read<T>(JsonElement payload) where T : class =>
        payload.ValueKind == JsonValueKind.Object ? payload.Deserialize<T>(Options) : null;

    public static object[] Columns(IReadOnlyList<DocumentColumn> columns) =>
        [.. columns.Select(c => JsonSerializer.SerializeToElement(c, Options))];

    public static object[] Rows(IReadOnlyList<DocumentLine> lines) =>
        [.. lines.Select(l => new Dictionary<string, object?> { ["id"] = l.Id, ["locked"] = l.Locked, ["values"] = l.Values })];

    public static object Lists(IReadOnlyDictionary<string, IReadOnlyList<DocumentListItem>>? lists) =>
        lists is null
            ? new Dictionary<string, object>()
            : lists.ToDictionary(
                l => l.Key,
                l => (object)l.Value.Select(item =>
                {
                    var json = new Dictionary<string, object?> { ["code"] = item.Code, ["name"] = item.Name };
                    foreach (var (key, value) in item.Data ?? new Dictionary<string, string>()) json.TryAdd(key, value);
                    return json;
                }).ToArray());
}
