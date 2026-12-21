// Components ▸ Plugins ▸ Journal Entry Grid: an entry to type, locked and read-only entries, a long entry, and the API.
import { use, hasPlugin, getPlugin, createComponent, createMudButton, t, formatNumber, getLocale } from 'mudtail';
import journal from 'mudtail/journal-entry-grid';
import { componentPage } from './page.js';

const ensure = () => { if (!hasPlugin('journal-entry-grid')) use(journal); };

// Sample data in both languages: account names and descriptions are the app's data, not the plugin's texts.
const CHART = [
  ['1010', 'Cash on hand', 'النقدية بالصندوق'],
  ['1020', 'Bank, current account', 'البنك، حساب جارٍ'],
  ['1100', 'Accounts receivable', 'العملاء'],
  ['1200', 'Inventory', 'المخزون'],
  ['1500', 'Office equipment', 'معدات مكتبية'],
  ['2010', 'Accounts payable', 'الموردون'],
  ['2100', 'VAT payable', 'ضريبة القيمة المضافة المستحقة'],
  ['3000', 'Share capital', 'رأس المال'],
  ['4000', 'Sales revenue', 'إيرادات المبيعات'],
  ['5000', 'Cost of goods sold', 'تكلفة البضاعة المباعة'],
  ['6010', 'Salaries', 'الرواتب'],
  ['6020', 'Rent', 'الإيجار'],
  ['6030', 'Electricity and water', 'الكهرباء والمياه'],
  ['6040', 'Office supplies', 'مستلزمات مكتبية'],
];
const pick = (en, ar) => (getLocale().startsWith('ar') ? ar : en);
const accounts = () => CHART.map(([code, en, ar]) => ({ code, name: pick(en, ar) }));

const log = (text) => {
  const p = document.createElement('p');
  p.className = 'cp-tree-log';
  p.setAttribute('role', 'status');
  p.textContent = text;
  return p;
};
const money = (n) => formatNumber(n, { minimumFractionDigits: 2, maximumFractionDigits: 2 });

/** An entry to finish: it is out of balance by the VAT line. The "server" answers after a moment. */
function mountEntry(el) {
  ensure();
  const host = document.createElement('div');
  const status = log(t('demo.je.hint', {}, 'The entry is out of balance. Add the VAT line (account 2100, credit 150.00), then post it.'));
  const timers = new Set();
  const later = (fn) => { const id = setTimeout(() => { timers.delete(id); fn(); }, 600); timers.add(id); };
  const grid = createComponent('journal-entry-grid', host, {
    accounts: accounts(),
    pageSize: 6,
    rows: [
      { account: '1020', description: pick('Invoice 4471 paid', 'سداد الفاتورة 4471'), debit: 1150 },
      { account: '4000', description: pick('Invoice 4471', 'الفاتورة 4471'), credit: 1000 },
    ],
  }, {
    save: ({ rows }) => { status.textContent = t('demo.je.save', { count: rows.length }, 'save: {count} lines for your server.'); later(() => grid.markSaved()); },
    post: ({ totals }) => { status.textContent = t('demo.je.post', { amount: money(totals.debit) }, 'post: {amount} on each side.'); later(() => grid.markPosted()); },
    invalid: ({ errors, totals }) => { status.textContent = t('demo.je.invalid', { count: errors.length, amount: money(Math.abs(totals.difference)) }, 'invalid: {count} problems, difference {amount}.'); },
  });
  el.append(host, status);
  return () => { timers.forEach(clearTimeout); grid.dispose(); };
}

/** Rows from another system are locked; the rest can be changed. */
function mountLocked(el) {
  ensure();
  const host = document.createElement('div');
  const grid = createComponent('journal-entry-grid', host, {
    accounts: accounts(),
    pageSize: 4,
    posting: false,
    rows: [
      { account: '6010', description: pick('Payroll, from HR', 'الرواتب، من الموارد البشرية'), debit: 48200, locked: true },
      { account: '1020', description: pick('Payroll, from HR', 'الرواتب، من الموارد البشرية'), credit: 48200, locked: true },
      { account: '6040', description: pick('Printer paper', 'ورق للطابعة'), debit: 85.5 },
      { account: '1010', description: pick('Printer paper', 'ورق للطابعة'), credit: 85.5 },
    ],
  });
  let readOnly = false;
  const toggle = createMudButton({
    variant: 'outlined', size: 'small', text: t('demo.je.readOnly', {}, 'Make it read-only'),
    onClick: () => {
      readOnly = !readOnly;
      grid.setReadOnly(readOnly);
      toggle.lastElementChild.textContent = readOnly ? t('demo.je.editable', {}, 'Allow changes again') : t('demo.je.readOnly', {}, 'Make it read-only');
    },
  });
  const bar = document.createElement('div');
  bar.className = 'cp-row mb-4';
  bar.append(toggle);
  el.append(bar, host);
  return () => grid.dispose();
}

/** Forty lines in a block of eight. */
function mountLong(el) {
  ensure();
  const host = document.createElement('div');
  const expenses = ['6010', '6020', '6030', '6040', '5000'];
  const rows = Array.from({ length: 20 }, (_, i) => {
    const amount = 120 + i * 37.25;
    const description = pick(`Branch ${i + 1}`, `الفرع ${i + 1}`);
    return [{ account: expenses[i % expenses.length], description, debit: amount }, { account: '1020', description, credit: amount }];
  }).flat();
  const grid = createComponent('journal-entry-grid', host, { accounts: accounts(), rows, pageSize: 8 });
  el.append(host);
  return () => grid.dispose();
}


const ITEMS = [
  ['SRV-1', 'Consulting hour', 'ساعة استشارات', '450.00', 'VAT14'],
  ['SRV-2', 'Training day', 'يوم تدريب', '3000.00', 'EXEMPT'],
  ['GDS-1', 'Printer paper, box', 'ورق طابعة، علبة', '85.50', 'VAT14'],
];
const lineLists = () => ({
  items: ITEMS.map(([code, en, ar, price, tax]) => ({ code, name: pick(en, ar), price, tax })),
  taxes: [{ code: 'VAT14', name: pick('VAT 14%', 'ضريبة 14%'), rate: 14 }, { code: 'EXEMPT', name: pick('Exempt', 'معفى'), rate: 0 }],
});
const lineColumns = () => [
  { key: 'item', title: pick('Item', 'الصنف'), list: 'items', type: 'code', showName: true, required: true, width: 28, fill: { description: 'name', price: 'price', tax: 'tax' } },
  { key: 'description', title: pick('Description', 'البيان') },
  { key: 'quantity', title: pick('Qty', 'الكمية'), role: 'quantity', postRequired: true, width: 20 },
  { key: 'price', title: pick('Price', 'السعر'), role: 'price', postRequired: true, width: 26 },
  { key: 'discount', title: pick('Disc %', 'خصم %'), role: 'discount', width: 20 },
  { key: 'tax', title: pick('Tax', 'الضريبة'), role: 'tax', list: 'taxes', width: 26 },
  { key: 'total', title: pick('Total', 'الإجمالي'), type: 'total', of: 'gross', width: 30 },
];

/** Invoice lines: choosing an item fills the description, the price and the tax; the sums are exact. */
function mountInvoice(el) {
  ensure();
  const host = document.createElement('div');
  const status = log(t('demo.lines.hint', {}, 'Type SRV-1 in the item column, or press F9, then a quantity. Net, tax and total are calculated for you.'));
  const grid = createComponent('document-lines-grid', host, {
    columns: lineColumns(),
    lists: lineLists(),
    pageSize: 5,
    rows: [{ values: { item: 'SRV-1', description: pick('Consulting hour', 'ساعة استشارات'), quantity: '2', price: '450.00', tax: 'VAT14' } }],
  }, {
    save: ({ rows }) => { status.textContent = t('demo.lines.save', { count: rows.length }, 'save: {count} lines for your server.'); grid.markSaved(); },
    post: ({ totals }) => { status.textContent = t('demo.lines.post', { amount: money(totals.total) }, 'post: total {amount}.'); grid.markPosted(); },
  });
  el.append(host, status);
  return () => grid.dispose();
}

/** The rules without the grid. */
function mountApi(el) {
  ensure();
  const result = getPlugin('journal-entry-grid').validate(
    [{ account: '1010', debit: 100 }, { account: '4000', credit: 90 }, { credit: 10 }],
    { accounts: accounts() },
  );
  const pre = document.createElement('pre');
  pre.className = 'cp-tree-log';
  pre.dir = 'ltr';
  pre.style.whiteSpace = 'pre-wrap';
  pre.textContent = JSON.stringify(result, null, 2);
  el.append(pre);
}

export const JOURNAL_ENTRY_GRID_PAGE = {
  id: 'journal-entry-grid', label: 'Journal Entry Grid', icon: 'fileSheet',
  render: () => componentPage({
    title: 'Journal Entry Grid', trail: ['Components', 'Plugins'], kinds: ['Plugin', 'JS', 'Blazor'],
    lead: 'A data-entry block for accounting screens, in the style of an Oracle Forms tabular form: one row per line of the entry, a marker on the current record, a list of accounts, checks on every row, and a balance before posting. Everything works from the keyboard, and in Arabic, right to left.',
    examples: [
      {
        title: 'An entry to finish',
        description: 'Type a code or press F9 for the list, Tab to the next field, Enter to go down. A row with both a debit and a credit, or an amount without an account, is marked as you type. <strong>Save</strong> takes an entry that does not balance yet; <strong>Post</strong> does not.',
        code: `
          import { use, createComponent } from 'mudtail';
          import journal from 'mudtail/journal-entry-grid';

          use(journal);
          const grid = createComponent('journal-entry-grid', host, {
            accounts: [{ code: '1020', name: 'Bank' }, { code: '4000', name: 'Sales revenue' }],
            rows: [{ account: '1020', description: 'Invoice 4471 paid', debit: 1150 }],
            pageSize: 6,
          }, {
            save: async ({ rows, totals }) => { await api.saveDraft(rows); grid.markSaved(); },
            post: async ({ rows, totals }) => { await api.post(rows); grid.markPosted(); },   // read-only from here
            invalid: ({ errors, totals }) => …,
          });`,
        mount: mountEntry,
      },
      {
        title: 'Locked rows and read-only entries',
        description: 'A locked row can be read and copied, but not changed or deleted. A read-only entry locks every row and turns the actions off; the keys that move between rows still work.',
        code: `
          createComponent('journal-entry-grid', host, {
            accounts,
            posting: false,                                   // no Post button
            rows: [{ account: '6010', debit: 48200, locked: true }, { account: '6040', debit: 85.5 }],
          });
          grid.lockRow(2);
          grid.setReadOnly(true);`,
        mount: mountLocked,
      },
      {
        title: 'A long entry',
        description: 'The block shows <code>pageSize</code> rows and scrolls inside; the header and the totals stay in view. Page Up and Page Down move by one block.',
        code: `
          createComponent('journal-entry-grid', host, { accounts, rows, pageSize: 8 });`,
        mount: mountLong,
      },
      {
        title: 'Document lines',
        description: 'The same block for invoices, bills, orders and stock moves, with the columns your page defines. A column with a <code>role</code> (quantity, price, discount, tax) takes part in the calculation: net = quantity × price less the discount, tax = net × the tax code\'s rate, each rounded to the currency per line, so the lines add up to the document exactly. Choosing an item fills the description, price and tax if they are empty.',
        code: `
          createComponent('document-lines-grid', host, {
            columns: [
              { key: 'item', list: 'items', type: 'code', showName: true, required: true, fill: { price: 'price', tax: 'tax' } },
              { key: 'quantity', role: 'quantity', postRequired: true },
              { key: 'price', role: 'price', postRequired: true },
              { key: 'tax', role: 'tax', list: 'taxes' },           // taxes: [{ code, name, rate: 14 }]
              { key: 'total', type: 'total', of: 'gross' },
            ],
            lists: { items, taxes },
            rows: [{ values: { item: 'SRV-1', quantity: '2', price: '450.00', tax: 'VAT14' } }],
          }, { post: ({ rows, totals }) => … });   // values are text, so no decimal passes through a double`,
        mount: mountInvoice,
      },
      {
        title: 'The same checks without the grid',
        description: 'For an import or a summary: plain rows in, the problems and the totals out.',
        code: `
          getPlugin('journal-entry-grid').validate([
            { account: '1010', debit: 100 },
            { account: '4000', credit: 90 },
            { credit: 10 },
          ], { accounts });`,
        mount: mountApi,
      },
      {
        title: 'Blazor',
        description: 'Load the plugin once, then create the grid from C#. Check the entry again on the server: these checks only help the person typing.',
        language: 'Razor / C#',
        code: `
          <div @ref="host"></div>

          @code {
              ElementReference host;
              IJSObjectReference? grid;

              protected override async Task OnAfterRenderAsync(bool firstRender)
              {
                  if (!firstRender) return;
                  var mud = await JS.InvokeAsync<IJSObjectReference>("moduleHost.get", "Layouts.Default");
                  await mud.InvokeAsync<JsonElement>("loadPlugin", "./_content/MyCompany.Plugins/mudtail.journal-entry-grid.js");
                  grid = await mud.InvokeAsync<IJSObjectReference>("create", "journal-entry-grid", host,
                      new { accounts = Accounts, rows = Entry.Lines, decimals = 2 }, DotNetObjectReference.Create(this));
              }

              [JSInvokable] public async Task OnMudEvent(string name, JsonElement payload)
              {
                  if (name != "post") return;
                  var error = await Ledger.PostAsync(payload.GetProperty("rows"));
                  if (error is null) await grid!.InvokeVoidAsync("markPosted");
                  else await grid!.InvokeVoidAsync("setMessage", error, "error");
              }

              public async ValueTask DisposeAsync() { if (grid is not null) await grid.InvokeVoidAsync("dispose"); }
          }`,
      },
    ],
    api: [
      { title: 'Keys', rows: [
        ['Tab, Shift + Tab', 'The next or previous field.'],
        ['Enter, ↓, ↑', 'The same field on the next or previous row. Enter on the last row adds a row.'],
        ['Page Up, Page Down', 'One block of rows up or down; also Ctrl + ↑ and Ctrl + ↓.'],
        ['Insert', 'A new row under the current one.'],
        ['Ctrl + Delete', 'Delete the current row.'],
        ['F9, Alt + ↓', 'The list of accounts.'],
        ['Ctrl + S', 'Save.'],
      ] },
      { title: 'Options', rows: [
        ['accounts', '<code>{ code, name }</code> for every account that can be used. Without it, codes are not checked and there is no list.'],
        ['rows', '<code>{ id?, account, accountName?, description?, debit?, credit?, locked? }</code>. Amounts are numbers.'],
        ['pageSize', 'How many rows the block shows, and how far Page Up and Page Down go (default 8).'],
        ['decimals', 'Decimals of the currency (default 2).'],
        ['readOnly, posting, label', 'A read-only entry; <code>false</code> for no Post button; the name screen readers give the grid.'],
      ] },
      { title: 'Events and methods', rows: [
        ['save, post', '<code>{ rows, totals }</code>, after the checks. Answer with <code>markSaved()</code> or <code>markPosted()</code>, or with <code>setMessage(text, \'error\')</code>.'],
        ['invalid', '<code>{ errors, totals }</code> when an entry is refused; the cursor goes to the first problem.'],
        ['change, navigate', '<code>{ rows, totals }</code> on every change; <code>{ index }</code> when the current row changes.'],
        ['getRows(), setRows(list), addRow(values, index?), deleteRow(index)', 'Read or change the rows. Blank rows are left out of <code>getRows()</code> and of the events.'],
        ['lockRow(index, locked?), setReadOnly(value), setAccounts(list), setPageSize(size)', 'Change the state of the grid.'],
        ['validate(), totals(), isDirty(), currentRow(), focusRow(index, field?)', 'The checks for posting, the sums, whether there are unsaved changes, and the cursor.'],
        ['save(), post(), dispose()', 'The same as the buttons; remove the grid.'],
      ] },
      { title: 'Plugin', rows: [
        ['use(journal)', 'From <code>mudtail/journal-entry-grid</code>, with its styles inside. With MudTail Lite: <code>journalEntryGrid</code> from <code>mudtail/lite/journal-entry-grid</code> and the stylesheet <code>mudtail/lite/plugins/journal-entry-grid.css</code>.'],
        ['Tokens', '<code>--mud-journal-row-height</code> and <code>--mud-journal-unit</code> set the sizes; colours come from the palette.'],
      ] },
    ],
  }),
};
