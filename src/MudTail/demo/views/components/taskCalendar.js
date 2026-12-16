// Components ▸ Plugins ▸ Task calendar: tasks and shifts on one planning calendar, live.
import { use, hasPlugin, createComponent, createMudButton, t } from 'mudtail';
import taskCalendar from '../../../src/task-calendar/plugin.js';
import { componentPage } from './page.js';

const ensure = () => { if (!hasPlugin('task-calendar')) use(taskCalendar); };

const pad = (n) => String(n).padStart(2, '0');
/** A day offset from today as 'YYYY-MM-DD'. */
const day = (offset) => {
  const d = new Date();
  d.setDate(d.getDate() + offset);
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
};
const at = (offset, time) => `${day(offset)}T${time}`;

/** Sample data: a week of shifts for a small team (one double-booking on purpose), plus tasks. */
export const DEMO_ITEMS = [
  { id: 's1', kind: 'shift', title: 'Front desk', assignee: 'Layla Hassan', start: at(-1, '08:00'), end: at(-1, '16:00'), tone: 'morning', units: [{ id: 'till1', title: 'Till 1', assignee: 'Layla Hassan' }, { id: 'till2', title: 'Till 2', assignee: 'Dalia Mostafa' }, { id: 'desk', title: 'Returns desk' }] },
  { id: 's2', kind: 'shift', title: 'Night watch', assignee: 'Omar Adel', start: at(-1, '22:00'), end: at(0, '06:00'), units: [{ id: 'gate', title: 'Main gate', assignee: 'Omar Adel' }, { id: 'patrol', title: 'Patrol' }] },
  { id: 's3', kind: 'shift', title: 'Front desk', assignee: 'Layla Hassan', start: at(0, '08:00'), end: at(0, '16:00'), units: [{ id: 'till1', title: 'Till 1', assignee: 'Layla Hassan' }, { id: 'till2', title: 'Till 2' }] },
  { id: 's4', kind: 'shift', title: 'Warehouse', assignee: 'Sara Nabil', start: at(0, '12:00'), end: at(0, '20:00'), units: [{ id: 'dockA', title: 'Dock A', assignee: 'Sara Nabil' }, { id: 'dockB', title: 'Dock B', assignee: 'Karim Fathy' }] },
  { id: 's5', kind: 'shift', title: 'Night watch', assignee: 'Omar Adel', start: at(1, '22:00'), end: at(2, '06:00') },
  { id: 's6', kind: 'shift', title: 'Front desk', assignee: 'Layla Hassan', start: at(1, '14:00'), end: at(1, '22:00'), units: [{ id: 'till1', title: 'Till 1', assignee: 'Layla Hassan' }, { id: 'till2', title: 'Till 2' }, { id: 'desk', title: 'Returns desk' }] },
  { id: 's7', kind: 'shift', title: 'Front desk', assignee: 'Layla Hassan', start: at(1, '20:00'), end: at(1, '23:00') },
  { id: 's8', kind: 'shift', title: 'Warehouse', assignee: 'Karim Fathy', start: at(3, '08:00'), end: at(3, '16:00') },
  { id: 't1', kind: 'task', title: 'Stock count', start: at(0, '09:00'), end: at(0, '11:30'), assignee: 'Sara Nabil' },
  { id: 't2', kind: 'task', title: 'Payroll due', start: day(2) },
  { id: 't3', kind: 'task', title: 'Safety drill', start: at(2, '10:00'), end: at(2, '11:00'), assignee: 'Karim Fathy' },
  { id: 't4', kind: 'task', title: 'Supplier call', start: at(0, '10:00'), end: at(0, '10:30') },
];

const note = (text) => {
  const p = document.createElement('p');
  p.className = 'cp-tree-log';
  p.setAttribute('role', 'status');
  p.textContent = text;
  return p;
};

/** The big view: week or month, with the filters and the double-booking count in the calendar itself. */
function mountPlanner(el, view) {
  ensure();
  const host = document.createElement('div');
  const status = note(t('demo.tcal.hint', {}, 'Click a day or an item. Double-booked shifts are counted in the summary line.'));
  const handle = createComponent('task-calendar', host, { items: DEMO_ITEMS, view }, {
    select: (e) => { status.textContent = t('demo.tcal.selected', { title: e.item.title, kind: e.item.kind }, 'Selected {kind}: {title}.'); },
    unit: (e) => { status.textContent = t('demo.tcal.unit', { unit: e.unit.title, shift: e.item.title }, '{unit} in {shift}: assign or change the person here.'); },
    dayclick: (e) => { status.textContent = t('demo.tcal.day', { date: e.date }, 'Day {date}: add a task or shift here from your server.'); },
    navigate: (e) => { status.textContent = t('demo.tcal.nav', { from: e.from, to: e.to }, 'Showing {from} to {to}. Load the items for this range.'); },
  });
  el.append(host, status);
  return () => handle.dispose();
}

/** Reading the calendar's data: the conflicts and the rules, with a button to add an item from outside. */
function mountAdd(el) {
  ensure();
  const host = document.createElement('div');
  const items = DEMO_ITEMS.map((i) => ({ ...i }));
  let n = 0;
  const handle = createComponent('task-calendar', host, { items, view: 'week' }, {});
  const status = note(t('demo.tcal.addHint', {}, 'Add a shift for Layla tomorrow at 21:00 to see the double-booking count change.'));
  const bar = document.createElement('div');
  bar.className = 'cp-row';
  bar.append(createMudButton({ variant: 'outlined', size: 'small', text: t('demo.tcal.add', {}, 'Add a shift for Layla tomorrow 21:00–23:00'), onClick: () => {
    n += 1;
    handle.setItems([...handle.getItems(), { id: `new-${n}`, kind: 'shift', title: 'Extra cover', assignee: 'Layla Hassan', start: at(1, '21:00'), end: at(1, '23:00') }]);
    status.textContent = t('demo.tcal.conflicts', { count: handle.conflicts().length }, 'Double-booked pairs now: {count}.');
  } }));
  el.append(bar, host, status);
  return () => handle.dispose();
}

export const TASK_CALENDAR_PAGE = {
  id: 'task-calendar', label: 'Task calendar', icon: 'dashboard',
  render: () => componentPage({
    title: 'Task calendar', trail: ['Components', 'Plugins'], kinds: ['Plugin', 'JS', 'Shifts', 'Blazor'],
    lead: 'A planning calendar for tasks and shifts, from the sample <code>task-calendar</code> plugin (<code>src/task-calendar</code>). Shifts show their time and person, and the units inside them (a till, a dock, a post), each with its own person; a night shift runs over midnight and shows on both days. Overlapping items sit side by side in the week view, and the summary counts shift hours and double-booked people. The data is local here; your server supplies the items and receives the events.',
    examples: [
      {
        title: 'Month',
        description: 'Six weeks with every item on its day. Tasks and shifts are colour-coded; the toggles hide one kind.',
        code: `
          import { use, createComponent } from 'mudtail';
          import taskCalendar from './plugins/task-calendar/plugin.js';

          use(taskCalendar);
          const cal = createComponent('task-calendar', host, { items, view: 'month' }, {
            select: (e) => openItem(e.item),     // a shift or a task
            unit: (e) => openUnit(e.item, e.unit),// a unit inside a shift
            dayclick: (e) => newItem(e.date),    // 'YYYY-MM-DD'
            navigate: (e) => load(e.from, e.to), // the range now in view
          });`,
        mount: (el) => mountPlanner(el, 'month'),
      },
      {
        title: 'Week',
        description: 'A time grid with 24 hours. Items that overlap in time sit side by side; all-day tasks go in the strip at the top. Shifts that cross midnight appear on both days.',
        code: `
          const cal = createComponent('task-calendar', host, { items, view: 'week', date: '2026-12-20' }, onEvent);
          cal.setItems(newItems);       // when the server pushes a change
          cal.conflicts();              // [{ a, b }] pairs of double-booked shifts`,
        mount: (el) => mountPlanner(el, 'week'),
      },
      {
        title: 'Change the plan',
        description: 'Items can be replaced at any time; the view and the double-booking count update with them.',
        code: false,
        mount: mountAdd,
      },
    ],
    api: [
      { title: 'Items', rows: [
        ['id, title', 'Identify the item and show it.'],
        ['kind', '<code>\'shift\'</code> or <code>\'task\'</code> (default). Shifts are timed; tasks can be all day.'],
        ['start, end', '<code>\'YYYY-MM-DD\'</code> (all day) or <code>\'YYYY-MM-DDTHH:MM\'</code>. A timed item without an end lasts an hour; an end on a later day is allowed (night shifts).'],
        ['assignee, tone, notes', 'Who it is for (shown and used for double-booking checks), a colour name, a note.'],
        ['units', '<code>[{ id, title, assignee }]</code>: the units inside a shift (a till, a dock, a post). Shown inside the shift; clicking one raises <code>unit</code>.'],
      ] },
      { title: 'Options', rows: [
        ['items', 'The list of items (see above).'],
        ['view', '<code>\'month\'</code> (default) or <code>\'week\'</code>.'],
        ['date', '<code>\'YYYY-MM-DD\'</code>: the day to show (default today).'],
        ['kinds, firstDay, locale, dir, today', 'Filter kinds; week start (0–6); names and digits; right-to-left; the day treated as today.'],
      ] },
      { title: 'Events', rows: [
        ['select', '<code>{ item }</code>: an item was clicked.'],
        ['unit', '<code>{ item, unit }</code>: a unit inside a shift was clicked.'],
        ['dayclick', '<code>{ date }</code>: an empty part of a day was clicked, or Enter on a focused day.'],
        ['navigate', '<code>{ view, date, from, to }</code>: the range in view changed.'],
        ['view, filter', '<code>{ view }</code> / <code>{ kinds }</code> when the view or the kind filter changes.'],
      ] },
      { title: 'Handle', rows: [
        ['setItems(list), getItems()', 'Replace or read the items.'],
        ['setView(v), goTo(day), today(), setFilter(kinds)', 'Move around and filter.'],
        ['conflicts()', 'Double-booked shift pairs in the visible kinds: <code>[{ a, b }]</code> item ids.'],
        ['focus(), dispose()', 'Focus the calendar; remove it.'],
      ] },
    ],
  }),
};
