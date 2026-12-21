---
title: Journal Entry Grid
description: "A keyboard-driven debit and credit grid for accounting screens, as a MudTail plugin and as the Blazor component MudTailJournalGrid."
sidebar:
  order: 20
---

The `journal-entry-grid` plugin (`src/MudTail/src/journal-entry-grid/`) is a data-entry block for journal entries, in
the style of an Oracle Forms tabular form: account code, account name, description, debit and credit, with a marker on
the current record, a list of accounts, checks on every row, running totals and a balance check before posting. Labels
are English and Arabic, it works right to left and reads Arabic-Indic digits.

:::caution
The grid's checks help the person typing. **The server must check the entry again.**
:::

## Blazor

`UI.MudTail` ships the plugin and loads it with the first grid. The component is in
`soft.square.net.ModularBlazor.Abstractions.MudTail`.

```razor
<MudTailJournalGrid @ref="_grid" Accounts="_accounts" Rows="_lines" OnSave="SaveAsync" OnPost="PostAsync" />

@code {
    private MudTailJournalGrid _grid = default!;
    private IReadOnlyList<JournalAccount> _accounts = [new("1020", "Bank"), new("4000", "Sales revenue")];
    private IReadOnlyList<JournalLine> _lines =
        [new() { Account = "1020", Description = "Invoice 4471 paid", Debit = 1150m }];

    private async Task SaveAsync(JournalEntry entry)
    {
        await Ledger.SaveDraftAsync(entry.Rows);          // Ledger is your own service
        await _grid.MarkSavedAsync();
    }

    private async Task PostAsync(JournalEntry entry)
    {
        var problem = await Ledger.PostAsync(entry.Rows); // the server checks everything again
        if (problem is null) await _grid.MarkPostedAsync();   // read-only from here
        else await _grid.ShowMessageAsync(problem);
    }
}
```

| Parameter | Meaning |
| --- | --- |
| `Rows` | The lines (`Id`, `Account`, `AccountName`, `Description`, `Debit`, `Credit`, `Locked`); amounts are `decimal?` |
| `Accounts` | `JournalAccount(Code, Name)`. Null: any code is taken and there is no list |
| `Decimals` (2), `PageSize` (8), `Posting` (true) | Read when the grid is created |
| `ReadOnly`, `Label` | A read-only entry; the accessible name |
| `OnSave`, `OnPost` | Receive a `JournalEntry` (`Rows`, `Totals`) |
| `OnChange`, `OnRefused` | Every keystroke; a refused save or post |

- **Methods:** `GetRowsAsync`, `SetRowsAsync`, `IsDirtyAsync`, `MarkSavedAsync`, `MarkPostedAsync`,
  `ShowMessageAsync(text, tone)`, `FocusRowAsync(index, field)`.
- A re-render with the same lines keeps what was typed. A `Rows` list with **other** content replaces it.
- While a save or post handler runs, another save or post is ignored.
- With a missing or older `UI.MudTail`, the component shows a message.

## JavaScript

```js
import { use, createComponent } from 'mudtail';
import journal from 'mudtail/journal-entry-grid';   // or loadPlugin('./mudtail.journal-entry-grid.js')

use(journal);
const grid = createComponent('journal-entry-grid', host, {
  accounts: [{ code: '1020', name: 'Bank' }, { code: '4000', name: 'Sales revenue' }],
  rows: [{ account: '1020', description: 'Invoice 4471 paid', debit: 1150 }],
  pageSize: 6,
}, {
  save: async ({ rows, totals }) => { await api.saveDraft(rows); grid.markSaved(); },
  post: async ({ rows, totals }) => { await api.post(rows); grid.markPosted(); },
  invalid: ({ errors, totals }) => console.log(errors),
});
```

Options: `accounts`, `rows`, `decimals` (0 to 8, default 2), `pageSize` (1 to 100, default 8), `readOnly`, `posting`
(`false` hides Post) and `label`. Other methods: `getRows`, `setRows`, `addRow`, `deleteRow`, `lockRow`,
`setReadOnly`, `setAccounts`, `validate`, `totals`, `setMessage`, `dispose`. Other events: `change`, `navigate`.

With MudTail Lite, use `journalEntryGrid` from `mudtail/lite/journal-entry-grid` and the stylesheet
`mudtail/lite/plugins/journal-entry-grid.css`. The [Bootstrapper](/guides/mudtail-bootstrapper/) includes the grid as
`journal-entry-grid`.

## Keys

| Key | Action |
| --- | --- |
| Tab, Shift+Tab | Next or previous field |
| Enter, Down, Up | Same field on the next or previous row; Enter on the last row adds one |
| Page Up, Page Down, Ctrl+Up, Ctrl+Down | One block of rows |
| Insert | New row under the current one |
| Ctrl+Delete | Delete the current row (there is **no undo**) |
| F9, Alt+Down | List of accounts, searchable by code or name |
| Ctrl+S | Save |

## Rules

- A row has a debit or a credit, not both. An amount needs an account that is in the list.
- **Save** accepts an entry that does not balance yet (a draft). **Post** requires a balance, and an amount on every
  row.
- Sums are added in minor units, so they are exact. A misplaced separator such as `1,5` in English is an error.
- Blank rows are not checked, counted or sent. Locked rows and read-only entries can still be read with the keyboard.

The same rules work without a grid: `getPlugin('journal-entry-grid').validate(rows, { accounts })`, or `validateEntry`
and `totals` exported by `mudtail/journal-entry-grid`.

## Document lines

The same plugin builds the lines of an invoice, a bill, an order or a stock move: `<MudTailLinesGrid>` in Blazor, or
`createComponent('document-lines-grid', …)`. It has the journal grid's keys (Tab, Enter, F9, Insert, Ctrl+S), checks and
locked or read-only lines. The columns are the page's: `Text`, `Code` (a list, F9), `Number`, `Amount`, `Percent` and a
calculated `Total`.

```razor
<MudTailLinesGrid Columns="_columns" Lists="_lists" Rows="_invoice.Lines" OnSave="SaveAsync" OnPost="PostAsync" />

private static readonly DocumentColumn[] _columns =
[
    new() { Key = "item", Type = DocumentColumnType.Code, List = "items", ShowName = true, Required = true,
            Fill = new Dictionary<string, string> { ["price"] = "price", ["tax"] = "tax" } },
    new() { Key = "quantity", Role = DocumentColumnRole.Quantity, PostRequired = true },
    new() { Key = "price", Role = DocumentColumnRole.Price, PostRequired = true },
    new() { Key = "tax", Role = DocumentColumnRole.Tax, List = "taxes" },
    new() { Key = "total", Type = DocumentColumnType.Total, Of = DocumentTotalOf.Gross },
];
```

- A column with a `Role` takes part in the calculation: net = quantity × price less the discount percent, tax = net × the
  tax code's `rate` (a field of the tax list's item), each rounded to the currency **per line**, so the lines add up to
  the document. The sums use whole numbers, never a double.
- Values are **text** with a decimal point (`"450.00"`); read one with `line.Decimal("price")`. Net, tax and total come on
  each line the grid gives you, and `Totals` has the document's.
- Choosing an item (typing its code, or F9) fills the columns named in `Fill` when they are empty.
- The grid's sums help the person typing. **The server calculates and checks again.**

## Limits

- Not tested with a real screen reader, and contrast was not measured.
- The Lite part and the built plugin file were not tried in a page. The Blazor component was tried in a small
  WebAssembly app, not in the full host app.

The demo page is **Components ▸ Plugins ▸ Journal Entry Grid** (`npm run dev` in `src/MudTail`).
