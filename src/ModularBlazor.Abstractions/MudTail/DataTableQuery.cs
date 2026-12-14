using System.Globalization;

namespace soft.square.net.ModularBlazor.Abstractions.MudTail;

/// <summary>
/// The page a <see cref="MudTailDataTable"/> with ServerData asks for, in the shape of the API's PaginationFilter. Field
/// names are the columns' <c>field</c> (or <c>key</c>, when a column has no field).
/// </summary>
/// <param name="Keyword">What was typed in the search box, or null.</param>
/// <param name="SearchFields">The fields to search; null: the server's choice.</param>
/// <param name="PageNumber">From 1.</param>
/// <param name="PageSize">1 to 100.</param>
/// <param name="OrderBy">"Field" or "Field desc", in order; null: the server's own order.</param>
/// <param name="Filters">Column filters as "Field|op|value", all of which must match; null: none.</param>
public sealed record DataTableQuery(
    string? Keyword,
    IReadOnlyList<string>? SearchFields,
    int PageNumber,
    int PageSize,
    IReadOnlyList<string>? OrderBy,
    IReadOnlyList<string>? Filters)
{
    /// <summary>
    /// The query string (without "?") of an endpoint that binds [AsParameters] PaginationFilter:
    /// <c>Keyword=…&amp;PageNumber=1&amp;PageSize=10&amp;OrderBy=Date%20desc&amp;Filters=Amount%7Cgte%7C1000</c>.
    /// </summary>
    public string ToQueryString()
    {
        var parts = new List<string>();
        Add(nameof(Keyword), Keyword);
        AddAll(nameof(SearchFields), SearchFields);
        Add(nameof(PageNumber), PageNumber.ToString(CultureInfo.InvariantCulture));
        Add(nameof(PageSize), PageSize.ToString(CultureInfo.InvariantCulture));
        AddAll(nameof(OrderBy), OrderBy);
        AddAll(nameof(Filters), Filters);
        return string.Join('&', parts);

        void Add(string name, string? value)
        {
            if (!string.IsNullOrEmpty(value)) parts.Add($"{name}={Uri.EscapeDataString(value)}");
        }

        void AddAll(string name, IReadOnlyList<string>? values)
        {
            foreach (var value in values ?? []) Add(name, value);
        }
    }
}

/// <summary>One page of rows, and how many rows match in all.</summary>
public sealed record DataTablePage(IEnumerable<object> Items, long TotalCount);
