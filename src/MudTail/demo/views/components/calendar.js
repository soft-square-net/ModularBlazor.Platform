// Components ▸ Plugins ▸ Calendar: the calendar plugin, live: a single date, a date range, the keyboard, and its API.
import { use, hasPlugin, createComponent, createMudButton, t } from 'mudtail';
import calendar from '../../../src/calendar/plugin.js';
import { componentPage } from './page.js';

const ensure = () => { if (!hasPlugin('calendar')) use(calendar); };

const iso = (days) => {
  const d = new Date(Date.now() + days * 86_400_000);
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
};

const log = (text) => {
  const p = document.createElement('p');
  p.className = 'cp-tree-log';
  p.setAttribute('role', 'status');
  p.textContent = text;
  return p;
};

/** One date: the calendar and what it reports. */
function mountSingle(el) {
  ensure();
  const host = document.createElement('div');
  const status = log(t('demo.cal.hint', {}, 'Pick a day, or use the arrow keys on the grid and press Enter.'));
  const handle = createComponent('calendar', host, { mode: 'single', value: iso(3) }, {
    change: (e) => { status.textContent = t('demo.cal.picked', { date: e.value ?? '—' }, 'change → {date}'); },
    navigate: (e) => { status.textContent = t('demo.cal.navigated', { month: e.month }, 'navigate → {month}'); },
  });
  el.append(host, status);
  return () => handle.dispose();
}

/** A range: the first pick opens it, the second closes it (either order). Clear empties it. */
function mountRange(el) {
  ensure();
  const host = document.createElement('div');
  const status = log(t('demo.cal.rangeHint', {}, 'Pick the first day, then the last. A third pick starts a new range.'));
  const handle = createComponent('calendar', host, { mode: 'range', value: { start: iso(2), end: iso(6) } }, {
    change: (e) => {
      status.textContent = e.end
        ? t('demo.cal.range', { start: e.start, end: e.end, days: e.days }, '{start} → {end}: {days} days.')
        : t('demo.cal.open', { start: e.start }, 'Range opened at {start}. Pick the last day.');
    },
  });
  const bar = document.createElement('div');
  bar.className = 'cp-row';
  bar.append(createMudButton({ variant: 'outlined', size: 'small', text: t('demo.cal.clear', {}, 'Clear'), onClick: () => {
    handle.setValue({ start: null, end: null });
    status.textContent = t('demo.cal.cleared', {}, 'Cleared.');
  } }));
  el.append(bar, host, status);
  return () => handle.dispose();
}

/** Right to left, Arabic: the arrow keys swap, the weeks start on Saturday. */
function mountRtl(el) {
  ensure();
  const host = document.createElement('div');
  host.dir = 'rtl';
  const handle = createComponent('calendar', host, { mode: 'range', value: { start: iso(-3), end: iso(1) }, locale: 'ar', dir: 'rtl', firstDay: 6 }, {});
  el.append(host);
  return () => handle.dispose();
}

export const CALENDAR_PAGE = {
  id: 'calendar', label: 'Calendar', icon: 'dashboard',
  render: () => componentPage({
    title: 'Calendar', trail: ['Components', 'Plugins'], kinds: ['Plugin', 'JS', 'Keyboard', 'Blazor'],
    lead: 'A month view from the sample <code>calendar</code> plugin (<code>src/calendar</code>): pick one date or a date range, move by month with the buttons or the keyboard, and jump to today. Colours come from the theme, so it follows light and dark mode. The component keeps its selection and reports every change; your server stores what you need.',
    examples: [
      {
        title: 'Single date',
        description: 'The selected day is filled; today has a ring. Previous and next month move the view, Today goes back to the current month.',
        code: `
          import { use, createComponent } from 'mudtail';
          import calendar from './calendar/plugin.js';

          use(calendar);
          const cal = createComponent('calendar', host, { mode: 'single', value: '2026-12-19' }, {
            change: (e) => save(e.value),          // 'YYYY-MM-DD'
            navigate: (e) => load(e.month),        // 'YYYY-MM' when the shown month changes
          });`,
        mount: mountSingle,
      },
      {
        title: 'Date range',
        description: 'The first pick opens the range; the second closes it, in either order. Days in between are shaded and the status line gives the count. A pick after a finished range starts a new one.',
        code: `
          const cal = createComponent('calendar', host, { mode: 'range', value: { start: '2026-12-18', end: '2026-12-22' } }, {
            change: (e) => e.end && save({ start: e.start, end: e.end, days: e.days }),
          });
          cal.setValue({ start: null, end: null });   // clear`,
        mount: mountRange,
      },
      {
        title: 'Right to left, Arabic',
        description: 'With <code>dir: \'rtl\'</code> the layout mirrors, the arrow keys swap, and the week starts on Saturday (<code>firstDay: 6</code>). Names and digits follow the locale.',
        code: `
          createComponent('calendar', host, { mode: 'range', locale: 'ar', dir: 'rtl', firstDay: 6 }, onEvent);`,
        mount: mountRtl,
      },
      {
        title: 'Keyboard',
        description: 'The grid is one tab stop: Tab reaches it, then the arrow keys move the focused day. Enter or Space picks it. The month changes when the focus leaves it.',
        code: false,
        html: `
          <ul class="cp-list">
            <li><kbd>←</kbd> <kbd>→</kbd> one day (swapped in right-to-left)</li>
            <li><kbd>↑</kbd> <kbd>↓</kbd> one week</li>
            <li><kbd>Home</kbd> <kbd>End</kbd> first and last day of the week</li>
            <li><kbd>PageUp</kbd> <kbd>PageDown</kbd> one month; with <kbd>Shift</kbd>, one year</li>
            <li><kbd>Enter</kbd> <kbd>Space</kbd> pick the focused day</li>
          </ul>`,
      },
    ],
    api: [
      { title: 'Options', rows: [
        ['mode', '<code>\'single\'</code> (default) or <code>\'range\'</code>.'],
        ['value', 'single: <code>\'YYYY-MM-DD\'</code>; range: <code>{ start, end }</code>, either may be missing.'],
        ['month', '<code>\'YYYY-MM\'</code>: the month to show first (default: the selection, else today).'],
        ['firstDay', '<code>0</code> (Sunday) to <code>6</code> (Saturday).'],
        ['locale, dir', 'Names and digits; <code>\'rtl\'</code> mirrors the layout and swaps the left and right keys. Default: the page\'s.'],
        ['today', '<code>\'YYYY-MM-DD\'</code> to treat as today (default: the real date).'],
      ] },
      { title: 'Events', rows: [
        ['change', '<code>{ mode, value, start, end, days }</code>: after a pick. For a range, <code>end</code> is null until the second pick.'],
        ['navigate', '<code>{ month }</code> (<code>\'YYYY-MM\'</code>) when the shown month changes.'],
      ] },
      { title: 'Handle', rows: [
        ['getValue(), getRange()', 'The selection: a date string (single) or <code>{ start, end }</code>.'],
        ['setValue(v)', 'Sets the selection and shows its month. Null or an invalid date clears it.'],
        ['goTo(date), today()', 'Shows a month and moves the focus there (without changing the selection).'],
        ['focus(), dispose()', 'Moves the focus to the focused day; removes the calendar.'],
      ] },
      { title: 'Plugin API (getPlugin(\'calendar\'))', rows: [
        ['create(host, options, onEvent)', 'The same component, through the plugin.'],
        ['monthGrid, moveFocus, applySelection, selectionFromValue, rangeDays', 'The rules without a DOM, for servers and tests.'],
      ] },
    ],
  }),
};
