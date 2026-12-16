// Components ▸ Plugins ▸ Task calendar: tasks and shift groups on one planning calendar, live.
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

/**
 * Sample data: one shift group per period of the day (Morning, Night, Warehouse). Each group holds its shifts, one
 * per time block with its own person; a shift can hold units (a till, a dock). Layla is double-booked today on purpose.
 */
export const DEMO_ITEMS = [
  { id: 'g-morning-1', kind: 'shift', title: 'Morning', tone: 'morning', shifts: [
    { id: 'm1a', start: at(-1, '08:00'), end: at(-1, '14:00'), assignee: 'Layla Hassan', units: [{ id: 'till1', title: 'Till 1', assignee: 'Layla Hassan' }, { id: 'till2', title: 'Till 2', assignee: 'Dalia Mostafa' }, { id: 'desk', title: 'Returns desk' }] },
    { id: 'm1b', start: at(-1, '14:15'), end: at(-1, '20:30'), assignee: 'Dalia Mostafa', units: [{ id: 'till1', title: 'Till 1' }] },
  ] },
  { id: 'g-night-1', kind: 'shift', title: 'Night', shifts: [
    { id: 'n1', start: at(-1, '22:00'), end: at(0, '06:00'), assignee: 'Omar Adel', units: [{ id: 'gate', title: 'Main gate', assignee: 'Omar Adel' }, { id: 'patrol', title: 'Patrol' }] },
  ] },
  { id: 'g-morning-0', kind: 'shift', title: 'Morning', tone: 'morning', shifts: [
    { id: 'm0a', start: at(0, '08:00'), end: at(0, '14:00'), assignee: 'Layla Hassan', units: [{ id: 'till1', title: 'Till 1', assignee: 'Layla Hassan' }, { id: 'till2', title: 'Till 2' }] },
    { id: 'm0b', start: at(0, '14:15'), end: at(0, '20:30'), assignee: 'Sara Nabil' },
  ] },
  { id: 'g-evening-0', kind: 'shift', title: 'Evening', shifts: [
    { id: 'e0', start: at(0, '13:00'), end: at(0, '19:00'), assignee: 'Layla Hassan' },
  ] },
  { id: 'g-morning-1b', kind: 'shift', title: 'Morning', tone: 'morning', shifts: [
    { id: 'm2a', start: at(1, '08:00'), end: at(1, '14:00'), assignee: 'Karim Fathy', units: [{ id: 'dockA', title: 'Dock A', assignee: 'Karim Fathy' }, { id: 'dockB', title: 'Dock B' }] },
    { id: 'm2b', start: at(1, '14:15'), end: at(1, '20:30'), assignee: 'Sara Nabil', units: [{ id: 'dockA', title: 'Dock A' }] },
  ] },
  { id: 'g-night-2', kind: 'shift', title: 'Night', shifts: [
    { id: 'n2', start: at(1, '22:00'), end: at(2, '06:00'), assignee: 'Omar Adel' },
  ] },
  { id: 'g-warehouse-3', kind: 'shift', title: 'Warehouse', shifts: [
    { id: 'w3', start: at(3, '08:00'), end: at(3, '16:00'), assignee: 'Karim Fathy' },
  ] },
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
  const status = note(t('demo.tcal.hint', {}, 'Click a day, a shift group, a shift or a unit. Double-booked shifts are counted in the summary line.'));
  const handle = createComponent('task-calendar', host, { items: DEMO_ITEMS, view }, {
    select: (e) => { status.textContent = e.shift
      ? t('demo.tcal.shift', { shift: e.shift.assignee || e.item.title, group: e.item.title }, '{shift} in the {group} group: edit the shift here.')
      : t('demo.tcal.selected', { title: e.item.title, kind: e.item.kind }, 'Selected {kind}: {title}.'); },
    unit: (e) => { status.textContent = t('demo.tcal.unit', { unit: e.unit.title, shift: e.shift.assignee || e.item.title }, '{unit} in the shift of {shift}: assign or change the person here.'); },
    dayclick: (e) => { status.textContent = t('demo.tcal.day', { date: e.date }, 'Day {date}: add a task or shift group here from your server.'); },
    navigate: (e) => { status.textContent = t('demo.tcal.nav', { from: e.from, to: e.to }, 'Showing {from} to {to}. Load the items for this range.'); },
  });
  el.append(host, status);
  return () => handle.dispose();
}

/** Changing the plan: adding a shift group from outside the calendar, and the double-booking count it changes. */
function mountAdd(el) {
  ensure();
  const host = document.createElement('div');
  const items = DEMO_ITEMS.map((i) => ({ ...i }));
  let n = 0;
  const handle = createComponent('task-calendar', host, { items, view: 'week' }, {});
  const status = note(t('demo.tcal.addHint', {}, 'Add a late shift for Layla today at 15:00 to see the double-booking count change.'));
  const bar = document.createElement('div');
  bar.className = 'cp-row';
  bar.append(createMudButton({ variant: 'outlined', size: 'small', text: t('demo.tcal.add', {}, 'Add a late shift for Layla today, 15:00–18:00'), onClick: () => {
    n += 1;
    handle.setItems([...handle.getItems(), { id: `late-${n}`, kind: 'shift', title: 'Late cover', shifts: [
      { id: `late-${n}-a`, start: at(0, '15:00'), end: at(0, '18:00'), assignee: 'Layla Hassan' },
    ] }]);
    status.textContent = t('demo.tcal.conflicts', { count: handle.conflicts().length }, 'Double-booked pairs now: {count}.');
  } }));
  el.append(bar, host, status);
  return () => handle.dispose();
}

export const TASK_CALENDAR_PAGE = {
  id: 'task-calendar', label: 'Task calendar', icon: 'dashboard',
  render: () => componentPage({
    title: 'Task calendar', trail: ['Components', 'Plugins'], kinds: ['Plugin', 'JS', 'Shifts', 'Blazor'],
    lead: 'A planning calendar for tasks and shifts, from the sample <code>task-calendar</code> plugin (<code>src/task-calendar</code>). Each day shows its shift groups (Morning, Night). A group is a container that holds the actual shifts of that period, one per time block, such as Morning 08:00–14:00 then 14:15–20:30, each with its own person. A shift can hold units (a till, a dock), and a night group runs over midnight and shows on both days. The summary counts shift hours and double-booked people. The data is local here; your server supplies the items and receives the events.',
    examples: [
      {
        title: 'Month',
        description: 'Six weeks with every shift group on its day. Tasks and shift groups are colour-coded; the toggles hide one kind.',
        code: `
          import { use, createComponent } from 'mudtail';
          import taskCalendar from './plugins/task-calendar/plugin.js';

          use(taskCalendar);
          const cal = createComponent('task-calendar', host, { items, view: 'month' }, {
            select: (e) => openItem(e.item, e.shift), // a group, or one of its shifts
            unit: (e) => openUnit(e.shift, e.unit),   // a unit inside a shift
            dayclick: (e) => newItem(e.date),         // 'YYYY-MM-DD'
            navigate: (e) => load(e.from, e.to),      // the range now in view
          });`,
        mount: (el) => mountPlanner(el, 'month'),
      },
      {
        title: 'Week',
        description: 'A time grid with 24 hours. Each shift group is a block holding its shifts in time order; overlapping groups sit side by side, and all-day tasks go in the strip at the top.',
        code: `
          const cal = createComponent('task-calendar', host, { items, view: 'week', date: '2026-12-20' }, onEvent);
          cal.setItems(newItems);       // when the server pushes a change
          cal.conflicts();              // [{ a, b }] pairs of double-booked shift ids`,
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
      { title: 'Tasks', rows: [
        ['id, title, kind', '<code>\'task\'</code> (default): one item, all day or timed.'],
        ['start, end', '<code>\'YYYY-MM-DD\'</code> (all day) or <code>\'YYYY-MM-DDTHH:MM\'</code>. A timed task without an end lasts an hour.'],
        ['assignee, tone, notes', 'Who it is for (shown), a colour name, a note.'],
      ] },
      { title: 'Shift groups', rows: [
        ['id, title, kind', '<code>\'shift\'</code>: a container for one period of the day, such as Morning or Night. Its span runs from its first shift to its last.'],
        ['shifts', '<code>[{ id, start, end, assignee, units }]</code>: the actual shifts in the group, one per time block (08:00–14:00, then 14:15–20:30). Each has its own person; a night shift may end on a later day.'],
        ['units', 'On a shift: <code>[{ id, title, assignee }]</code>, the units inside it (a till, a dock, a post). Clicking one raises <code>unit</code>.'],
        ['tone, notes', 'A colour name and a note for the group.'],
      ] },
      { title: 'Options', rows: [
        ['items', 'The list of tasks and shift groups (see above).'],
        ['view', '<code>\'month\'</code> (default) or <code>\'week\'</code>.'],
        ['date', '<code>\'YYYY-MM-DD\'</code>: the day to show (default today).'],
        ['kinds, firstDay, locale, dir, today', 'Filter kinds; week start (0–6); names and digits; right-to-left; the day treated as today.'],
      ] },
      { title: 'Events', rows: [
        ['select', '<code>{ item, shift? }</code>: a group was clicked (<code>item</code>), or one of its shifts (<code>shift</code> too), or a task (<code>item</code> only).'],
        ['unit', '<code>{ item, shift, unit }</code>: a unit inside a shift was clicked.'],
        ['dayclick', '<code>{ date }</code>: an empty part of a day was clicked, or Enter on a focused day.'],
        ['navigate', '<code>{ view, date, from, to }</code>: the range in view changed.'],
        ['view, filter', '<code>{ view }</code> / <code>{ kinds }</code> when the view or the kind filter changes.'],
      ] },
      { title: 'Handle', rows: [
        ['setItems(list), getItems()', 'Replace or read the items.'],
        ['setView(v), goTo(day), today(), setFilter(kinds)', 'Move around and filter.'],
        ['conflicts()', 'Double-booked shift pairs in the visible kinds: <code>[{ a, b }]</code> shift ids, compared across groups.'],
        ['focus(), dispose()', 'Focus the calendar; remove it.'],
      ] },
    ],
  }),
};
