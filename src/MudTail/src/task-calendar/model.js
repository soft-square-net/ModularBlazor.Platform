// MudTail Task Calendar: the rules, without a DOM. A task is one item on the calendar: all day or timed. A shift group
// is a container (Morning, Night) that holds the shifts of that period: each shift has its own time and person, and
// may hold units (a till, a dock, a post). A shift group may run past midnight. Days are 'YYYY-MM-DD' local strings,
// times are minutes from midnight, and stamps are 'YYYY-MM-DD' or 'YYYY-MM-DDTHH:MM'.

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
  if (Number(m[4]) > 23 || Number(m[5]) > 59) return null;
  return { day, minute: Number(m[4]) * 60 + Number(m[5]) };
}

/** A sortable key for a day and minute: days compare first, then minutes ('2026-12-20T00480'). */
export function stampKey(day, minute) {
  return `${day}T${String(minute).padStart(5, '0')}`;
}

/**
 * The timed core of an item: { id, title, start, end, allDay, startDay, endDay, startMin, endMin, assignee, tone,
 * notes }. `start`/`end` are the raw stamps. A timed item with no end lasts an hour; an end before the start is cut to
 * the start (zero length). Returns null when the start is not a valid stamp.
 */
function normalizeSpan(raw, fallbackId) {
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
    id: String(raw.id ?? fallbackId),
    title: String(raw.title ?? ''),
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
  };
}

/**
 * The units inside a shift (a till, a dock, a post): [{ id, title, assignee }]. Units without a title are dropped.
 */
export function normalizeUnits(list) {
  return (Array.isArray(list) ? list : [])
    .map((u, i) => ({ id: String(u?.id ?? `unit-${i}`), title: String(u?.title ?? ''), assignee: u?.assignee ? String(u.assignee) : '' }))
    .filter((u) => u.title);
}

/** One shift inside a group: timed, with its own person and units. Null for an invalid or all-day entry. */
function normalizePeriod(raw, fallbackId, groupTitle) {
  const span = normalizeSpan({ ...raw, title: raw.title || groupTitle }, fallbackId);
  if (!span || span.allDay) return null;
  return { ...span, kind: 'shift', units: normalizeUnits(raw.units) };
}

/**
 * A shift group: a container for one period of the day (Morning, Night). Its `shifts` are the actual shifts, each
 * timed with its own person: [{ id, start, end, assignee, units }]. The group spans from its first shift to its last.
 * A raw item with no `shifts` list is a group of one shift, so flat shifts still work.
 */
function normalizeShiftGroup(raw, index) {
  const id = String(raw.id ?? `item-${index}`);
  const listed = Array.isArray(raw.shifts);
  const periods = (listed ? raw.shifts : [raw])
    .map((p, i) => normalizePeriod(listed ? { ...p, assignee: p?.assignee ?? raw.assignee } : raw, `${id}-${i + 1}`, String(raw.title ?? '')))
    .filter(Boolean)
    .sort((a, b) => (stampKey(a.startDay, a.startMin) < stampKey(b.startDay, b.startMin) ? -1 : 1));
  if (!periods.length) return null;
  const first = periods[0];
  const last = periods.reduce((a, b) => (stampKey(b.endDay, b.endMin) > stampKey(a.endDay, a.endMin) ? b : a));
  return {
    id,
    title: String(raw.title ?? ''),
    kind: 'shift',
    start: first.start,
    end: last.end,
    allDay: false,
    startDay: first.startDay,
    startMin: first.startMin,
    endDay: last.endDay,
    endMin: last.endMin,
    assignee: '',
    tone: typeof raw.tone === 'string' ? raw.tone : '',
    notes: raw.notes ? String(raw.notes) : '',
    periods,
  };
}

/**
 * An item as the component uses it. A shift group (kind 'shift') has `periods`; a task has none. A group's span is
 * derived from its shifts, so `startDay`, `startMin`, `endDay`, `endMin` cover all of them.
 */
export function normalizeItem(raw = {}, index = 0) {
  if (raw.kind === 'shift') return normalizeShiftGroup(raw, index);
  const span = normalizeSpan(raw, `item-${index}`);
  if (!span) return null;
  return { ...span, kind: 'task', periods: [] };
}

/** The items as normalized objects; invalid ones are dropped. */
export function normalizeItems(list) {
  return (Array.isArray(list) ? list : []).map((r, i) => normalizeItem(r, i)).filter(Boolean);
}

/** Every shift in the list, flattened out of its group: the periods, in list order. */
export function shiftPeriods(items) {
  return items.filter((i) => i.kind === 'shift').flatMap((i) => i.periods);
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

/** Items on a day: all-day first, then by start time, shift groups before tasks at the same time. */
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

/** Shift time on the given days, in minutes (a shift that spans several of them counts its part on each). */
export function shiftMinutes(items, days) {
  let total = 0;
  for (const period of shiftPeriods(items)) {
    for (const day of days) {
      const seg = segmentOnDay(period, day);
      if (seg) total += seg.endMin - seg.startMin;
    }
  }
  return total;
}

/**
 * Pairs of shifts for the same assignee that overlap in time, so a planner can flag double-booking. Shifts are
 * compared across all groups. Returns [{ a, b }] with shift ids, each pair once.
 */
export function shiftConflicts(items) {
  const shifts = shiftPeriods(items).filter((s) => s.assignee);
  const out = [];
  for (let i = 0; i < shifts.length; i++) {
    for (let j = i + 1; j < shifts.length; j++) {
      const a = shifts[i];
      const b = shifts[j];
      if (a.assignee !== b.assignee) continue;
      const aStart = stampKey(a.startDay, a.startMin);
      const aEnd = stampKey(a.endDay, a.endMin);
      const bStart = stampKey(b.startDay, b.startMin);
      const bEnd = stampKey(b.endDay, b.endMin);
      if (aStart < bEnd && bStart < aEnd) out.push({ a: a.id, b: b.id });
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
