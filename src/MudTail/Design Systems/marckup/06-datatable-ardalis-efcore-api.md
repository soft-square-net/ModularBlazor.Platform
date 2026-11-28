# MudTail: Data Table (MudDataTable), Ardalis Specifications, EF Core Filtering and CRUD

> Standalone knowledge file covering `MudDataTable` (client and server modes, search, filters, sort, paging, selection, create/edit/delete, actions) and the .NET side: the `PaginationFilter.Filters` extension, `Query.SearchBy`/`FilterBy` for Ardalis specifications on EF Core (PostgreSQL), and the Blazor round-trip.

## 1. Architectural decisions and business logic

- **One query model for both modes:** `{ keyword, searchFields, filters: [{ field, op, value }], orderBy: ['Views desc'], pageNumber, pageSize }`.
  - In **client mode**, `applyQuery` evaluates it in the browser under the same rules as the server.
  - In **server mode**, `toPaginationFilterParams` sends exactly the query string that `[AsParameters] PaginationFilter` already binds, and the table reads the existing `PagedResponse<T>`.
- **Extend the backend's existing filter instead of inventing a new one.** `PaginationFilter` (used by the Users and Tenants endpoints) only had keyword, paging and sorting. It gained **`Filters: string[]`** in the form **`Field|op|value`**.
  - Every spec that calls `Query.SearchBy(filter)`, including everything built on `EntitiesByPaginationFilterSpec`, gets column filtering with no change.
- **Shared rules on both sides:**
  - The keyword is a case-insensitive "contains" over the text columns.
  - All filters must match, and text comparisons ignore case.
  - Unknown or invalid input is **ignored, not rejected** (like unknown `OrderBy` fields).
  - Enums match by name; dates are UTC.
- **Security on the server:**
  - Only real, readable, mapped scalar properties are used.
  - Values are converted to the property type and become **SQL parameters** (never concatenated).
  - `RestrictTo(fields)` drops filters, search fields and order-bys on columns outside the allowed list, so password hashes and connection strings can't be probed.
- **The table never calls the API itself in Blazor**, because it doesn't have the user's login token.
  - It raises `query` with a `requestId` and a ready `PaginationFilter`.
  - .NET calls the API with its authorised `HttpClient` and answers with `setPage` or `failPage`.
  - Late answers to queries that were replaced are ignored. In browser server mode, a newer search aborts the previous fetch.
- **CRUD has three modes** (`crud`):
  - `'dotnet'` (the Blazor default): raise events, and .NET answers.
  - `'rest'`: POST / PUT / DELETE on `server.url`.
  - `'client'`: edit local rows.
- **Accessibility:** a real `<table>` with `aria-sort`, a live result count and a keyboard pager. On phones, rows become labelled cards. It mirrors in RTL and follows the theme.

## 2. Working code

### JavaScript

```js
import { MudDataTable } from 'mudtail';

const table = new MudDataTable({
  caption: 'Articles',
  columns: [
    { key: 'title', field: 'Title', title: 'Title' },                                   // text: keyword-searched
    { key: 'section', field: 'Section', title: 'Section', type: 'enum', options: ['News', 'Sport'] },
    { key: 'views', field: 'Views', title: 'Views', type: 'number', format: 'integer' },
    { key: 'publishedOnUtc', field: 'PublishedOnUtc', title: 'Published', type: 'date' },
  ],
  data: rows,                                     // client side, or:
  // server: { url: '/api/v1/articles' },         // GET ?Keyword=…&Filters=Views|gte|1000 → PagedResponse<T>
  create: true,                                   // "New" button → MudEditForm dialog
  actions: ['edit', 'delete',
    { id: 'feature', label: 'Feature', icon: 'star', color: 'warning', show: (row) => !row.featured,
      onClick: (row, table) => table.updateRow({ ...row, featured: true }) }],
  actionsDisplay: 'icons',                        // 'icons' | 'buttons' | 'menu' (one ⋮ per row; arrows, Home/End, Esc)
  editor: { fields: [{ key: 'title', label: 'Title', required: true, maxLength: 120, span: 2 }] },
  onCreate: (model) => api.create(model),         // saved row, or { errors: { title: 'Already used' } }, or throw
  onUpdate: (model, row) => api.update(row.id, model),
  onDelete: (row) => api.remove(row.id),
  confirmDelete: true,                            // or false, or (row) => 'question'
  onRowsChange: ({ type, row, key }) => …,
});
host.appendChild(table.getElement());
```

- **Custom columns without the actions column:** any element in a cell with `data-dt-action="edit" | "delete" | "<custom id>"` runs that action on its row. This works for icon buttons from `render(value, row, table)` and for Razor markup.
- **From code:** `openCreate(defaults)`, `openEdit(row | key)`, `deleteRow(row | key)`, `runAction(id, row | key)`, and `addRow`, `updateRow`, `removeRow` (client mode).
- **Editor fields** default to one per column, typed by the column: enum → select, boolean → switch, date → date. Use `editable: false` to leave a column out.
- **Other features:** filter panel with removable chips; Shift+click a header for multi-sort; rows-per-page; selection that survives paging; loading and error states with "Try again"; an empty state with "Clear filters".

Query helpers (`src/datatable/query.js`): `createQuery`, `getValue`, `matchesFilter`, `parseOrder`, `applyQuery`, `toFilterStrings`, `toPaginationFilterParams`, `toPaginationFilter`, `fromPagedResponse`, `OPERATORS`, `OPERATORS_BY_TYPE`.

### .NET: the filter (`src/api/_Framework/Core/Pagination/Pagination.cs`)

```csharp
public class BaseFilter
{
    public string? Keyword { get; set; }
    public string[]? SearchFields { get; set; }
    /// Field|operator|value, e.g. Views|gte|1000, Section|in|Sport,Culture, PublishedOnUtc|lt|2026-01-01, DeletedOnUtc|isnull|
    public string[]? Filters { get; set; }
}

public sealed record FilterClause(string Field, string Operator, string Value)
{
    public static readonly string[] Operators =
        ["eq", "neq", "contains", "startswith", "endswith", "gt", "gte", "lt", "lte", "in", "isnull", "notnull"];
    public static bool TryParse(string? text, out FilterClause clause) { /* Split('|', 3): the value may contain '|' */ }
}

public class PaginationFilter : BaseFilter
{
    public const int DefaultPageSize = 10, MaxPageSize = 100;
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = DefaultPageSize;
    public string[]? OrderBy { get; set; }                 // ["Name", "CreatedOnUtc desc"]
    public PaginationFilter RestrictTo(params string[] fields) { /* drops search fields, filters and order-bys outside the list (Id allowed) */ }
}
```

### .NET: the specification extensions (`Core/Specifications/SpecificationBuilderExtensions.cs`)

```csharp
public static ISpecificationBuilder<T> SearchBy<T>(this ISpecificationBuilder<T> query, BaseFilter? filter)
    => filter is null ? query : query.SearchByKeyword(filter.Keyword, filter.SearchFields).FilterBy(filter.Filters);
// FilterBy builds Expression trees per clause: EqualTo / Compare / In / string methods, with values from
// Parameter(type, underlying, text) → TryConvert (enums by name, DateTime as UTC). The constants are captured
// through holder objects, so EF Core sends them as SQL parameters. Also: SearchByKeyword, OrderByFields, PaginateBy, Normalize.
```

### Endpoint and spec

```csharp
group.MapGet("/", async ([AsParameters] PaginationFilter filter, ISender sender, CancellationToken ct) => …)
     .Produces<PagedResponse<ArticleDto>>();

var filter = q.Filter.RestrictTo("Title", "Section", "Views", "PublishedOnUtc");
return articles.PaginatedListAsync(new ArticlesByPaginationFilterSpec(filter), filter, ct);
```

### Blazor round-trip

```csharp
_table = await mud.InvokeAsync<IJSObjectReference>("create", "datatable", host,
    new { columns, serverSide = true, create = true, actions = new object[] { "edit", "delete" } },
    DotNetObjectReference.Create(this));

[JSInvokable] public async Task OnMudEvent(string name, JsonElement payload)
{
    switch (name)
    {
        case "query":   // { requestId, query, filter } — filter is a ready PaginationFilter
            var page = await Api.GetArticlesAsync(payload.GetProperty("filter").Deserialize<PaginationFilter>()!);
            await _table!.InvokeVoidAsync("setPage", payload.GetProperty("requestId").GetString(), page.Items, page.TotalCount);
            break;      // on failure: failPage(requestId, message)
        case "create": case "update": case "delete":   // { requestId, model/row/key }
            // success: completeEdit(requestId, savedRow); validation: failEdit(requestId, message, problem.Errors)
            break;
        case "action": /* { action, key, row } */ break;
    }
}
```

Other events: `rowclick`, `selection` and `changed`. Handle methods: `setData`, `setPage`, `failPage`, `reload`, `setQuery`, `getQuery`, `getSelection`, `clearSelection`, `openCreate`, `openEdit`, `deleteRow`, `completeEdit`, `failEdit`, `addRow`, `updateRow`, `removeRow`, `dispose`.

## 3. Bugs fixed, verification and edge cases

- **Selection count didn't update.** `_emitSelection` now calls `_renderFooter`.
- **A 400 `ValidationProblemDetails`** from `rest` mode becomes field errors, and the dialog stays open.
- **Many actions widen the column,** so the table scrolls sideways on narrow screens. Use `actionsDisplay: 'menu'`.
- **Verification:**
  - 21 JS tests for the query logic.
  - 23 .NET cases run against the real `PaginationFilter` and specs in a throwaway project.
  - With the **PostgreSQL** provider, every filter produced a **parameterized** SQL condition.
  - The JS and .NET suites share the same sample rows and expected results.
- **A stale `requestId` answer is ignored.** Always echo the `requestId` you received.
- **Don't trust the column list:** always `RestrictTo` on entities with sensitive columns.

## 4. Pending tasks and next steps

- [ ] No real API endpoint or Blazor page uses the table yet. Wire a real module, for example articles or posts.
- [ ] Regenerate the Blazor app's generated API client so `PaginationFilter.Filters` exists in C#.
- [ ] Optional: date-range and multi-select filter UIs per column type.
