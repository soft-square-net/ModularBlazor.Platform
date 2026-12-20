---
title: Task calendar
description: "MudTail's task-calendar plugin: month and week views for tasks and shifts, with filters and double-booking checks."
sidebar:
  order: 23
---

The `task-calendar` plugin (`src/MudTail/src/task-calendar/`) is a planning calendar for tasks and shifts. It is
separate from the date-picking [Calendar](/guides/mudtail-calendar/). Your code owns the data: the plugin shows the
items you give it and raises events.

## Blazor

`UI.MudTail` ships the plugin and loads it with the first calendar. The component is in
`soft.square.net.ModularBlazor.Abstractions.MudTail`.

```razor
<MudTailTaskCalendar Items="_items" View="TaskCalendarView.Week"
                     OnSelect="Open" OnDayClick="AddOn" OnNavigate="LoadAsync" />

@code {
    private IReadOnlyList<CalendarItem> _items =
    [
        new CalendarTask { Id = "t1", Title = "Stock count", Start = new(2026, 12, 20, 9, 0, 0), Assignee = "Sara" },
        new CalendarShiftGroup
        {
            Id = "night", Title = "Night",
            Shifts = [new() { Id = "n1", Start = new(2026, 12, 20, 22, 0, 0), End = new(2026, 12, 21, 6, 0, 0),
                              Assignee = "Omar", Units = [new("gate", "Main gate", "Omar")] }],
        },
    ];

    private void Open(TaskCalendarSelection s) { /* s.Item, s.Shift: your own objects */ }
    private void AddOn(DateOnly day) { }
    private async Task LoadAsync(TaskCalendarRange range) => _items = await Plan.LoadAsync(range.From, range.To); // your service
}
```

| Parameter | Meaning |
| --- | --- |
| `Items` | `CalendarTask` and `CalendarShiftGroup` objects, with unique `Id`s |
| `View`, `ViewChanged` | `TaskCalendarView.Month` (default) or `Week` |
| `Date` | The day to show; changing it moves the calendar there |
| `ShowTasks`, `ShowShifts` (and `…Changed`) | The filters |
| `FirstDay`, `Locale`, `Dir`, `Today` | Read when the calendar is created |
| `OnSelect`, `OnUnitSelect` | A `TaskCalendarSelection` (`Item`, `Shift`, `Unit`) |
| `OnDayClick` | The `DateOnly` of the day |
| `OnNavigate` | A `TaskCalendarRange` (`View`, `Date`, `From`, `To`) |

`OnNavigate` is not raised when the calendar is first drawn, so load the first items yourself. It is not raised for a
month/week switch either (that raises `ViewChanged`). Times are local, with no time zone. **Methods:** `GoToAsync(day)`,
`TodayAsync`, `FocusAsync`.

## JavaScript

```js
import { use, createComponent } from 'mudtail';
import taskCalendar from 'mudtail/task-calendar';   // or loadPlugin('./mudtail.task-calendar.js')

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

With MudTail Lite, use `taskCalendar` from `mudtail/lite/task-calendar` and the stylesheet `mudtail/lite/plugins/task-calendar.css`. The
[Bootstrapper](/guides/mudtail-bootstrapper/) includes it as `task-calendar`.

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
the shifts and shift hours in view. It also counts **double bookings**: pairs of overlapping shifts with the
same `assignee`. Tasks never count.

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
