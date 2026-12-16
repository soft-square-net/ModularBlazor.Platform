// MudTail Task Calendar: a big planning calendar for tasks and shifts. Month view (six weeks, each day lists its items)
// and week view (a time grid with overlapping items side by side). Vanilla DOM; the host passes the items, listens to
// the events, and keeps its data. Colours come from the theme tokens, so light and dark mode follow the page.

import {
  MINUTES_PER_DAY, addDays, addMonths, coversDay, formatMinutes, inDays, itemsByDay, layoutDay, monthWeeks, normalizeItems,
  shiftConflicts, shiftMinutes, startOfMonth, toDate, toISO, toMonthISO, weekDays,
} from './model.js';

const NO_T = (key, params, fallback) => fallback;
const esc = (s) => String(s ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
const CHEVRON_LEFT = '<path d="m15 18-6-6 6-6"/>';
const CHEVRON_RIGHT = '<path d="m9 18 6-6-6-6"/>';
const svg = (path) => `<svg class="mud-tcal__icon" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" focusable="false">${path}</svg>`;

const VIEWS = ['month', 'week'];
const KINDS = ['task', 'shift'];
const HOUR_HEIGHT_REM = 3.5;
let uid = 0;

/**
 * options:
 *   items     [{ id, title, kind: 'task'|'shift', start, end, assignee, tone, notes }]; start/end 'YYYY-MM-DD' (all day for
 *             tasks) or 'YYYY-MM-DDTHH:MM'. A shift may end on a later day (night shifts).
 *   view      'month' (default) or 'week'
 *   date      'YYYY-MM-DD': the day to show (default today)
 *   kinds     which kinds show: default ['task', 'shift']
 *   firstDay  0 (Sunday) … 6 (Saturday); default 0
 *   locale, dir, today   as in the date picker
 * Events: select { item }, unit { item, unit }, dayclick { date }, navigate { view, date, from, to }, filter { kinds }.
 * Handle: setItems(list), getItems(), setView(v), goTo(day), today(), setFilter(kinds), conflicts(), dispose().
 */
export function createTaskCalendar(host, options = {}, emit = () => {}, deps = {}) {
  const t = deps.t ?? NO_T;
  let items = normalizeItems(options.items);
  let view = VIEWS.includes(options.view) ? options.view : 'month';
  let kinds = new Set(Array.isArray(options.kinds) ? options.kinds.filter((k) => KINDS.includes(k)) : KINDS);
  const firstDay = Number.isInteger(options.firstDay) && options.firstDay >= 0 && options.firstDay <= 6 ? options.firstDay : 0;
  const locale = options.locale || document.documentElement.lang || 'en';
  const rtl = (options.dir || document.documentElement.dir || '') === 'rtl';
  const todayDate = () => toDate(options.today) ?? new Date();
  let anchor = toDate(options.date) ?? todayDate(); // the day in view (its month, or its week)
  let focusIso = toISO(anchor);

  const fmtMonth = new Intl.DateTimeFormat(locale, { month: 'long', year: 'numeric' });
  const fmtDay = new Intl.DateTimeFormat(locale, { day: 'numeric', month: 'long', year: 'numeric' });
  const fmtShort = new Intl.DateTimeFormat(locale, { day: 'numeric', month: 'short' });
  const fmtWeekday = new Intl.DateTimeFormat(locale, { weekday: 'short' });
  const fmtWeekdayLong = new Intl.DateTimeFormat(locale, { weekday: 'long', day: 'numeric', month: 'long' });

  const id = `mud-tcal-${++uid}`;
  const root = document.createElement('div');
  root.className = 'mud-tcal';
  root.dir = rtl ? 'rtl' : 'ltr';
  root.setAttribute('role', 'region');
  root.setAttribute('aria-labelledby', `${id}-title`);
  root.innerHTML = `
    <div class="mud-tcal__bar">
      <button type="button" class="mud-tcal__nav" data-step="-1" aria-label="${esc(t('taskcal.prev', {}, 'Previous'))}">${svg(rtl ? CHEVRON_RIGHT : CHEVRON_LEFT)}</button>
      <button type="button" class="mud-tcal__today" data-today>${esc(t('taskcal.today', {}, 'Today'))}</button>
      <button type="button" class="mud-tcal__nav" data-step="1" aria-label="${esc(t('taskcal.next', {}, 'Next'))}">${svg(rtl ? CHEVRON_LEFT : CHEVRON_RIGHT)}</button>
      <h2 class="mud-tcal__title" id="${id}-title" aria-live="polite"></h2>
      <div class="mud-tcal__seg" role="group" aria-label="${esc(t('taskcal.view', {}, 'View'))}">
        <button type="button" data-view="month" aria-pressed="false">${esc(t('taskcal.month', {}, 'Month'))}</button>
        <button type="button" data-view="week" aria-pressed="false">${esc(t('taskcal.week', {}, 'Week'))}</button>
      </div>
      <div class="mud-tcal__seg" role="group" aria-label="${esc(t('taskcal.filter', {}, 'Show'))}">
        <button type="button" data-kind="task" aria-pressed="true"><span class="mud-tcal__dot is-task"></span>${esc(t('taskcal.tasks', {}, 'Tasks'))}</button>
        <button type="button" data-kind="shift" aria-pressed="true"><span class="mud-tcal__dot is-shift"></span>${esc(t('taskcal.shifts', {}, 'Shifts'))}</button>
      </div>
    </div>
    <p class="mud-tcal__summary" role="status"></p>
    <div class="mud-tcal__body"></div>`;
  host.append(root);

  const titleEl = root.querySelector('.mud-tcal__title');
  const summaryEl = root.querySelector('.mud-tcal__summary');
  const body = root.querySelector('.mud-tcal__body');

  const visibleItems = () => items.filter((i) => kinds.has(i.kind));

  function range() {
    if (view === 'week') {
      const days = weekDays(anchor, firstDay);
      return { from: days[0], to: days[6], days };
    }
    const weeks = monthWeeks(anchor, firstDay);
    return { from: weeks[0][0], to: weeks[5][6], days: weeks.flat(), weeks };
  }

  function renderBar() {
    root.querySelectorAll('[data-view]').forEach((b) => b.setAttribute('aria-pressed', String(b.dataset.view === view)));
    root.querySelectorAll('[data-kind]').forEach((b) => b.setAttribute('aria-pressed', String(kinds.has(b.dataset.kind))));
    titleEl.textContent = view === 'week'
      ? (() => { const d = weekDays(anchor, firstDay); return `${fmtShort.format(toDate(d[0]))} – ${fmtDay.format(toDate(d[6]))}`; })()
      : fmtMonth.format(startOfMonth(anchor));
  }

  function renderSummary(r) {
    const shown = visibleItems();
    const inView = shown.filter((i) => i.kind === 'shift' && inDays(i, r.from, r.to));
    const minutes = shiftMinutes(shown, r.days);
    const hours = (minutes / 60).toFixed(minutes % 60 ? 1 : 0);
    const conflicts = shiftConflicts(inView).length;
    summaryEl.textContent = t('taskcal.summary', { shifts: inView.length, hours, conflicts }, `${inView.length} shifts, ${hours} h of shift time in view${conflicts ? `, ${conflicts} double-booked` : ''}.`);
  }

  // An item is a button. A shift with units is a group: its header selects the shift and each unit is a button of its own.
  function itemElement(item, day) {
    const time = item.allDay
      ? t('taskcal.allDay', {}, 'All day')
      : `${formatMinutes(item.startDay === day ? item.startMin : 0)}${item.endDay !== item.startDay || item.endMin !== item.startMin ? ` – ${item.endDay === day ? formatMinutes(item.endMin) : '…'}` : ''}`;
    const kind = item.kind === 'shift' ? t('taskcal.shift', {}, 'Shift') : t('taskcal.task', {}, 'Task');
    const label = `${kind}: ${item.title}, ${time}${item.assignee ? `, ${item.assignee}` : ''}`;
    const kindClass = `is-${item.kind}${item.tone ? ` tone-${esc(item.tone)}` : ''}`;
    const head = document.createElement('button');
    head.type = 'button';
    head.innerHTML = `<span class="mud-tcal__time">${esc(time)}</span><span class="mud-tcal__name">${esc(item.title)}</span>${item.assignee ? `<span class="mud-tcal__who">${esc(item.assignee)}</span>` : ''}`;
    head.addEventListener('click', (e) => { e.stopPropagation(); emit('select', { item: { ...item } }); });
    if (!item.units?.length) {
      head.className = `mud-tcal__item ${kindClass}`;
      head.dataset.id = item.id;
      head.setAttribute('aria-label', label);
      return head;
    }
    const group = document.createElement('div');
    group.className = `mud-tcal__item mud-tcal__item--group ${kindClass}`;
    group.dataset.id = item.id;
    group.setAttribute('role', 'group');
    group.setAttribute('aria-label', label);
    head.className = 'mud-tcal__head';
    const list = document.createElement('ul');
    list.className = 'mud-tcal__units';
    list.setAttribute('aria-label', t('taskcal.units', {}, 'Units'));
    for (const unit of item.units) {
      const li = document.createElement('li');
      const btn = document.createElement('button');
      btn.type = 'button';
      btn.className = 'mud-tcal__unit';
      btn.dataset.unit = unit.id;
      btn.innerHTML = `<span class="mud-tcal__unit-name">${esc(unit.title)}</span>${unit.assignee ? `<span class="mud-tcal__who">${esc(unit.assignee)}</span>` : ''}`;
      btn.setAttribute('aria-label', `${unit.title}${unit.assignee ? `, ${unit.assignee}` : ''}`);
      btn.addEventListener('click', (e) => { e.stopPropagation(); emit('unit', { item: { ...item }, unit: { ...unit } }); });
      li.append(btn);
      list.append(li);
    }
    group.append(head, list);
    return group;
  }

  function renderMonth(r) {
    const byDay = itemsByDay(visibleItems(), r.days);
    const current = toMonthISO(anchor);
    const grid = document.createElement('div');
    grid.className = 'mud-tcal__month';
    grid.setAttribute('role', 'grid');
    const head = document.createElement('div');
    head.className = 'mud-tcal__heads';
    head.setAttribute('role', 'row');
    for (let i = 0; i < 7; i++) {
      const day = new Date(2024, 0, 7 + ((firstDay + i) % 7));
      const th = document.createElement('div');
      th.setAttribute('role', 'columnheader');
      th.textContent = fmtWeekday.format(day);
      head.append(th);
    }
    grid.append(head);
    for (const week of r.weeks) {
      const row = document.createElement('div');
      row.setAttribute('role', 'row');
      row.className = 'mud-tcal__week';
      for (const iso of week) {
        const cell = document.createElement('div');
        cell.className = 'mud-tcal__cell';
        cell.setAttribute('role', 'gridcell');
        cell.dataset.day = iso;
        cell.tabIndex = iso === focusIso ? 0 : -1;
        const date = toDate(iso);
        cell.classList.toggle('is-outside', toMonthISO(date) !== current);
        cell.classList.toggle('is-today', iso === toISO(todayDate()));
        cell.setAttribute('aria-label', fmtWeekdayLong.format(date));
        const num = document.createElement('div');
        num.className = 'mud-tcal__num';
        num.textContent = String(date.getDate());
        cell.append(num);
        const list = document.createElement('div');
        list.className = 'mud-tcal__list';
        for (const item of byDay[iso]) list.append(itemElement(item, iso));
        cell.append(list);
        row.append(cell);
      }
      grid.append(row);
    }
    body.replaceChildren(grid);
  }

  function renderWeek(r) {
    const days = r.days;
    const all = visibleItems();
    const cols = days.map((day) => ({ day, timed: layoutDay(all, day), allDay: all.filter((i) => i.allDay && coversDay(i, day)) }));
    const wrap = document.createElement('div');
    wrap.className = 'mud-tcal__week-view';
    wrap.style.setProperty('--mud-tcal-hour', `${HOUR_HEIGHT_REM}rem`);
    const head = document.createElement('div');
    head.className = 'mud-tcal__week-head';
    head.innerHTML = '<div class="mud-tcal__gutter"></div>' + days.map((day) => {
      const d = toDate(day);
      return `<div class="mud-tcal__colhead${toISO(todayDate()) === day ? ' is-today' : ''}" data-day="${day}"><span>${esc(fmtWeekday.format(d))}</span><strong>${d.getDate()}</strong></div>`;
    }).join('');
    const allDay = document.createElement('div');
    allDay.className = 'mud-tcal__allday';
    const allDayGutter = document.createElement('div');
    allDayGutter.className = 'mud-tcal__gutter';
    allDayGutter.textContent = t('taskcal.allDay', {}, 'All day');
    allDay.append(allDayGutter);
    for (const c of cols) {
      const holder = document.createElement('div');
      holder.className = 'mud-tcal__col';
      holder.dataset.day = c.day;
      for (const item of c.allDay) holder.append(itemElement(item, c.day));
      allDay.append(holder);
    }
    const grid = document.createElement('div');
    grid.className = 'mud-tcal__timegrid';
    const gutter = document.createElement('div');
    gutter.className = 'mud-tcal__gutter mud-tcal__hours';
    for (let h = 0; h < 24; h++) {
      const label = document.createElement('div');
      label.className = 'mud-tcal__hour';
      label.textContent = formatMinutes(h * 60);
      gutter.append(label);
    }
    grid.append(gutter);
    for (const c of cols) {
      const col = document.createElement('div');
      col.className = 'mud-tcal__col mud-tcal__col--time';
      col.dataset.day = c.day;
      col.tabIndex = c.day === focusIso ? 0 : -1;
      col.setAttribute('role', 'gridcell');
      col.setAttribute('aria-label', fmtWeekdayLong.format(toDate(c.day)));
      for (let h = 0; h < 24; h++) {
        const line = document.createElement('div');
        line.className = 'mud-tcal__hline';
        col.append(line);
      }
      for (const seg of c.timed) {
        const btn = itemElement(seg.item, c.day);
        btn.classList.add('mud-tcal__block');
        const cols_ = seg.columns;
        btn.style.top = `${(seg.startMin / MINUTES_PER_DAY) * 100}%`;
        btn.style.height = `${Math.max(((seg.endMin - seg.startMin) / MINUTES_PER_DAY) * 100, 2.5)}%`;
        btn.style.insetInlineStart = `calc(${(seg.column / cols_) * 100}% + 2px)`;
        btn.style.width = `calc(${100 / cols_}% - 4px)`;
        col.append(btn);
      }
      grid.append(col);
    }
    wrap.append(head, allDay, grid);
    body.replaceChildren(wrap);
  }

  function render() {
    const r = range();
    renderBar();
    renderSummary(r);
    if (view === 'week') renderWeek(r); else renderMonth(r);
  }

  function focusCell() {
    const sel = view === 'week' ? `[data-day="${focusIso}"]` : `.mud-tcal__cell[data-day="${focusIso}"]`;
    body.querySelector(sel)?.focus();
  }

  function setAnchor(date, { notify = true } = {}) {
    const previous = range();
    anchor = toDate(date) ?? anchor;
    focusIso = toISO(anchor);
    render();
    const next = range();
    if (notify && (previous.from !== next.from || previous.to !== next.to)) {
      emit('navigate', { view, date: focusIso, from: next.from, to: next.to });
    }
  }

  const onClick = (e) => {
    const step = e.target.closest('[data-step]');
    if (step) { setAnchor(view === 'week' ? addDays(anchor, 7 * Number(step.dataset.step)) : addMonths(anchor, Number(step.dataset.step))); return; }
    if (e.target.closest('[data-today]')) { setAnchor(todayDate()); return; }
    const v = e.target.closest('[data-view]');
    if (v) { setView(v.dataset.view); emit('view', { view }); return; }
    const k = e.target.closest('[data-kind]');
    if (k) { toggleKind(k.dataset.kind); return; }
    if (e.target.closest('.mud-tcal__item')) return;
    const cell = e.target.closest('[data-day]');
    if (cell && body.contains(cell)) {
      focusIso = cell.dataset.day;
      emit('dayclick', { date: focusIso });
    }
  };

  const onKeyDown = (e) => {
    const cell = e.target.closest?.('[data-day]');
    if (!cell || !body.contains(cell) || e.target.closest?.('.mud-tcal__item')) return;
    const steps = { ArrowLeft: rtl ? 1 : -1, ArrowRight: rtl ? -1 : 1, ArrowUp: -7, ArrowDown: 7 };
    if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); emit('dayclick', { date: cell.dataset.day }); return; }
    if (e.key in steps) {
      e.preventDefault();
      focusIso = toISO(addDays(cell.dataset.day, steps[e.key]));
      const r = range();
      if (focusIso < r.from || focusIso > r.to) setAnchor(focusIso);
      else { render(); }
      focusCell();
    }
  };

  function setView(next) {
    if (!VIEWS.includes(next)) return;
    view = next;
    render();
  }

  function toggleKind(kind) {
    if (kinds.has(kind)) kinds.delete(kind); else kinds.add(kind);
    render();
    emit('filter', { kinds: [...kinds] });
  }

  root.addEventListener('click', onClick);
  body.addEventListener('keydown', onKeyDown);
  render();

  return {
    el: root,
    setItems(list) { items = normalizeItems(list); render(); },
    getItems: () => items.map((i) => ({ ...i })),
    setView(next) { setView(next); },
    goTo(day) { setAnchor(day); },
    today() { setAnchor(todayDate()); },
    setFilter(list) { kinds = new Set((list ?? []).filter((k) => KINDS.includes(k))); render(); },
    conflicts: () => shiftConflicts(visibleItems()),
    focus: () => focusCell(),
    dispose() {
      root.removeEventListener('click', onClick);
      body.removeEventListener('keydown', onKeyDown);
      root.remove();
    },
  };
}
