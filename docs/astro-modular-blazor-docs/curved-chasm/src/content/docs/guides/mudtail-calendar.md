---
title: Calendar
description: "MudTail's calendar plugin: a month view to pick a date or a date range, with keyboard use, light and dark theme and right-to-left."
sidebar:
  order: 22
---

The `calendar` plugin (`src/MudTail/src/calendar/`) is a month view for picking a single date or a date range. For a
planning board of tasks and shifts, see [Task calendar](/guides/mudtail-task-calendar/).

:::note
The plugin is used from its source. It has no built file or package export yet, `UI.MudTail` does not ship it, there
is no Razor component, and the [Bootstrapper](/guides/mudtail-bootstrapper/) cannot include it.
:::

## Use it

```js
import { use, createComponent } from 'mudtail';
import calendar from './calendar/plugin.js';   // src/MudTail/src/calendar/plugin.js; adjust the path

use(calendar);
const cal = createComponent('calendar', host,
  { mode: 'range', value: { start: '2026-12-20', end: '2026-12-24' } },
  {
    change: (e) => console.log(e.start, e.end, e.days),
    navigate: (e) => console.log(e.month),     // 'YYYY-MM'
  });
```

Dates are `YYYY-MM-DD` strings for local days, so no time zone shifts them.

| Option | Meaning |
| --- | --- |
| `mode` | `'single'` (default) or `'range'` |
| `value` | A date; for a range, `{ start, end }` (either may be missing) |
| `month` | The month shown first; the default is the selection, else today |
| `firstDay` | `0` (Sunday, default) to `6` (Saturday) |
| `locale` | Formats names and digits; default the page's `lang`, else `en` |
| `dir` | `ltr` or `rtl`; default the page's direction |
| `today` | A date to treat as today |

- **Events:** `change` (`mode`, `value`, `start`, `end`, `days`) and `navigate` (`month`).
- **Methods:** `getValue`, `getRange`, `setValue`, `goTo(day)`, `today`, `focus`, `dispose`.
- In a range, the first pick opens it and the second closes it, in either order. A pick after that starts a new one.
- The month always shows six weeks, so its height does not jump.
- `getPlugin('calendar')` also gives the rules without a DOM (`monthGrid`, `moveFocus`, `applySelection`, …).

The labels (English and Arabic) follow the MudTail language; `locale` only formats names and digits. Colours come from
the `--mud-palette-*` tokens, so dark mode follows the page.

## Keys

The grid is one tab stop.

| Key | Action |
| --- | --- |
| Left, Right | One day (swapped in right-to-left) |
| Up, Down | One week |
| Home, End | First or last day of the week |
| Page Up, Page Down | One month; with Shift, one year |
| Enter, Space | Pick the day |

## Limits

No minimum, maximum or disabled dates yet. The demo page is **Components ▸ Plugins ▸ Calendar** (`npm run dev` in
`src/MudTail`).
