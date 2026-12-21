import { test } from 'node:test';
import assert from 'node:assert/strict';
import { existsSync, readFileSync } from 'node:fs';
import { fileURLToPath, pathToFileURL } from 'node:url';
import * as sass from 'sass';
import { journalEntryGrid } from './plugin-core.js';
import { JOURNAL_EN, LINES_AR, LINES_EN } from './messages.js';
import {
  LINE_ERRORS, normalizeColumns, normalizeLine, isBlankLine, parseCell, scaledText, lineAmounts, validateLine, validateDocument,
  documentTotals, lineOutput,
} from './lines-model.js';
import { use, removePlugin, hasComponent } from '../core/plugins.js';
import { t, setLocale } from '../core/i18n.js';

const source = (name) => fileURLToPath(new URL(name, import.meta.url));

const LISTS = {
  items: [
    { code: 'SRV-1', name: 'Consulting hour', price: '450.00', tax: 'VAT14' },
    { code: 'SRV-2', name: 'Training day', price: '3000', tax: 'EXEMPT' },
    { code: 'ص-1', name: 'خدمة صيانة', price: '120.5', tax: 'VAT14' },
  ],
  taxes: [
    { code: 'VAT14', name: 'VAT 14%', rate: 14 },
    { code: 'EXEMPT', name: 'Exempt', rate: 0 },
  ],
};

const COLUMNS = [
  { key: 'item', title: 'Item', type: 'code', list: 'items', showName: true, required: true, fill: { description: 'name', price: 'price', tax: 'tax' } },
  { key: 'description', title: 'Description', type: 'text' },
  { key: 'quantity', title: 'Qty', role: 'quantity', postRequired: true },
  { key: 'price', title: 'Price', role: 'price', postRequired: true },
  { key: 'discount', title: 'Disc %', role: 'discount' },
  { key: 'tax', title: 'Tax', role: 'tax', list: 'taxes' },
  { key: 'total', title: 'Total', type: 'total', of: 'gross' },
];
const columns = normalizeColumns(COLUMNS, { decimals: 2 });
const line = (values, extra = {}) => normalizeLine({ values, ...extra }, columns);
const codes = (values, options = { lists: LISTS }) => validateLine(line(values), columns, options).map((e) => `${e.key}:${e.code}`);

// ───────── columns ─────────

test('columns are checked, and each gets the type and decimals its role needs', () => {
  assert.deepEqual(columns.map((c) => c.type), ['code', 'text', 'number', 'amount', 'percent', 'code', 'total']);
  assert.equal(columns[2].decimals, 3, 'a quantity has three decimals unless the page says otherwise');
  assert.equal(columns[3].decimals, 2, 'a price has the currency\'s decimals');
  assert.equal(columns[4].decimals, 2);
  assert.equal(normalizeColumns([{ key: 'q', role: 'quantity', decimals: 0 }])[0].decimals, 0);
  assert.throws(() => normalizeColumns([]), /needs columns/);
  assert.throws(() => normalizeColumns([{ key: 'a' }, { key: 'a' }]), /two columns have the key/i);
  assert.throws(() => normalizeColumns([{ key: '1a' }]), /key/);
  assert.throws(() => normalizeColumns([{ key: 'a', type: 'date' }]), /type must be/);
  assert.throws(() => normalizeColumns([{ key: 'a', role: 'price' }, { key: 'b', role: 'price' }]), /role "price"/);
  assert.throws(() => normalizeColumns([{ key: 'a', role: 'price', type: 'text' }]), /needs type "amount"/);
  assert.throws(() => normalizeColumns([{ key: 'a', role: 'size' }]), /role must be/);
});

// ───────── reading numbers ─────────

test('a quantity, a price and a percentage are read as typed, and never rounded silently', () => {
  const [, , quantity, price, discount] = columns;
  const latin = { decimal: '.', group: ',' };
  assert.deepEqual(parseCell(quantity, '2.5', latin), { n: 2500, error: null });
  assert.deepEqual(parseCell(price, '1,234.50', latin), { n: 123450, error: null });
  assert.deepEqual(parseCell(price, '٣٫٥', latin), { n: 350, error: null }, 'Arabic digits and decimal sign');
  assert.equal(parseCell(price, '1.005', latin).error, 'decimals');
  assert.equal(parseCell(quantity, '1.2345', latin).error, 'decimals');
  assert.equal(parseCell(price, '-5', latin).error, 'negative');
  assert.equal(parseCell(price, 'abc', latin).error, 'number');
  assert.equal(parseCell(discount, '100.01', latin).error, 'percent');
  assert.deepEqual(parseCell(discount, '100', latin), { n: 10000, error: null });
  assert.deepEqual(parseCell(price, '', latin), { n: null, error: null });
  assert.equal(scaledText(123450, 2), '1234.50');
  assert.equal(scaledText(5, 2), '0.05');
  assert.equal(scaledText(-5, 2), '-0.05');
  assert.equal(scaledText(7, 0), '7');
  assert.equal(scaledText(null, 2), '');
});

test('a line keeps what cannot be read instead of dropping it', () => {
  const bad = line({ item: 'SRV-1', quantity: '2', price: '1.234' });
  assert.equal(bad.invalid.price, 'decimals');
  assert.equal(bad.typed.price, '1.234');
  assert.equal(bad.cells.price, null);
  assert.equal(lineOutput(bad, columns, { lists: LISTS }).values.price, '', 'nothing wrong goes to the server');
});

// ───────── the sums ─────────

test('net, tax and total are exact, line by line', () => {
  const amounts = (values) => lineAmounts(line(values), columns, LISTS);
  assert.deepEqual(amounts({ quantity: '3', price: '10', tax: 'VAT14' }), { net: 3000, tax: 420, gross: 3420 });
  assert.deepEqual(amounts({ quantity: '2.5', price: '19.99', discount: '10' }), { net: 4498, tax: 0, gross: 4498 }, '49.975 less 10% = 44.9775 → 44.98');
  assert.deepEqual(amounts({ quantity: '1', price: '0.05', tax: 'VAT14' }), { net: 5, tax: 1, gross: 6 }, '0.007 rounds up to 0.01');
  assert.deepEqual(amounts({ quantity: '1', price: '0.03', tax: 'VAT14' }), { net: 3, tax: 0, gross: 3 }, '0.0042 rounds down to 0');
  assert.deepEqual(amounts({ quantity: '0.1', price: '0.2' }), { net: 2, tax: 0, gross: 2 }, '0.1 × 0.2 is 0.02, not 0.020000000000000004');
  assert.deepEqual(amounts({ quantity: '1', price: '100', tax: 'NOPE' }), { net: 10000, tax: 0, gross: 10000 }, 'an unknown tax code adds nothing; the check says so');
  assert.deepEqual(amounts({ price: '12.34' }), { net: 0, tax: 0, gross: 0 }, 'no quantity yet is zero, not one');
  assert.equal(lineAmounts(line({ quantity: '2' }), normalizeColumns([{ key: 'q', role: 'quantity' }]), {}), null, 'no price column, nothing to calculate');
});

test('a thousand lines of 0.10 add up to exactly 100', () => {
  const rows = Array.from({ length: 1000 }, () => line({ item: 'SRV-1', quantity: '1', price: '0.10' }));
  assert.equal(documentTotals(rows, columns, { lists: LISTS }).net, 100);
  const many = Array.from({ length: 3 }, () => line({ quantity: '1', price: '0.10', tax: 'VAT14' }));
  assert.deepEqual(documentTotals(many, columns, { lists: LISTS }), { lines: 3, net: 0.3, tax: 0.03, total: 0.33 }, 'tax rounds per line: 0.014 → 0.01 three times');
});

test('blank lines are not counted, and a total column shows the net, the tax or the gross', () => {
  const rows = [line({ item: 'SRV-1', quantity: '2', price: '450', tax: 'VAT14' }), line({}), line({ description: '  ' })];
  assert.equal(isBlankLine(rows[1], columns), true);
  assert.equal(isBlankLine(rows[2], columns), true);
  assert.deepEqual(documentTotals(rows, columns, { lists: LISTS }), { lines: 1, net: 900, tax: 126, total: 1026 });
});

// ───────── checks ─────────

test('a line is checked as it is typed, and posting asks for more than saving', () => {
  assert.deepEqual(codes({}), [], 'a blank line is not checked');
  assert.deepEqual(codes({ item: 'SRV-1', quantity: '1', price: '10' }), []);
  assert.deepEqual(codes({ quantity: '1', price: '10' }), ['item:required'], 'a line needs its item to be saved');
  assert.deepEqual(codes({ item: 'NOPE', quantity: '1', price: '10' }), ['item:codeUnknown']);
  assert.deepEqual(codes({ item: 'srv-1', quantity: '1', price: '10' }), [], 'a code is found in any case');
  assert.deepEqual(codes({ item: 'ص-1', quantity: '1', price: '10' }), []);
  assert.deepEqual(codes({ item: 'SRV-1', quantity: '1', price: '10', tax: 'VAT99' }), ['tax:codeUnknown']);
  assert.deepEqual(codes({ item: 'SRV-1', quantity: 'x', price: '10.123' }), ['quantity:number', 'price:decimals']);
  assert.deepEqual(codes({ item: 'SRV-1', discount: '120' }), ['discount:percent']);
  assert.deepEqual(codes({ item: 'SRV-1', price: '10' }, { lists: LISTS, posting: true }), ['quantity:required']);
  assert.deepEqual(codes({ item: 'SRV-1' }, { lists: LISTS, posting: true }), ['quantity:required', 'price:required']);
  assert.deepEqual(codes({ item: 'NOPE' }, { lists: {} }), [], 'without the list a code is not checked');
});

test('the document is valid when every line is, and has something to post', () => {
  const ok = [line({ item: 'SRV-1', quantity: '1', price: '10' })];
  assert.equal(validateDocument(ok, columns, { lists: LISTS, posting: true }).canPost, true);
  assert.equal(validateDocument([], columns, { lists: LISTS }).canPost, false, 'nothing to post');
  assert.equal(validateDocument([line({})], columns, { lists: LISTS }).totals.lines, 0);
  const bad = validateDocument([...ok, line({ quantity: '1', price: '1' })], columns, { lists: LISTS });
  assert.deepEqual(bad.errors, [{ row: 1, key: 'item', code: 'required' }]);
  assert.equal(bad.canPost, false);
});

test('what leaves the grid is text for the numbers, so no decimal passes through a double', () => {
  const out = lineOutput(line({ item: 'srv-1', quantity: '2', price: '450', tax: 'vat14', description: 'Day 1' }, { id: 'L1', locked: true }), columns, { lists: LISTS });
  assert.deepEqual(out, {
    id: 'L1',
    locked: true,
    values: { item: 'SRV-1', description: 'Day 1', quantity: '2.000', price: '450.00', discount: '', tax: 'VAT14' },
    net: 900,
    tax: 126,
    total: 1026,
  });
});

// ───────── the plugin ─────────

test('the plugin installs the lines grid next to the journal grid, with its texts and checks', () => {
  const record = use(journalEntryGrid);
  assert.ok(hasComponent('journal-entry-grid'));
  assert.ok(hasComponent('document-lines-grid'));
  setLocale('ar');
  assert.equal(t('lines.net'), 'الصافي');
  assert.equal(t('journal.save'), 'حفظ');
  setLocale('en');
  const options = { columns: COLUMNS, lists: LISTS };
  const checked = record.api.validateLines([{ values: { item: 'SRV-1', quantity: '2', price: '450', tax: 'VAT14' } }], options);
  assert.equal(checked.canPost, true);
  assert.equal(checked.totals.total, 1026);
  assert.equal(record.api.totalLines([{ values: { quantity: '1', price: '10' } }], options).total, 10);
  removePlugin('journal-entry-grid');
  assert.ok(!hasComponent('document-lines-grid'));
});

test('the lines grid takes nothing from MudTail modules either', () => {
  const seen = new Set();
  const visit = (file) => {
    if (seen.has(file) || !existsSync(file)) return;
    seen.add(file);
    for (const [, spec] of readFileSync(file, 'utf8').matchAll(/(?:\bfrom|\bimport)\s*\(?\s*["'](\.[^"']+)["']/g)) {
      visit(fileURLToPath(new URL(spec, pathToFileURL(file))));
    }
  };
  visit(source('./plugin-core.js'));
  for (const file of ['lines-grid.js', 'lines-model.js', 'lov.js']) assert.ok(seen.has(source(`./${file}`)), file);
  assert.deepEqual([...seen].filter((f) => !f.startsWith(source('./'))), []);
});

test('every text of the lines grid is in English and Arabic, and every one used exists', () => {
  assert.deepEqual(Object.keys(LINES_AR).sort(), Object.keys(LINES_EN).sort());
  const params = (text) => [...new Set([...JSON.stringify(text).matchAll(/\{(\w+)\}/g)].map((m) => m[1]))].sort();
  for (const key of Object.keys(LINES_EN)) assert.deepEqual(params(LINES_AR[key]), params(LINES_EN[key]), key);
  for (const code of LINE_ERRORS) assert.ok(LINES_EN[`lines.error.${code}`] || JOURNAL_EN[`journal.error.${code}`], code);
  const grid = readFileSync(source('./lines-grid.js'), 'utf8');
  for (const [, key] of grid.matchAll(/\btr\('([\w.]+)'/g)) assert.ok(JOURNAL_EN[`journal.${key}`], `journal.${key}`);
  for (const [, key] of grid.matchAll(/\bown\('([\w.]+)'/g)) assert.ok(LINES_EN[`lines.${key}`], `lines.${key}`);
  const lov = readFileSync(source('./lov.js'), 'utf8');
  for (const [, key] of lov.matchAll(/text\('(lov\.\w+)'/g)) assert.ok(LINES_EN[`lines.${key}`] || JOURNAL_EN[`journal.${key}`], key);
});

test('the lines grid styles follow the same token rules', () => {
  const css = sass.compile(source('../styles/packs/journal-entry-grid.scss')).css;
  assert.ok(css.includes('.mud-journal--lines'));
  assert.ok(css.includes('.mud-journal__summary'));
});
