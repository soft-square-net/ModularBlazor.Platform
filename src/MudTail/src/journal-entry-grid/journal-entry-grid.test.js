import { test } from 'node:test';
import assert from 'node:assert/strict';
import { existsSync, readFileSync } from 'node:fs';
import { fileURLToPath, pathToFileURL } from 'node:url';
import * as sass from 'sass';
import { journalEntryGrid } from './plugin-core.js';
import { JOURNAL_AR, JOURNAL_EN } from './messages.js';
import {
  FIELDS, ROW_ERRORS, normalizeDigits, separatorsFor, parseAmount, normalizeRow, isBlank, findAccount, filterAccounts,
  validateRow, validateEntry, totals, commandFor, targetRow,
} from './model.js';
import { use, removePlugin, hasComponent } from '../core/plugins.js';
import { t, setLocale } from '../core/i18n.js';
import { getIconSvg } from '../core/icons.js';

const source = (name) => fileURLToPath(new URL(name, import.meta.url));

const ACCOUNTS = [
  { code: '1010', name: 'Cash' },
  { code: '1020', name: 'Bank' },
  { code: '2010', name: 'Accounts payable' },
  { code: 'A-100', name: 'إيرادات المبيعات' },
];
const row = (values) => normalizeRow(values);
const codes = (values, options = { accounts: ACCOUNTS }) => validateRow(row(values), options).map((e) => `${e.field}:${e.code}`);

// ───────── amounts ─────────

test('amounts are read as typed, with groups, and an empty text is no amount', () => {
  const value = (text, options) => parseAmount(text, options).value;
  assert.equal(value('1234.5'), 1234.5);
  assert.equal(value('1,234.50'), 1234.5);
  assert.equal(value('1,234,567'), 1234567);
  assert.equal(value('.5'), 0.5);
  assert.equal(value('12.'), 12);
  assert.equal(value('12.500'), 12.5, 'zeros at the end are not extra decimals');
  assert.deepEqual(parseAmount('  '), { value: null, error: null });
  assert.equal(value('0'), 0);
});

test('a misplaced separator is an error, never another amount', () => {
  for (const text of ['1,5', '1,23,456', '1234,567', ',5', '1.2.3', 'abc', '1e5', '12x', '.', '-']) {
    assert.deepEqual(parseAmount(text), { value: null, error: 'number' }, text);
  }
});

test('too many decimals, negative and too large amounts each have their own error', () => {
  assert.equal(parseAmount('1.234').error, 'decimals');
  assert.equal(parseAmount('1.234', { decimals: 3 }).value, 1.234);
  assert.equal(parseAmount('5.5', { decimals: 0 }).error, 'decimals');
  assert.equal(parseAmount('-5').error, 'negative');
  assert.equal(parseAmount('−5').error, 'negative');
  assert.equal(parseAmount('-0').value, 0);
  assert.equal(parseAmount('99999999999999999').error, 'tooLarge');
});

test('Arabic-Indic and Persian digits and separators are read', () => {
  assert.equal(parseAmount('١٬٢٣٤٫٥٠').value, 1234.5);
  assert.equal(parseAmount('۱۲۳٫۴').value, 123.4);
  assert.equal(parseAmount('‏١٢٣').value, 123);
  assert.equal(normalizeDigits('١٠١٠'), '1010');
});

test('a locale brings its own separators', () => {
  const de = separatorsFor('de');
  assert.deepEqual(de, { decimal: ',', group: '.' });
  assert.equal(parseAmount('1.234,50', { separators: de }).value, 1234.5);
  assert.equal(parseAmount('1.5', { separators: de }).error, 'number');
  assert.deepEqual(separatorsFor('ar-u-nu-arab'), { decimal: '.', group: ',' });
  const fr = separatorsFor('fr'); // its group is a narrow space, which parseAmount drops
  assert.equal(parseAmount('1 234,5', { separators: fr }).value, 1234.5);
});

// ───────── rows ─────────

test('large amounts given as numbers keep their cents', () => {
  for (const value of [999999.99, 1234567.89, 8388608.1, 25000000.55, 123456789012.34, 1000000000000.01]) {
    const read = row({ debit: value });
    assert.equal(read.debit, value);
    assert.equal(read.invalid.debit, undefined);
  }
  assert.equal(row({ debit: 1234567.891 }).invalid.debit, 'decimals');
  assert.equal(row({ debit: 1000000000000.005 }).invalid.debit, 'decimals');
});

test('a row gets every field, and an amount that cannot be used is kept, not rounded or dropped', () => {
  assert.deepEqual(row({}), {
    id: null, account: '', accountName: '', description: '', debit: null, credit: null, locked: false, invalid: {}, typed: {},
  });
  assert.equal(row({ debit: 0.1 + 0.2 }).debit, 0.3);
  assert.equal(row({ credit: '1,000.25' }).credit, 1000.25);
  assert.equal(row({ debit: 0 }).debit, null, 'a zero is an empty amount');
  const odd = row({ debit: 12.345, credit: -4 });
  assert.deepEqual([odd.debit, odd.credit], [null, null]);
  assert.deepEqual(odd.invalid, { debit: 'decimals', credit: 'negative' });
  assert.deepEqual(odd.typed, { debit: '12.345', credit: '-4' });
  assert.equal(row({ debit: NaN }).invalid.debit, 'number');
});

test('a blank row has nothing typed; a wrong amount is something', () => {
  assert.ok(isBlank(row({})));
  assert.ok(isBlank(row({ description: '  ' })));
  assert.ok(!isBlank(row({ debit: 'x' })));
  assert.ok(!isBlank(row({ account: '1010' })));
});

// ───────── accounts ─────────

test('an account is found by its exact code, in any case and any digits', () => {
  assert.equal(findAccount(ACCOUNTS, ' 1010 ').name, 'Cash');
  assert.equal(findAccount(ACCOUNTS, '١٠١٠').name, 'Cash');
  assert.equal(findAccount(ACCOUNTS, 'a-100').code, 'A-100');
  assert.equal(findAccount(ACCOUNTS, '101'), null);
  assert.equal(findAccount(ACCOUNTS, ''), null);
});

test('the list is searched by code, then by the words of the name', () => {
  const found = (query) => filterAccounts(ACCOUNTS, query).map((a) => a.code);
  assert.deepEqual(found(''), ['1010', '1020', '2010', 'A-100']);
  assert.deepEqual(found('10'), ['1010', '1020', '2010', 'A-100'], 'codes that start with it come first');
  assert.deepEqual(found('20'), ['2010', '1020']);
  assert.deepEqual(found('pay acc'), ['2010']);
  assert.deepEqual(found('ايرادات'), ['A-100'], 'the hamza may be left out');
  assert.deepEqual(found('zzz'), []);
});

// ───────── validation ─────────

test('a row cannot have both a debit and a credit', () => {
  assert.deepEqual(codes({ account: '1010', debit: 5, credit: 5 }), ['debit:both', 'credit:both']);
  assert.deepEqual(codes({ account: '1010', debit: 5, credit: 'x' }), ['credit:number', 'debit:both', 'credit:both']);
  assert.deepEqual(codes({ account: '1010', debit: 5 }), []);
  assert.deepEqual(codes({ account: '1010', debit: 5, credit: 0 }), [], 'a zero is not a credit');
});

test('an amount needs an account, and the account must be in the list', () => {
  assert.deepEqual(codes({ credit: 5 }), ['account:accountRequired']);
  assert.deepEqual(codes({ account: '9999', credit: 5 }), ['account:accountUnknown']);
  assert.deepEqual(codes({ account: '9999', credit: 5 }, { accounts: null }), [], 'no list: codes are not checked');
  assert.deepEqual(codes({ description: 'A note' }), [], 'no amount yet');
});

test('posting also asks for an account and an amount on every row that is not blank', () => {
  const posting = { accounts: ACCOUNTS, posting: true };
  assert.deepEqual(codes({ account: '1010' }), []);
  assert.deepEqual(codes({ account: '1010' }, posting), ['debit:amountRequired']);
  assert.deepEqual(codes({ description: 'A note' }, posting), ['account:accountRequired', 'debit:amountRequired']);
  assert.deepEqual(codes({}, posting), []);
});

test('totals are exact sums, and leave out blank rows', () => {
  const rows = [{ account: '1010', debit: 0.1 }, { account: '1020', debit: 0.2 }, {}, { account: '2010', credit: 0.3 }].map(row);
  assert.deepEqual(totals(rows), { lines: 3, debit: 0.3, credit: 0.3, difference: 0, balanced: true });
  assert.deepEqual(totals(rows.slice(0, 2)), { lines: 2, debit: 0.3, credit: 0, difference: 0.3, balanced: false });
  assert.equal(totals([row({ credit: 1.5 })]).difference, -1.5);
});

test('an entry can be posted only when every row is right and it balances', () => {
  const entry = (...rows) => validateEntry(rows.map(row), { accounts: ACCOUNTS, posting: true });
  assert.equal(entry({ account: '1010', debit: 10 }, { account: '2010', credit: 10 }).canPost, true);
  const off = entry({ account: '1010', debit: 10 }, { account: '2010', credit: 9.99 });
  assert.deepEqual([off.valid, off.canPost, off.totals.difference], [true, false, 0.01]);
  const bad = entry({ account: '1010', debit: 10 }, {}, { credit: 10 });
  assert.deepEqual([bad.valid, bad.canPost, bad.totals.balanced], [false, false, true]);
  assert.deepEqual(bad.errors, [{ row: 2, field: 'account', code: 'accountRequired' }]);
  assert.equal(entry({}, {}).canPost, false, 'an empty entry does not balance');
});

// ───────── keys ─────────

test('the keys are those of an Oracle Forms block', () => {
  const key = (k, more = {}) => commandFor({ key: k, ...more });
  assert.deepEqual(['ArrowUp', 'ArrowDown', 'Enter', 'PageUp', 'PageDown', 'Insert', 'F9'].map((k) => key(k)),
    ['up', 'down', 'enter', 'pageUp', 'pageDown', 'insert', 'lookup']);
  assert.equal(key('ArrowUp', { ctrlKey: true }), 'pageUp');
  assert.equal(key('ArrowDown', { ctrlKey: true }), 'pageDown');
  assert.equal(key('Delete', { ctrlKey: true }), 'delete');
  assert.equal(key('s', { ctrlKey: true }), 'save');
  assert.equal(key('ArrowDown', { altKey: true }), 'lookup');
});

test('Ctrl+S works on an Arabic keyboard layout', () => {
  assert.equal(commandFor({ key: 'س', code: 'KeyS', ctrlKey: true }), 'save');
});

test('Tab, plain editing keys and the browser\'s own shortcuts are left alone', () => {
  for (const event of [
    { key: 'Tab' }, { key: 'Tab', shiftKey: true }, { key: 'Delete' }, { key: 's' }, { key: 'ArrowLeft' },
    { key: 'Insert', shiftKey: true }, { key: 'ArrowDown', shiftKey: true }, { key: 'c', ctrlKey: true },
    { key: 'S', code: 'KeyS', ctrlKey: true, shiftKey: true }, { key: 'Enter', isComposing: true },
  ]) assert.equal(commandFor(event), null, JSON.stringify(event));
});

test('moving stays inside the block', () => {
  assert.equal(targetRow('down', 0, 3, 8), 1);
  assert.equal(targetRow('enter', 2, 3, 8), 2);
  assert.equal(targetRow('up', 0, 3, 8), 0);
  assert.equal(targetRow('pageDown', 1, 20, 8), 9);
  assert.equal(targetRow('pageDown', 15, 20, 8), 19);
  assert.equal(targetRow('pageUp', 3, 20, 8), 0);
});

// ───────── the plugin ─────────

test('the plugin installs its component, icons, Arabic texts and API, and goes without a trace', () => {
  const record = use(journalEntryGrid);
  assert.ok(hasComponent('journal-entry-grid'));
  assert.match(getIconSvg('journal-save'), /<svg/);
  setLocale('ar');
  assert.equal(t('journal.debit'), 'مدين');
  assert.equal(t('journal.lov.count', { count: 3 }), '3 حسابات');
  setLocale('en');
  const checked = record.api.validate([{ account: '1010', debit: '10' }, { account: '2010', credit: 10 }], { accounts: ACCOUNTS });
  assert.equal(checked.canPost, true);
  assert.equal(record.api.totals([{ account: '1010', debit: 1.005 }], { decimals: 3 }).debit, 1.005);
  removePlugin('journal-entry-grid');
  assert.ok(!hasComponent('journal-entry-grid'));
});

test('it takes nothing from MudTail modules, so the same file works through loadPlugin', () => {
  const seen = new Set();
  const visit = (file) => {
    if (seen.has(file) || !existsSync(file)) return;
    seen.add(file);
    for (const [, spec] of readFileSync(file, 'utf8').matchAll(/(?:\bfrom|\bimport)\s*\(?\s*["'](\.[^"']+)["']/g)) {
      visit(fileURLToPath(new URL(spec, pathToFileURL(file))));
    }
  };
  visit(source('./plugin-core.js'));
  assert.ok(seen.size >= 4, 'the walk follows the imports');
  assert.deepEqual([...seen].filter((f) => !f.startsWith(source('./'))), []);
});

test('every text is in English and Arabic, with the same parameters, and every one used exists', () => {
  assert.deepEqual(Object.keys(JOURNAL_AR).sort(), Object.keys(JOURNAL_EN).sort());
  const params = (text) => [...new Set([...JSON.stringify(text).matchAll(/\{(\w+)\}/g)].map((m) => m[1]))].sort();
  for (const key of Object.keys(JOURNAL_EN)) assert.deepEqual(params(JOURNAL_AR[key]), params(JOURNAL_EN[key]), key);
  for (const code of ROW_ERRORS) assert.ok(JOURNAL_EN[`journal.error.${code}`], code);
  const grid = readFileSync(source('./grid.js'), 'utf8');
  for (const [, key] of grid.matchAll(/\btr\('([\w.]+)'/g)) assert.ok(JOURNAL_EN[`journal.${key}`], key);
  for (const name of FIELDS) assert.ok(JOURNAL_EN[`journal.${name}`], name);
});

test('the styles use the theme tokens only: no raw colours, no physical sides', () => {
  const scss = readFileSync(source('../styles/_journal-entry-grid.scss'), 'utf8').replace(/\/\/.*$/gm, '');
  assert.doesNotMatch(scss, /#[0-9a-f]{3,8}\b(?!\{)|\b(rgba?|hsla?|oklch)\(/i, 'colours come from the palette');
  assert.doesNotMatch(scss, /(^|[\s;{])(left|right|margin-left|margin-right|padding-left|padding-right|border-left|border-right)\s*:/m);
  // Raw lengths only as the fallbacks of the plugin's own size tokens.
  assert.doesNotMatch(scss.replace(/var\(--mud-journal-[\w-]+, [\d.]+(px|rem)\)/g, ''), /\b[\d.]+(px|rem|em|ch)\b/);
  const css = sass.compile(source('../styles/packs/journal-entry-grid.scss')).css;
  assert.ok(css.includes('.mud-journal__viewport'));
  assert.doesNotMatch(css, /:root/, 'the pack does not declare the theme again');
});
