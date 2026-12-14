using System.Globalization;
using System.Text.Json;

namespace soft.square.net.ModularBlazor.Abstractions.MudTail;

/// <summary>An account <see cref="MudTailJournalGrid"/> offers and checks codes against.</summary>
public sealed record JournalAccount(string Code, string Name);

/// <summary>One line of a journal entry: a debit or a credit on an account.</summary>
public sealed record JournalLine
{
    /// <summary>Your own key of the line, given back as it was; null for a line added in the grid.</summary>
    public string? Id { get; init; }

    public string Account { get; init; } = "";

    /// <summary>The account's name. Shown as given only when the grid has no list of accounts.</summary>
    public string AccountName { get; init; } = "";

    public string Description { get; init; } = "";
    public decimal? Debit { get; init; }
    public decimal? Credit { get; init; }

    /// <summary>The line can be read, not changed or deleted.</summary>
    public bool Locked { get; init; }
}

/// <summary>The sums of an entry. <paramref name="Difference"/> is debit less credit; an entry without amounts is not balanced.</summary>
public sealed record JournalTotals(int Lines, decimal Debit, decimal Credit, decimal Difference, bool Balanced);

/// <summary>An entry as it is in the grid, without its blank lines.</summary>
public sealed record JournalEntry(IReadOnlyList<JournalLine> Rows, JournalTotals Totals);

/// <summary>
/// A problem in a line. <paramref name="Row"/> is the line's place in the grid from 0, blank lines included;
/// <paramref name="Field"/> is account, description, debit or credit; <paramref name="Code"/> is MudTail's error code
/// (number, decimals, negative, tooLarge, both, accountRequired, accountUnknown, amountRequired).
/// </summary>
public sealed record JournalProblem(int Row, string Field, string Code);

/// <summary>Why the grid refused to save or post. No errors: the entry does not balance.</summary>
public sealed record JournalRefusal(IReadOnlyList<JournalProblem> Errors, JournalTotals Totals);

/// <summary>Reads and writes the grid's JSON. Amounts go out as text, so no decimal passes through a double on the way in.</summary>
internal static class JournalJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static T? Read<T>(JsonElement payload) where T : class =>
        payload.ValueKind == JsonValueKind.Object ? payload.Deserialize<T>(Options) : null;

    public static object[] Rows(IReadOnlyList<JournalLine> lines) =>
    [
        .. lines.Select(l => new Dictionary<string, object?>
        {
            ["id"] = l.Id,
            ["account"] = l.Account,
            ["accountName"] = l.AccountName,
            ["description"] = l.Description,
            ["debit"] = l.Debit?.ToString(CultureInfo.InvariantCulture),
            ["credit"] = l.Credit?.ToString(CultureInfo.InvariantCulture),
            ["locked"] = l.Locked,
        })
    ];

    public static object[]? Accounts(IReadOnlyList<JournalAccount>? accounts) =>
        accounts is null ? null : [.. accounts.Select(a => new Dictionary<string, object?> { ["code"] = a.Code, ["name"] = a.Name })];
}
