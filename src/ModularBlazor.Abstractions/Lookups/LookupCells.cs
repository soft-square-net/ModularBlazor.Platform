using System.Globalization;
using System.Text.RegularExpressions;

namespace soft.square.net.ModularBlazor.Abstractions.Lookups;

/// <summary>One result cell as the picker shows it.</summary>
/// <param name="Text">What the row shows.</param>
/// <param name="Title">The tooltip: the column's label and the whole value.</param>
/// <param name="Kind">date, bool, id, number or text (a CSS hook: <c>mud-lookup-picker__cell--{kind}</c>).</param>
public sealed record LookupCell(string Text, string Title, string Kind)
{
    /// <summary>A boolean cell's value (its mark is styled apart from its label); null for other kinds.</summary>
    public bool? Flag { get; init; }
}

/// <summary>
/// Formats a lookup's result columns for the user. The server sends <see cref="LookupItem.Extra"/> with the invariant
/// culture (ISO 8601 dates, <c>true</c>/<c>false</c>); the column's type (<see cref="LookupColumn.Type"/>) says how to show
/// it: dates in the user's culture, booleans as a mark with the column's label, long identifiers shortened. A catalog from
/// a host that predates <see cref="LookupDescriptor.ColumnFields"/> gives no types: each value's type is then guessed from
/// its invariant form.
/// </summary>
public static partial class LookupCells
{
    /// <summary>Identifiers longer than this are shortened to it, with an ellipsis.</summary>
    public const int IdLength = 8;

    /// <summary>The descriptor's columns, described; guessed (type "") when the catalog does not describe them.</summary>
    public static IReadOnlyList<LookupColumn> ColumnsOf(LookupDescriptor descriptor) =>
        descriptor.ColumnFields is { Count: > 0 } described
            ? described
            : [.. descriptor.Columns.Select(c => new LookupColumn(c, c, ""))];

    /// <summary>The label in <paramref name="culture"/> (its name, then its language), or null when none was given.</summary>
    public static string? LabelIn(IReadOnlyDictionary<string, string>? labels, CultureInfo culture)
    {
        if (labels is null) return null;
        foreach (var (key, value) in labels)
            if (key.Equals(culture.Name, StringComparison.OrdinalIgnoreCase)) return value;
        foreach (var (key, value) in labels)
            if (key.Equals(culture.TwoLetterISOLanguageName, StringComparison.OrdinalIgnoreCase)) return value;
        return null;
    }

    /// <summary>The cell of one value, or null when there is nothing to show (no value, or a hidden column).</summary>
    /// <param name="label">The column's label in the user's language.</param>
    /// <param name="yes">"Yes" in the user's language (the tooltip of a true value), and <paramref name="no"/> likewise.</param>
    public static LookupCell? Format(LookupColumn column, string? raw, string label, CultureInfo culture, string yes = "Yes", string no = "No")
    {
        if (column.Display == LookupColumnDisplay.Hidden || string.IsNullOrWhiteSpace(raw)) return null;
        var type = string.IsNullOrEmpty(column.Type) ? Guess(raw) : column.Type;
        if (column.Display == LookupColumnDisplay.Id || (type is "text" or "key" && LooksLikeId(raw))) return Id(raw, label);

        switch (type)
        {
            case "bool" when bool.TryParse(raw, out var flag):
                return new LookupCell(flag ? $"✓ {label}" : $"✗ {label}", $"{label}: {(flag ? yes : no)}", "bool") { Flag = flag };

            case "date" when DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at)
                             && raw.Contains('T'):
                var local = at.ToLocalTime();
                return new LookupCell(local.ToString("g", culture), $"{label}: {local.ToString("F", culture)}", "date");

            case "date" when DateOnly.TryParseExact(raw, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day):
                return new LookupCell(day.ToString("d", culture), $"{label}: {day.ToString("D", culture)}", "date");

            case "date" when TimeOnly.TryParse(raw, CultureInfo.InvariantCulture, out var time):
                return new LookupCell(time.ToString("t", culture), $"{label}: {time.ToString("T", culture)}", "date");

            case "number" when decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var number):
                var shown = number.ToString("#,0.##########", culture);
                return new LookupCell(shown, $"{label}: {shown}", "number");

            default:
                return new LookupCell(raw, $"{label}: {raw}", "text");
        }
    }

    /// <summary>
    /// The kind of a column's cells (its header is aligned like them): from its display and type, else guessed from
    /// <paramref name="sample"/>, the first value the results give for it.
    /// </summary>
    public static string KindOf(LookupColumn column, string? sample = null)
    {
        if (column.Display == LookupColumnDisplay.Id) return "id";
        var type = !string.IsNullOrEmpty(column.Type) ? column.Type : string.IsNullOrWhiteSpace(sample) ? "text" : Guess(sample);
        if (type is "text" or "key" && sample is not null && LooksLikeId(sample)) return "id";
        return type is "date" or "bool" or "number" ? type : "text";
    }

    private static LookupCell Id(string raw, string label) =>
        new(raw.Length > IdLength ? raw[..IdLength] + "…" : raw, $"{label}: {raw}", "id");

    /// <summary>The type of a value from its invariant form (a catalog without column types).</summary>
    public static string Guess(string raw)
    {
        if (raw is "true" or "false") return "bool";
        if (IsoDate().IsMatch(raw)) return "date";
        if (decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out _) && !raw.Contains(',')) return "number";
        return "text";
    }

    /// <summary>A long opaque identifier: a GUID, or 16+ hex digits (a slug or a word is not one).</summary>
    public static bool LooksLikeId(string raw) => raw.Length >= 16 && (Guid.TryParse(raw, out _) || HexId().IsMatch(raw));

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}(T\d{2}:\d{2}(:\d{2}(\.\d+)?)?(Z|[+-]\d{2}:\d{2})?)?$")]
    private static partial Regex IsoDate();

    [GeneratedRegex("^[0-9a-fA-F]+$")]
    private static partial Regex HexId();
}
