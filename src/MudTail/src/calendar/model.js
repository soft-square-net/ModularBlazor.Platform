// MudTail Calendar: the rules, without a DOM. Dates are local calendar days, kept as 'YYYY-MM-DD' strings in the
// public API (no time zone shifts) and as Date objects at local midnight inside the component.

const ISO = /^(\d{4})-(\d{2})-(\d{2})$/;

/** A local-midnight Date from a Date, a 'YYYY-MM-DD' string, or a timestamp. Null when the input is not a date. */
export function toDate(input) {
  if (input instanceof Date) return Number.isNaN(input.getTime()) ? null : new Date(input.getFullYear(), input.getMonth(), input.getDate());
  if (typeof input === 'number') return toDate(new Date(input));
  if (typeof input !== 'string') return null;
  const m = ISO.exec(input.trim());
  if (!m) return null;
  const [y, mo, d] = [Number(m[1]), Number(m[2]) - 1, Number(m[3])];
  const date = new Date(y, mo, d);
  // Rejects 2026-02-31 instead of rolling it over to March.
  return date.getFullYear() === y && date.getMonth() === mo && date.getDate() === d ? date : null;
}

/** 'YYYY-MM-DD' for a day (local calendar fields, so no UTC shift). */
export function toISO(input) {
  const date = toDate(input);
  if (!date) return null;
  const pad = (n) => String(n).padStart(2, '0');
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;
}

/** 'YYYY-MM' for the month a day falls in. */
export function toMonthISO(input) {
  const iso = toISO(input);
  return iso ? iso.slice(0, 7) : null;
}

export function sameDay(a, b) {
  const x = toISO(a);
  return x !== null && x === toISO(b);
}

export function daysInMonth(year, monthIndex) {
  return new Date(year, monthIndex + 1, 0).getDate();
}

export function addDays(input, n) {
  const d = toDate(input);
  return new Date(d.getFullYear(), d.getMonth(), d.getDate() + n);
}

/** Adds months; a day past the end of the target month lands on its last day (Jan 31 + 1 month = Feb 28/29). */
export function addMonths(input, n) {
  const d = toDate(input);
  const first = new Date(d.getFullYear(), d.getMonth() + n, 1);
  const day = Math.min(d.getDate(), daysInMonth(first.getFullYear(), first.getMonth()));
  return new Date(first.getFullYear(), first.getMonth(), day);
}

export function startOfMonth(input) {
  const d = toDate(input);
  return new Date(d.getFullYear(), d.getMonth(), 1);
}

/** The first day of the week that holds `input`; firstDay 0 = Sunday … 6 = Saturday. */
export function startOfWeek(input, firstDay = 0) {
  const d = toDate(input);
  return addDays(d, -((d.getDay() - firstDay + 7) % 7));
}

export function endOfWeek(input, firstDay = 0) {
  return addDays(startOfWeek(input, firstDay), 6);
}

/**
 * The cells of a month view: always six weeks (42 days), so the height never jumps between months.
 * `anchor` is any day of the month; `today` marks the current day. Returns { month, weeks: [[cell × 7] × 6] } where a
 * cell is { date, iso, day, inMonth, isToday, weekday }.
 */
export function monthGrid(anchor, { firstDay = 0, today = new Date() } = {}) {
  const first = startOfMonth(anchor);
  const start = startOfWeek(first, firstDay);
  const todayIso = toISO(today);
  const weeks = [];
  for (let w = 0; w < 6; w++) {
    const week = [];
    for (let i = 0; i < 7; i++) {
      const date = addDays(start, w * 7 + i);
      const iso = toISO(date);
      week.push({
        date,
        iso,
        day: date.getDate(),
        inMonth: date.getMonth() === first.getMonth(),
        isToday: iso === todayIso,
        weekday: date.getDay(),
      });
    }
    weeks.push(week);
  }
  return { month: toMonthISO(first), weeks };
}

/**
 * Where a key press moves the focused day, or null when the key is not a navigation key.
 *   ArrowLeft / ArrowRight   one day (swapped in right-to-left layouts)
 *   ArrowUp / ArrowDown      one week
 *   Home / End               first / last day of the week
 *   PageUp / PageDown        one month; with Shift, one year
 */
export function moveFocus(input, key, { firstDay = 0, rtl = false, shift = false } = {}) {
  const d = toDate(input);
  if (!d) return null;
  const step = (n) => addDays(d, n);
  switch (key) {
    case 'ArrowLeft': return step(rtl ? 1 : -1);
    case 'ArrowRight': return step(rtl ? -1 : 1);
    case 'ArrowUp': return step(-7);
    case 'ArrowDown': return step(7);
    case 'Home': return startOfWeek(d, firstDay);
    case 'End': return endOfWeek(d, firstDay);
    case 'PageUp': return addMonths(d, shift ? -12 : -1);
    case 'PageDown': return addMonths(d, shift ? 12 : 1);
    default: return null;
  }
}

/** A selection is { start, end } as 'YYYY-MM-DD' strings; start is null when nothing is picked. */
export const EMPTY_SELECTION = Object.freeze({ start: null, end: null });

/** Orders two days so start <= end (ISO strings compare in date order). */
export function orderRange(a, b) {
  const x = toISO(a);
  const y = toISO(b);
  return x <= y ? { start: x, end: y } : { start: y, end: x };
}

/**
 * What picking a day does to the selection.
 *   single: the day becomes the selection (start = end).
 *   range:  the first pick starts a range (end stays null until the second pick); the second pick ends it, in either
 *           order; a pick after a finished range starts a new one.
 */
export function applySelection(selection, input, mode = 'single') {
  const iso = toISO(input);
  if (!iso) return { ...selection };
  if (mode === 'single') return { start: iso, end: iso };
  if (!selection?.start || selection.end) return { start: iso, end: null };
  return orderRange(selection.start, iso);
}

/** Whether a day is inside the selection (a single day counts as its own range). */
export function inSelection(selection, input) {
  const iso = toISO(input);
  if (!iso || !selection?.start) return false;
  const end = selection.end ?? selection.start;
  return iso >= selection.start && iso <= end;
}

/** Whole days in a finished range, both ends included; 0 when the range is open or empty. */
export function rangeDays(selection) {
  if (!selection?.start || !selection.end) return 0;
  const a = toDate(selection.start);
  const b = toDate(selection.end);
  return Math.round((b - a) / 86_400_000) + 1;
}

/**
 * Turns the public options into a selection. Single mode takes `value` ('YYYY-MM-DD'); range mode takes `value` as
 * { start, end } (either may be missing). Invalid dates are dropped, so the component never shows a broken selection.
 */
export function selectionFromValue(value, mode = 'single') {
  if (mode === 'single') {
    const iso = toISO(value);
    return iso ? { start: iso, end: iso } : { ...EMPTY_SELECTION };
  }
  const start = toISO(value?.start);
  const end = toISO(value?.end);
  if (start && end) return orderRange(start, end);
  if (start) return { start, end: null };
  return { ...EMPTY_SELECTION };
}
