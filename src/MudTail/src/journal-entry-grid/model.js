// The Journal Entry Grid without its DOM: rows, amounts, validation, totals, the account search and the key map.
// Nothing here needs a browser, so servers, tests and other tools can use the same rules.
//
// Amounts are numbers (12.5). Sums are done in minor units (1250 for two decimals), so 0.1 + 0.2 is 0.3.

export const FIELDS = ['account', 'description', 'debit', 'credit'];

/** The error codes a row can have. The grid's texts are journal.error.<code>. */
export const ROW_ERRORS = ['number', 'decimals', 'negative', 'tooLarge', 'both', 'accountRequired', 'accountUnknown', 'amountRequired'];

// ───────────── amounts ─────────────

const LATIN = { decimal: '.', group: ',' };

/** Western digits and separators for text typed with Arabic-Indic or Persian digits; spaces and bidi marks go. */
export function normalizeDigits(text) {
  return String(text ?? '')
    .replace(/[٠-٩]/g, (d) => String(d.charCodeAt(0) - 0x0660))
    .replace(/[۰-۹]/g, (d) => String(d.charCodeAt(0) - 0x06f0))
    .replace(/٫/g, '.')
    .replace(/٬/g, ',')
    .replace(/[\s  ‎‏؜⁦-⁩]/g, '');
}

/** The decimal and group separators a locale writes, e.g. { decimal: ',', group: '.' } for German. */
export function separatorsFor(locale) {
  const parts = new Intl.NumberFormat(locale).formatToParts(1234567.8);
  const of = (type) => normalizeDigits(parts.find((p) => p.type === type)?.value ?? '');
  return { decimal: of('decimal') || '.', group: of('group') };
}

/**
 * Reads an amount as typed: { value, error }. An empty text is { value: null, error: null }.
 * Group separators must be in their places ("1,234.50"); "1,5" is an error, never silently 15.
 * error: 'number' (not a number), 'decimals' (more than the currency has), 'negative' or 'tooLarge'.
 */
export function parseAmount(text, { decimals = 2, separators = LATIN } = {}) {
  let s = normalizeDigits(text);
  if (!s) return { value: null, error: null };
  const negative = /^[-−]/.test(s);
  if (negative) s = s.slice(1);
  const { decimal, group } = separators;
  const pieces = s.split(decimal);
  if (pieces.length > 2) return { value: null, error: 'number' };
  let [whole, fraction = ''] = pieces;
  if (group && whole.includes(group)) {
    const groups = whole.split(group);
    if (!/^\d{1,3}$/.test(groups[0]) || !groups.slice(1).every((g) => /^\d{3}$/.test(g))) return { value: null, error: 'number' };
    whole = groups.join('');
  }
  if (!/^\d*$/.test(whole) || !/^\d*$/.test(fraction) || !(whole + fraction)) return { value: null, error: 'number' };
  if (negative && /[1-9]/.test(whole + fraction)) return { value: null, error: 'negative' };
  fraction = fraction.replace(/0+$/, '');
  if (fraction.length > decimals) return { value: null, error: 'decimals' };
  const value = Number(`${whole || 0}.${fraction || 0}`);
  return Number.isSafeInteger(toMinor(value, decimals)) ? { value, error: null } : { value: null, error: 'tooLarge' };
}

/** 12.5 → 1250 (two decimals). Nothing counts as 0. */
export function toMinor(value, decimals = 2) {
  return Math.round((Number(value) || 0) * 10 ** decimals);
}

export function fromMinor(minor, decimals = 2) {
  return minor / 10 ** decimals;
}

/**
 * A number as the text parseAmount reads. What a double cannot hold exactly is not a mistake: 0.1 + 0.2 reads as 0.3 and
 * 1234567.89 (stored as 1234567.8899999999…) as itself, while 12.345 still has one decimal too many. The tolerance
 * grows with the amount, like a double's own error.
 */
function numberToText(value, decimals) {
  const rounded = value.toFixed(decimals);
  const tolerance = Math.max(5e-11, Math.abs(value) * Number.EPSILON);
  return Math.abs(value - Number(rounded)) <= tolerance ? rounded : value.toFixed(10);
}

// ───────────── rows ─────────────

/**
 * A row with every field: { id, account, accountName, description, debit, credit, locked, invalid, typed }. Amounts come
 * as numbers or as text with a decimal point. One that cannot be used is never dropped or rounded silently: the amount
 * is null, invalid.<field> says why, and typed.<field> keeps the text. A zero is an empty amount.
 */
export function normalizeRow(row = {}, { decimals = 2 } = {}) {
  const invalid = {};
  const typed = {};
  const amount = (field) => {
    const raw = row[field];
    if (raw === null || raw === undefined || raw === '') return null;
    const text = typeof raw === 'number' && Number.isFinite(raw) ? numberToText(raw, decimals) : String(raw);
    const { value, error } = parseAmount(text, { decimals });
    if (error) { invalid[field] = error; typed[field] = String(raw); }
    return value || null;
  };
  return {
    id: row.id ?? null,
    account: String(row.account ?? '').trim(),
    accountName: String(row.accountName ?? ''),
    description: String(row.description ?? ''),
    debit: amount('debit'),
    credit: amount('credit'),
    locked: Boolean(row.locked),
    invalid,
    typed,
  };
}

/** A row nobody typed into. Blank rows are not checked, not counted and not saved. */
export function isBlank(row) {
  return !row.account && !row.description.trim() && !row.debit && !row.credit && !Object.values(row.invalid ?? {}).some(Boolean);
}

// ───────────── accounts (the list of values) ─────────────

const fold = (text) => normalizeDigits(String(text ?? '').replace(/\s+/g, '\u0001')).replace(/\u0001/g, ' ')
  .normalize('NFD').replace(/[̀-ًͯ-ٰٟـ]/g, '') // accents, Arabic vowel marks, tatweel
  .replace(/[أإآٱ]/g, 'ا').replace(/ى/g, 'ي').replace(/ة/g, 'ه')
  .toLowerCase().trim();

/** The account with this code (digits of any script, any case), or null. */
export function findAccount(accounts, code) {
  const key = fold(code);
  return key ? accounts.find((a) => fold(a.code) === key) ?? null : null;
}

/** Accounts whose code starts with, or whose name contains, the words typed. Codes that start with the text come first. */
export function filterAccounts(accounts, query) {
  const key = fold(query);
  if (!key) return accounts.slice();
  const words = key.split(' ');
  const starts = accounts.filter((a) => fold(a.code).startsWith(key));
  const rest = accounts.filter((a) => !starts.includes(a) && words.every((w) => fold(a.code).includes(w) || fold(a.name).includes(w)));
  return [...starts, ...rest];
}

// ───────────── validation ─────────────

/**
 * What is wrong with one row: [{ field, code }]. `accounts` null means the codes are not checked against a list.
 * posting: true also asks for an amount on every row, which is too early to say while the row is being typed.
 */
export function validateRow(row, { accounts = null, posting = false } = {}) {
  if (isBlank(row)) return [];
  const errors = [];
  for (const field of ['debit', 'credit']) if (row.invalid?.[field]) errors.push({ field, code: row.invalid[field] });
  const entered = { debit: row.debit || row.invalid?.debit, credit: row.credit || row.invalid?.credit };
  if (entered.debit && entered.credit) errors.push({ field: 'debit', code: 'both' }, { field: 'credit', code: 'both' });
  if (row.account) {
    if (accounts && !findAccount(accounts, row.account)) errors.push({ field: 'account', code: 'accountUnknown' });
  } else if (entered.debit || entered.credit || posting) {
    errors.push({ field: 'account', code: 'accountRequired' });
  }
  if (posting && !entered.debit && !entered.credit) errors.push({ field: 'debit', code: 'amountRequired' });
  return errors;
}

/** Debit, credit and their difference (debit − credit), as amounts. `lines` counts the rows that are not blank. */
export function totals(rows, { decimals = 2 } = {}) {
  let debit = 0;
  let credit = 0;
  let lines = 0;
  for (const row of rows) {
    if (isBlank(row)) continue;
    lines += 1;
    debit += toMinor(row.debit, decimals);
    credit += toMinor(row.credit, decimals);
  }
  return {
    lines,
    debit: fromMinor(debit, decimals),
    credit: fromMinor(credit, decimals),
    difference: fromMinor(debit - credit, decimals),
    // An entry with no amounts is not "balanced": there is nothing to post.
    balanced: debit === credit && debit > 0,
  };
}

/** The whole entry: { valid, errors: [{ row, field, code }], totals, canPost }. */
export function validateEntry(rows, { accounts = null, decimals = 2, posting = false } = {}) {
  const errors = rows.flatMap((row, index) => validateRow(row, { accounts, posting }).map((e) => ({ row: index, ...e })));
  const sums = totals(rows, { decimals });
  return { valid: errors.length === 0, errors, totals: sums, canPost: errors.length === 0 && sums.balanced };
}

// ───────────── keys ─────────────

/**
 * The command a key press means in the grid, or null to leave it to the browser (Tab and Shift+Tab stay native).
 * Letters are matched by their place on the keyboard too: on an Arabic layout Ctrl+S arrives as "س".
 */
export function commandFor(event) {
  if (event.isComposing) return null; // an input method is choosing characters
  const { key } = event;
  const ctrl = event.ctrlKey || event.metaKey;
  if (event.altKey) return key === 'ArrowDown' && !ctrl ? 'lookup' : null;
  if (ctrl) {
    if (key === 'ArrowUp' || key === 'PageUp') return 'pageUp';
    if (key === 'ArrowDown' || key === 'PageDown') return 'pageDown';
    if (key === 'Delete') return 'delete';
    if (!event.shiftKey && (event.code === 'KeyS' || key === 's' || key === 'S')) return 'save';
    return null;
  }
  if (event.shiftKey) return null; // Shift+Insert pastes, Shift+arrows select
  return { ArrowUp: 'up', ArrowDown: 'down', Enter: 'enter', PageUp: 'pageUp', PageDown: 'pageDown', Insert: 'insert', F9: 'lookup' }[key] ?? null;
}

/** The row a movement command goes to, kept inside the block. */
export function targetRow(command, current, count, page) {
  const step = { up: -1, down: 1, enter: 1, pageUp: -page, pageDown: page }[command] ?? 0;
  return Math.max(0, Math.min(count - 1, current + step));
}
