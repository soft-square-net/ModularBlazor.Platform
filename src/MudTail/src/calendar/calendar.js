// MudTail Calendar: a month view with navigation, a single date or a date range, and full keyboard use. Vanilla DOM,
// no dependencies. The component keeps its own selection; the host listens to 'change' and 'navigate'.
// Colours come from the theme (--mud-palette-*) through the plugin's tokens, so dark mode follows the page.

import {
  addMonths, applySelection, inSelection, monthGrid, moveFocus, rangeDays, selectionFromValue, startOfMonth,
  toDate, toISO, toMonthISO,
} from './model.js';

const NO_T = (key, params, fallback) => fallback;

const CHEVRON_LEFT = '<path d="m15 18-6-6 6-6"/>';
const CHEVRON_RIGHT = '<path d="m9 18 6-6-6-6"/>';

const svg = (path) => `<svg class="mud-calendar__icon" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" focusable="false">${path}</svg>`;

const esc = (s) => String(s ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));

let uid = 0;

/**
 * Creates a calendar in `host`. options:
 *   mode       'single' (default) or 'range'
 *   value      single: 'YYYY-MM-DD'; range: { start, end } (either may be missing)
 *   month      'YYYY-MM' or a day: the month to show first (defaults to the selection, else today)
 *   firstDay   0 (Sunday) … 6 (Saturday); default 0
 *   locale     BCP 47 tag for names and digits; default the page's lang, else 'en'
 *   dir        'ltr' or 'rtl'; default the page's direction (it swaps the left/right arrow keys)
 *   today      'YYYY-MM-DD' to treat as today (default: the real date)
 * Events (emit): change { mode, value, start, end, days }, navigate { month }.
 * Handle: getValue(), getRange(), setValue(v), goTo(day), today(), focus(), dispose().
 */
export function createCalendar(host, options = {}, emit = () => {}, deps = {}) {
  const t = deps.t ?? NO_T;
  const mode = options.mode === 'range' ? 'range' : 'single';
  const firstDay = Number.isInteger(options.firstDay) && options.firstDay >= 0 && options.firstDay <= 6 ? options.firstDay : 0;
  const locale = options.locale || document.documentElement.lang || 'en';
  const rtl = (options.dir || document.documentElement.dir || '') === 'rtl';
  const todayDate = () => toDate(options.today) ?? new Date();

  const fmtMonth = new Intl.DateTimeFormat(locale, { month: 'long', year: 'numeric' });
  const fmtLong = new Intl.DateTimeFormat(locale, { weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' });
  const fmtShortDay = new Intl.DateTimeFormat(locale, { weekday: 'short' });
  const fmtWeekday = new Intl.DateTimeFormat(locale, { weekday: 'long' });
  const fmtNumber = new Intl.NumberFormat(locale);

  let selection = selectionFromValue(options.value, mode);
  let focus = toDate(selection.start ?? options.month ?? todayDate()) ?? todayDate();
  let visible = startOfMonth(focus);
  if (!selection.start && options.month) {
    const shown = toDate(`${String(options.month).slice(0, 7)}-01`);
    if (shown) { visible = shown; focus = shown; }
  }

  const id = `mud-calendar-${++uid}`;
  const root = document.createElement('div');
  root.className = 'mud-calendar';
  root.dataset.mode = mode;
  root.setAttribute('role', 'group');
  root.setAttribute('aria-labelledby', `${id}-title`);
  root.dir = rtl ? 'rtl' : 'ltr';
  root.innerHTML = `
    <div class="mud-calendar__bar">
      <button type="button" class="mud-calendar__nav" data-nav="-1" aria-label="${esc(t('calendar.prev', {}, 'Previous month'))}">${svg(rtl ? CHEVRON_RIGHT : CHEVRON_LEFT)}</button>
      <div class="mud-calendar__title" id="${id}-title" aria-live="polite"></div>
      <button type="button" class="mud-calendar__today" data-today>${esc(t('calendar.today', {}, 'Today'))}</button>
      <button type="button" class="mud-calendar__nav" data-nav="1" aria-label="${esc(t('calendar.next', {}, 'Next month'))}">${svg(rtl ? CHEVRON_LEFT : CHEVRON_RIGHT)}</button>
    </div>
    <table class="mud-calendar__grid" role="grid" aria-labelledby="${id}-title">
      <thead><tr></tr></thead>
      <tbody></tbody>
    </table>
    <p class="mud-calendar__status" role="status"></p>`;
  host.append(root);

  const titleEl = root.querySelector('.mud-calendar__title');
  const headRow = root.querySelector('thead tr');
  const body = root.querySelector('tbody');
  const status = root.querySelector('.mud-calendar__status');

  // Weekday headers start on firstDay. 2024-01-07 was a Sunday, so adding the index gives each weekday.
  for (let i = 0; i < 7; i++) {
    const th = document.createElement('th');
    th.scope = 'col';
    const day = new Date(2024, 0, 7 + ((firstDay + i) % 7));
    th.textContent = fmtShortDay.format(day);
    th.setAttribute('aria-label', fmtWeekday.format(day));
    headRow.append(th);
  }

  const isChosen = (iso) => iso === selection.start || iso === selection.end;
  const isRanged = () => Boolean(selection.start && selection.end && selection.start !== selection.end);

  function renderTitle() {
    titleEl.textContent = fmtMonth.format(visible);
  }

  function renderStatus() {
    if (!selection.start) {
      status.textContent = mode === 'range'
        ? t('calendar.pickStart', {}, 'Choose the first day of the range.')
        : t('calendar.none', {}, 'No date selected.');
      return;
    }
    const start = fmtLong.format(toDate(selection.start));
    if (mode === 'single') {
      status.textContent = t('calendar.selected', { date: start }, `Selected: ${start}.`);
      return;
    }
    if (!selection.end) {
      status.textContent = t('calendar.pickEnd', { start }, `From ${start}. Choose the last day.`);
      return;
    }
    const end = fmtLong.format(toDate(selection.end));
    const days = rangeDays(selection);
    status.textContent = t('calendar.range', { start, end, days: fmtNumber.format(days) }, `${start} to ${end} (${days} days).`);
  }

  function dayLabel(date, cell) {
    const parts = [fmtLong.format(date)];
    if (cell.isToday) parts.push(t('calendar.todayLabel', {}, 'today'));
    if (isChosen(cell.iso)) parts.push(t('calendar.chosen', {}, 'selected'));
    else if (inSelection(selection, date)) parts.push(t('calendar.inRange', {}, 'in range'));
    return parts.join(', ');
  }

  function renderGrid() {
    const grid = monthGrid(visible, { firstDay, today: todayDate() });
    const focusIso = toISO(focus);
    const ranged = isRanged();
    body.replaceChildren();
    for (const week of grid.weeks) {
      const tr = document.createElement('tr');
      for (const cell of week) {
        const td = document.createElement('td');
        const chosen = isChosen(cell.iso);
        td.className = 'mud-calendar__cell';
        td.dataset.iso = cell.iso;
        td.setAttribute('role', 'gridcell');
        td.setAttribute('aria-label', dayLabel(cell.date, cell));
        td.setAttribute('aria-selected', String(chosen));
        td.tabIndex = cell.iso === focusIso ? 0 : -1; // roving tab stop: one day of the grid is in the Tab order
        td.classList.toggle('is-outside', !cell.inMonth);
        td.classList.toggle('is-today', cell.isToday);
        td.classList.toggle('is-selected', chosen);
        td.classList.toggle('is-in-range', ranged && inSelection(selection, cell.date));
        td.classList.toggle('is-range-start', ranged && cell.iso === selection.start);
        td.classList.toggle('is-range-end', ranged && cell.iso === selection.end);
        if (cell.isToday) td.setAttribute('aria-current', 'date');
        const span = document.createElement('span');
        span.className = 'mud-calendar__day';
        span.textContent = fmtNumber.format(cell.day);
        td.append(span);
        tr.append(td);
      }
      body.append(tr);
    }
  }

  function render() {
    renderTitle();
    renderGrid();
    renderStatus();
  }

  function focusDayCell() {
    body.querySelector(`[data-iso="${toISO(focus)}"]`)?.focus();
  }

  function emitChange() {
    emit('change', {
      mode,
      value: mode === 'single' ? selection.start : { start: selection.start, end: selection.end },
      start: selection.start,
      end: selection.end,
      days: rangeDays(selection),
    });
  }

  // Shows the month of `date` (when it is another one) and moves the focus there.
  function moveTo(date) {
    focus = date;
    const month = toMonthISO(date);
    const changed = toMonthISO(visible) !== month;
    if (changed) visible = startOfMonth(date);
    return changed;
  }

  function pick(iso, { refocus }) {
    const date = toDate(iso);
    if (!date) return;
    selection = applySelection(selection, date, mode);
    if (moveTo(date)) emit('navigate', { month: toMonthISO(date) });
    render();
    emitChange();
    if (refocus) focusDayCell();
  }

  function shift(months) {
    visible = addMonths(visible, months);
    focus = addMonths(focus, months);
    render();
    emit('navigate', { month: toMonthISO(visible) });
  }

  function goTo(date) {
    if (!date) return;
    if (moveTo(date)) emit('navigate', { month: toMonthISO(date) });
    render();
  }

  // Clicks: a day (inside or outside the shown month) picks it; the nav buttons move the month.
  const onClick = (e) => {
    const nav = e.target.closest('[data-nav]');
    if (nav && root.contains(nav)) {
      shift(Number(nav.dataset.nav));
      return;
    }
    if (e.target.closest('[data-today]')) {
      goTo(todayDate());
      return;
    }
    const cell = e.target.closest('.mud-calendar__cell');
    if (cell && body.contains(cell)) pick(cell.dataset.iso, { refocus: true });
  };

  // Keyboard, on the grid: arrows, Home/End, PageUp/PageDown (with Shift: by year); Enter or Space picks the day.
  const onKeyDown = (e) => {
    const cell = e.target.closest?.('.mud-calendar__cell');
    if (!cell || !body.contains(cell)) return;
    if (e.key === 'Enter' || e.key === ' ') {
      e.preventDefault();
      pick(cell.dataset.iso, { refocus: true });
      return;
    }
    const next = moveFocus(focus, e.key, { firstDay, rtl, shift: e.shiftKey });
    if (!next) return;
    e.preventDefault();
    goTo(next);
    focusDayCell();
  };

  root.addEventListener('click', onClick);
  body.addEventListener('keydown', onKeyDown);
  render();

  return {
    el: root,
    getValue: () => (mode === 'single' ? selection.start : { start: selection.start, end: selection.end }),
    getRange: () => ({ start: selection.start, end: selection.end }),
    setValue(value) {
      selection = selectionFromValue(value, mode);
      if (selection.start) {
        const date = toDate(selection.start);
        if (toMonthISO(visible) !== toMonthISO(date)) visible = startOfMonth(date);
        focus = date;
      }
      render();
    },
    goTo(day) {
      goTo(toDate(day));
    },
    today() {
      goTo(todayDate());
    },
    focus() {
      focusDayCell();
    },
    dispose() {
      root.removeEventListener('click', onClick);
      body.removeEventListener('keydown', onKeyDown);
      root.remove();
    },
  };
}
