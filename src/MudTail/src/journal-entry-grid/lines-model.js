// The Document Lines Grid without its DOM: the columns a page defines, the rows, their checks, and the exact sums.
// It shares the Journal Entry Grid's number reading, account search and key map (model.js); only the columns are new.
// Nothing here needs a browser.
//
// A column is { key, title, type, … }:
//   type 'text'     free text (a description, a unit)
//   type 'code'     a code chosen from a list (F9): { list: 'items', fill: { description: 'name', price: 'price' }, showName: true }
//   type 'number'   a quantity: decimals (default 3)
//   type 'amount'   money, with the grid's decimals
//   type 'percent'  0 to 100: decimals (default 2)
//   type 'total'    computed and read-only: of 'net' (default), 'tax' or 'gross'
// plus required (needed to save), postRequired (needed to post), width (in 4px units), and a role that tells the grid
// how to calculate: quantity, price, discount (a percent) or tax (a code whose list items have a `rate` in percent).
//   net = quantity × price × (1 − discount / 100), tax = net × rate / 100, each rounded half away from zero to the
//   grid's decimals line by line, so the sums of the lines are the sums on the document.
//
// Numbers inside a row are whole numbers (12.5 with two decimals is 1250); text is only for showing and typing.

import { parseAmount, separatorsFor, findAccount, filterAccounts } from './model.js';

export { separatorsFor, findAccount, filterAccounts };

export const COLUMN_TYPES = ['text', 'code', 'number', 'amount', 'percent', 'total'];
export const ROLES = ['quantity', 'price', 'discount', 'tax'];
export const LINE_ERRORS = ['number', 'decimals', 'negative', 'tooLarge', 'percent', 'required', 'codeUnknown'];

const ROLE_TYPES = { quantity: 'number', price: 'amount', discount: 'percent', tax: 'code' };
const TOTAL_OF = ['net', 'tax', 'gross'];
const NUMERIC = new Set(['number', 'amount', 'percent']);

export const isNumeric = (column) => NUMERIC.has(column.type);

// ───────────── columns ─────────────

/**
 * Checks and completes the page's columns. Throws a plain Error naming the column, because a wrong column is the
 * page's mistake, not the user's. `decimals` is the currency's.
 */
export function normalizeColumns(columns, { decimals = 2 } = {}) {
  if (!Array.isArray(columns) || !columns.length) throw new Error('The lines grid needs columns.');
  const seen = new Set();
  const roles = new Set();
  return columns.map((raw, index) => {
    const key = String(raw?.key ?? '').trim();
    if (!/^[A-Za-z][\w-]*$/.test(key)) throw new Error(`Column ${index + 1} needs a key made of letters, digits, _ or -.`);
    if (seen.has(key)) throw new Error(`Two columns have the key "${key}".`);
    seen.add(key);
    const role = raw.role ?? null;
    if (role !== null) {
      if (!ROLES.includes(role)) throw new Error(`Column "${key}": role must be one of ${ROLES.join(', ')}.`);
      if (roles.has(role)) throw new Error(`Two columns have the role "${role}".`);
      roles.add(role);
    }
    const type = raw.type ?? (role ? ROLE_TYPES[role] : 'text');
    if (!COLUMN_TYPES.includes(type)) throw new Error(`Column "${key}": type must be one of ${COLUMN_TYPES.join(', ')}.`);
    if (role && ROLE_TYPES[role] !== type) throw new Error(`Column "${key}": role "${role}" needs type "${ROLE_TYPES[role]}".`);
    const fallback = type === 'number' ? 3 : type === 'percent' ? 2 : decimals;
    const own = Math.trunc(Number(raw.decimals ?? fallback));
    return {
      key,
      title: String(raw.title ?? key),
      type,
      role,
      list: raw.list ?? null,
      fill: raw.fill && typeof raw.fill === 'object' ? { ...raw.fill } : {},
      showName: Boolean(raw.showName) && type === 'code',
      of: type === 'total' ? (TOTAL_OF.includes(raw.of) ? raw.of : 'net') : null,
      decimals: type === 'amount' || type === 'total' ? decimals : Math.min(8, Math.max(0, Number.isFinite(own) ? own : fallback)),
      required: Boolean(raw.required),
      postRequired: Boolean(raw.postRequired),
      width: Math.max(0, Math.trunc(Number(raw.width ?? 0)) || 0),
    };
  });
}

// ───────────── rows ─────────────

/** Reads a typed number as the whole number it stands for: { n, error }. */
export function parseCell(column, text, separators) {
  const { value, error } = parseAmount(text, { decimals: column.decimals, separators });
  if (error) return { n: null, error };
  if (value === null) return { n: null, error: null };
  if (column.type === 'percent' && value > 100) return { n: null, error: 'percent' };
  return { n: Math.round(value * 10 ** column.decimals), error: null };
}

/** The whole number as a number with its decimal point: 1250 → 12.5. */
export const fromScaled = (n, decimals) => (n === null || n === undefined ? null : n / 10 ** decimals);

/** 1250 with two decimals as "12.50": exact, for the server. */
export function scaledText(n, decimals) {
  if (n === null || n === undefined) return '';
  const sign = n < 0 ? '-' : '';
  const digits = String(Math.abs(n)).padStart(decimals + 1, '0');
  return decimals ? `${sign}${digits.slice(0, -decimals)}.${digits.slice(-decimals)}` : `${sign}${digits}`;
}

/**
 * A line with every column: { id, locked, cells: { key: text | whole number | null }, invalid: { key: code }, typed: { key: text } }.
 * `raw.values` has text (numbers with a decimal point). What cannot be read is never dropped or rounded: the cell is
 * empty, invalid says why, and typed keeps the text. Totals are never read, only calculated.
 */
export function normalizeLine(raw = {}, columns) {
  const cells = {};
  const invalid = {};
  const typed = {};
  const values = raw.values ?? {};
  for (const column of columns) {
    const value = values[column.key];
    if (column.type === 'total') continue;
    if (!isNumeric(column)) { cells[column.key] = String(value ?? '').trim() === '' ? '' : String(value); continue; }
    const text = value === null || value === undefined ? '' : String(value);
    const { n, error } = parseCell(column, text, { decimal: '.', group: '' });
    cells[column.key] = n || null;
    if (error) { invalid[column.key] = error; typed[column.key] = text; }
  }
  return { id: raw.id ?? null, locked: Boolean(raw.locked), cells, invalid, typed };
}

/** A line nobody typed into. Blank lines are not checked, not counted and not saved. */
export function isBlankLine(line, columns) {
  return columns.every((c) => c.type === 'total' || (isNumeric(c) ? !line.cells[c.key] : !String(line.cells[c.key] ?? '').trim()) && !line.invalid[c.key]);
}

/** What the grid keeps blank: a line with a code only, or a unit only, is still a line the user started. */
export const emptyLine = (columns) => normalizeLine({}, columns);

// ───────────── calculation ─────────────

/** Whole numbers divided with the result rounded half away from zero. BigInt: no double ever sees the product. */
function roundDiv(numerator, denominator) {
  const negative = numerator < 0n;
  const a = negative ? -numerator : numerator;
  let q = a / denominator;
  if ((a % denominator) * 2n >= denominator) q += 1n;
  return negative ? -q : q;
}

const bigScale = (column) => 10n ** BigInt(column.decimals);

/** { net, tax, gross } of one line in minor units (whole numbers), or null where the columns give nothing to calculate. */
export function lineAmounts(line, columns, lists = {}) {
  const by = (role) => columns.find((c) => c.role === role);
  const price = by('price');
  if (!price) return null;
  const quantity = by('quantity');
  const discount = by('discount');
  const tax = by('tax');
  const unit = BigInt(line.cells[price.key] ?? 0);
  const count = quantity ? BigInt(line.cells[quantity.key] ?? 0) : 1n;
  const countScale = quantity ? bigScale(quantity) : 1n;
  const off = discount ? BigInt(line.cells[discount.key] ?? 0) : 0n;
  const offScale = discount ? bigScale(discount) : 1n;
  const net = roundDiv(count * unit * (100n * offScale - off), countScale * 100n * offScale);
  let taxed = 0n;
  if (tax) {
    const item = findAccount(lists[tax.list] ?? [], line.cells[tax.key]);
    const rate = item && Number.isFinite(Number(item.rate)) ? BigInt(Math.round(Number(item.rate) * 1e6)) : 0n;
    taxed = roundDiv(net * rate, 100n * 1000000n);
  }
  return { net: Number(net), tax: Number(taxed), gross: Number(net + taxed) };
}

/** The line's value in a computed column, whole number or null. */
export function totalCell(column, amounts) {
  return amounts ? amounts[column.of] : null;
}

// ───────────── validation ─────────────

/** What is wrong with one line: [{ key, code }]. `lists` is { name: [{ code, name, … }] }; a missing list is not checked. */
export function validateLine(line, columns, { lists = {}, posting = false } = {}) {
  if (isBlankLine(line, columns)) return [];
  const errors = [];
  for (const column of columns) {
    if (column.type === 'total') continue;
    const value = line.cells[column.key];
    const empty = isNumeric(column) ? !value && !line.invalid[column.key] : !String(value ?? '').trim();
    if (line.invalid[column.key]) errors.push({ key: column.key, code: line.invalid[column.key] });
    else if (empty && (column.required || (posting && column.postRequired))) errors.push({ key: column.key, code: 'required' });
    else if (!empty && column.type === 'code' && column.list && lists[column.list] && !findAccount(lists[column.list], value)) {
      errors.push({ key: column.key, code: 'codeUnknown' });
    }
  }
  return errors;
}

/** The sums of the lines that are not blank, in numbers with their decimal point. */
export function documentTotals(lines, columns, { lists = {}, decimals = 2 } = {}) {
  let net = 0;
  let tax = 0;
  let count = 0;
  for (const line of lines) {
    if (isBlankLine(line, columns)) continue;
    count += 1;
    const amounts = lineAmounts(line, columns, lists);
    if (amounts) { net += amounts.net; tax += amounts.tax; }
  }
  const scale = 10 ** decimals;
  return { lines: count, net: net / scale, tax: tax / scale, total: (net + tax) / scale };
}

/** The whole document: { valid, errors: [{ row, key, code }], totals, canPost }. */
export function validateDocument(lines, columns, { lists = {}, decimals = 2, posting = false } = {}) {
  const errors = lines.flatMap((line, row) => validateLine(line, columns, { lists, posting }).map((e) => ({ row, ...e })));
  const sums = documentTotals(lines, columns, { lists, decimals });
  return { valid: errors.length === 0, errors, totals: sums, canPost: errors.length === 0 && sums.lines > 0 };
}

// ───────────── what leaves the grid ─────────────

/** A line as plain data: values as text (numbers with a decimal point), plus the calculated net, tax and total. */
export function lineOutput(line, columns, { lists = {}, decimals = 2 } = {}) {
  const values = {};
  for (const column of columns) {
    if (column.type === 'total') continue;
    const value = line.cells[column.key];
    if (isNumeric(column)) values[column.key] = line.invalid[column.key] ? '' : scaledText(value, column.decimals);
    else if (column.type === 'code') {
      const found = column.list && lists[column.list] ? findAccount(lists[column.list], value) : null;
      values[column.key] = found ? String(found.code) : value; // as the list writes it, whatever digits were typed
    } else values[column.key] = value;
  }
  const amounts = lineAmounts(line, columns, lists);
  const scale = 10 ** decimals;
  return {
    id: line.id,
    locked: line.locked,
    values,
    net: amounts ? amounts.net / scale : null,
    tax: amounts ? amounts.tax / scale : null,
    total: amounts ? amounts.gross / scale : null,
  };
}
