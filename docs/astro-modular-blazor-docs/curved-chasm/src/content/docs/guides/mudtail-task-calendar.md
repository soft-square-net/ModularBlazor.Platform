---
title: Task calendar
description: "MudTail's task-calendar plugin: month and week views for tasks and shifts, with filters and double-booking checks."
sidebar:
  order: 23
---

The `task-calendar` plugin (`src/MudTail/src/task-calendar/`) is a planning calendar for tasks and shifts. It is
separate from the date-picking [Calendar](/guides/mudtail-calendar/). Your code owns the data: the plugin shows the
items you give it and raises events.

:::note
The plugin is used from its source. It has no built file or package export yet, `UI.MudTail` does not ship it, there
is no Razor component, and the [Bootstrapper](/guides/mudtail-bootstrapper/) cannot include it. It is not connected to
the [Shifts module](/modules/shifts/).
:::

## Use it

```js
import { use, createComponent } from 'mudtail';
import taskCalendar from './task-calendar/plugin.js';   // src/MudTail/src/task-calendar/plugin.js; adjust the path

use(taskCalendar);
const cal = createComponent('task-calendar', host, {
  view: 'week',
  items: [
    { id: 't1', kind: 'task', title: 'Stock count', start: '2026-12-20T09:00', end: '2026-12-20T11:30', assignee: 'Sara' },
    { id: 'night', kind: 'shift', title: 'Night', shifts: [
      { id: 'n1', start: '2026-12-20T22:00', end: '2026-12-21T06:00', assignee: 'Omar',
        units: [{ id: 'gate', title: 'Main gate', assignee: 'Omar' }] },
    ] },
  ],
}, {
  select: (e) => openItem(e.item, e.shift),     // openItem, newItem and load are your own functions
  dayclick: (e) => newItem(e.date),
  navigate: (e) => load(e.from, e.to),          // then cal.setItems(list)
});
```

## Items

Times are local strings: `YYYY-MM-DD` (all day) or `YYYY-MM-DDTHH:MM`. An item without a valid start is dropped.

- A **task** is `{ id, title, kind: 'task', start, end, assignee, tone, notes }`. A timed task without an end lasts an
  hour.
- A **shift group** (`kind: 'shift'`) holds one period of a day, such as Morning or Night, in `shifts`. Each shift is
  timed, has its own `assignee` (else the group's) and may have `units`, such as a till or a gate. A shift item
  without `shifts` is a group of one.
- A shift may run past midnight; it shows on both days.
- `tone` adds the class `tone-<value>`. The plugin ships no styles for it.

## Views

- **Month:** six weeks, each day listing its items.
- **Week:** a 24-hour grid with overlapping items side by side, and all-day tasks in a strip on top.

The toolbar has Previous, Today, Next, a Month/Week switch and **Tasks** and **Shifts** filters. A summary line gives
the shifts and shift hours in view. In English it also counts **double bookings**: pairs of overlapping shifts with the
same `assignee`. The Arabic summary does not show that count yet. Tasks never count.

## Options, events and methods

| Option | Meaning |
| --- | --- |
| `items` | The tasks and shift groups |
| `view` | `'month'` (default) or `'week'` |
| `date` | The day to show; default today |
| `kinds` | Which kinds show; default `['task', 'shift']` |
| `firstDay`, `locale`, `dir`, `today` | As in the [Calendar](/guides/mudtail-calendar/) |

| Event | Payload |
| --- | --- |
| `select` | `item`, and `shift` when one shift was chosen |
| `unit` | `item`, `shift`, `unit` |
| `dayclick` | `date` |
| `navigate` | `view`, `date`, `from`, `to` |
| `view` | `view` |
| `filter` | `kinds` |

**Methods:** `setItems`, `getItems`, `setView`, `goTo(day)`, `today`, `setFilter`, `conflicts()` (the clashing pairs of
shift ids among the kinds shown, over all items), `focus`, `dispose`.

Arrow keys move between days (left and right swap in right-to-left), and Enter or Space raises `dayclick`. Labels are
English and Arabic and follow the MudTail language; colours follow the theme, dark mode included.

## Limits

No drag and drop and no editing inside the calendar. The demo page is **Components ▸ Plugins ▸ Task calendar**
(`npm run dev` in `src/MudTail`).
