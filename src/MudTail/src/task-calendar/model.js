// MudTail Task Calendar: the rules, without a DOM. Tasks and shifts are items on the calendar: a task can be all day or
// timed, a shift is always timed and may run past midnight. Days are 'YYYY-MM-DD' local strings, times are minutes
// from midnight, and an item's start and end are 'YYYY-MM-DD' or 'YYYY-MM-DDTHH:MM'.

export const KINDS = ['task', 'shift'];
export const MINUTES_PER_DAY = 1440;
const DEFAULT_TIMED_MINUTES = 60;

const DATE = /^(\d{4})-(\d{2})-(\d{2})$/;
const STAMP = /^(\d{4})-(\d{2})-(\d{2})(?:[T ](\d{2}):(\d{2}))?$/;

/** A local Date at midnight from 'YYYY-MM-DD' (or a Date); null when the day does not exist. */
export function toDate(input) {
  if (input instanceof Date) return Number.isNaN(input.getTime()) ? null : new Date(input.getFullYear(), input.getMonth(), input.getDate());
  const m = typeof input === 'string' ? DATE.exec(input.trim()) : null;
  if (!m) return null;
  const y = Number(m[1]);
  const mo = Number(m[2]) - 1;
  const d = Number(m[3]);
  const date = new Date(y, mo, d);
  return date.getFullYear() === y && date.getMonth() === mo && date.getDate() === d ? date : null;
}

export function toISO(input) {
  const date = toDate(input);
  if (!date) return null;
  const pad = (n) => String(n).padStart(2, '0');
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;
}

export function toMonthISO(input) {
  const iso = toISO(input);
  return iso ? iso.slice(0, 7) : null;
}

export function addDays(input, n) {
  const d = toDate(input);
  return new Date(d.getFullYear(), d.getMonth(), d.getDate() + n);
}

export function addMonths(input, n) {
  const d = toDate(input);
  const first = new Date(d.getFullYear(), d.getMonth() + n, 1);
  const last = new Date(first.getFullYear(), first.getMonth() + 1, 0).getDate();
  return new Date(first.getFullYear(), first.getMonth(), Math.min(d.getDate(), last));
}

export function startOfMonth(input) {
  const d = toDate(input);
  return new Date(d.getFullYear(), d.getMonth(), 1);
}

/** The first day of the week holding `input` (firstDay 0 = Sunday … 6 = Saturday). */
export function startOfWeek(input, firstDay = 0) {
  const d = toDate(input);
  return addDays(d, -((d.getDay() - firstDay + 7) % 7));
}

/** Seven ISO days of the week that holds `input`. */
export function weekDays(input, firstDay = 0) {
  const start = startOfWeek(input, firstDay);
  return Array.from({ length: 7 }, (_, i) => toISO(addDays(start, i)));
}

/** Six weeks of ISO days for the month that holds `input` (a fixed height, like the date picker). */
export function monthWeeks(input, firstDay = 0) {
  const start = startOfWeek(startOfMonth(input), firstDay);
  return Array.from({ length: 6 }, (_, w) => Array.from({ length: 7 }, (_, i) => toISO(addDays(start, w * 7 + i))));
}


/** A stamp 'YYYY-MM-DD' or 'YYYY-MM-DDTHH:MM' → { day, minute } (minute null for a whole day); null when invalid. */
export function parseStamp(stamp) {
  const m = STAMP.exec(String(stamp ?? '').trim());
  if (!m) return null;
  const day = toISO(`${m[1]}-${m[2]}-${m[3]}`);
  if (!day) return null;
  if (m[4] === undefined) return { day, minute: null };
  const minute = Number(m[4]) * 60 + Number(m[5]);
  if (Number(m[4]) > 23 || Number(m[5]) > 59) return null;
  return { day, minute };
}

/**
 * An item as the component uses it: { id, title, kind, start, end, allDay, assignee, tone, notes }.
 * `start`/`end` are the raw stamps; `startDay`, `endDay`, `startMin`, `endMin` are the parsed parts (minutes null when
 * allDay). A timed item with no end lasts an hour; an end before the start is dropped to the start (zero length).
 */
export function normalizeItem(raw = {}, index = 0) {
  const kind = KINDS.includes(raw.kind) ? raw.kind : 'task';
  const start = parseStamp(raw.start);
  if (!start) return null;
  const endStamp = parseStamp(raw.end) ?? (start.minute === null ? { ...start } : null);
  let end = endStamp ?? { day: start.day, minute: start.minute + DEFAULT_TIMED_MINUTES };
  if (start.minute !== null && end.minute === null) end = { day: end.day, minute: start.minute + DEFAULT_TIMED_MINUTES };
  if (end.day < start.day || (end.day === start.day && start.minute !== null && end.minute !== null && end.minute < start.minute)) {
    end = { day: start.day, minute: start.minute };
  }
  const allDay = start.minute === null;
  return {
    id: String(raw.id ?? `item-${index}`),
    title: String(raw.title ?? ''),
    kind,
    start: String(raw.start),
    end: raw.end ? String(raw.end) : String(raw.start),
    allDay,
    startDay: start.day,
    endDay: end.day,
    startMin: allDay ? null : start.minute,
    endMin: allDay ? null : end.minute,
    assignee: raw.assignee ? String(raw.assignee) : '',
    tone: typeof raw.tone === 'string' ? raw.tone : '',
    notes: raw.notes ? String(raw.notes) : '',
    units: normalizeUnits(raw.units),
  };
}

/**
 * The units inside a shift (a till, a dock, a post): [{ id, title, assignee }]. Units without a title are dropped.
 * Only shifts show them in the calendar, but any item may carry them.
 */
export function normalizeUnits(list) {
  return (Array.isArray(list) ? list : [])
    .map((u, i) => ({ id: String(u?.id ?? `unit-${i}`), title: String(u?.title ?? ''), assignee: u?.assignee ? String(u.assignee) : '' }))
    .filter((u) => u.title);
}

/** The items as normalized objects; invalid ones are dropped. */
export function normalizeItems(list) {
  return (Array.isArray(list) ? list : []).map((r, i) => normalizeItem(r, i)).filter(Boolean);
}

/** Whether the item is on `day` at all (a shift that starts the day before and ends on it counts). */
export function coversDay(item, day) {
  return item.startDay <= day && day <= item.endDay;
}

/** The part of an item that falls on `day`, in minutes: { startMin, endMin } (whole day for all-day items). */
export function segmentOnDay(item, day) {
  if (!coversDay(item, day)) return null;
  if (item.allDay) return { startMin: 0, endMin: MINUTES_PER_DAY };
  const startMin = item.startDay === day ? item.startMin : 0;
  const endMin = item.endDay === day ? item.endMin : MINUTES_PER_DAY;
  return { startMin, endMin: Math.max(endMin, startMin) };
}

/** Items on a day: all-day first, then by start time, shifts before tasks at the same time. */
export function itemsOnDay(items, day) {
  return items
    .filter((item) => coversDay(item, day))
    .sort((a, b) => (a.allDay === b.allDay ? 0 : a.allDay ? -1 : 1)
      || (a.startDay < b.startDay ? -1 : a.startDay > b.startDay ? 1 : 0)
      || ((a.startMin ?? -1) - (b.startMin ?? -1))
      || (a.kind === b.kind ? a.title.localeCompare(b.title) : a.kind === 'shift' ? -1 : 1));
}

/** Items grouped by day for a list of days: { 'YYYY-MM-DD': [item…] }. */
export function itemsByDay(items, days) {
  const out = {};
  for (const day of days) out[day] = itemsOnDay(items, day);
  return out;
}

/**
 * Packs the timed parts of a day into columns so overlapping items sit side by side.
 * Returns [{ item, startMin, endMin, column, columns }] where columns is the width count of its overlap group.
 */
export function layoutDay(items, day) {
  const segments = items
    .filter((item) => !item.allDay && coversDay(item, day))
    .map((item) => ({ item, ...segmentOnDay(item, day) }))
    .sort((a, b) => a.startMin - b.startMin || b.endMin - a.endMin);
  const columnEnds = [];
  const placed = segments.map((seg) => {
    let column = columnEnds.findIndex((end) => end <= seg.startMin);
    if (column === -1) column = columnEnds.length;
    columnEnds[column] = seg.endMin;
    return { ...seg, column };
  });
  // Every item in an overlap group shares the group's column count, so widths line up.
  for (const seg of placed) {
    const group = placed.filter((o) => o.startMin < seg.endMin && seg.startMin < o.endMin);
    seg.columns = Math.max(...group.map((o) => o.column)) + 1;
  }
  return placed;
}

/** Shift time on the given days, in minutes (an item that spans several of them counts its part on each). */
export function shiftMinutes(items, days) {
  let total = 0;
  for (const item of items) {
    if (item.kind !== 'shift' || item.allDay) continue;
    for (const day of days) {
      const seg = segmentOnDay(item, day);
      if (seg) total += seg.endMin - seg.startMin;
    }
  }
  return total;
}

/**
 * Pairs of shifts for the same assignee that overlap in time, so a planner can flag double-booking.
 * Returns [{ a, b }] with item ids, each pair once.
 */
export function shiftConflicts(items) {
  const shifts = items.filter((i) => i.kind === 'shift' && i.assignee);
  const out = [];
  for (let i = 0; i < shifts.length; i++) {
    for (let j = i + 1; j < shifts.length; j++) {
      const a = shifts[i];
      const b = shifts[j];
      if (a.assignee !== b.assignee) continue;
      if (a.start < b.end && b.start < a.end) out.push({ a: a.id, b: b.id });
    }
  }
  return out;
}

/** Whether the item touches the days from fromDay to toDay (inclusive). */
export function inDays(item, fromDay, toDay) {
  return item.endDay >= fromDay && item.startDay <= toDay;
}

/** 'HH:MM' for minutes from midnight. */
export function formatMinutes(minutes) {
  const h = Math.floor(minutes / 60) % 24;
  const m = minutes % 60;
  return `${String(h).padStart(2, '0')}:${String(m).padStart(2, '0')}`;
}
