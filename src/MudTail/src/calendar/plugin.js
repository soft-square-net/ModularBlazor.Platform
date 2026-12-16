// MudTail Calendar: the plugin with its styles inside, for pages that load it as one file. It adds
//   component   calendar   a month view: a single date or a date range, keyboard navigation, light and dark theme
//   API         getPlugin('calendar'): create, selectionFromValue, applySelection, monthGrid, moveFocus …
//
//   import { use } from 'mudtail';  import calendar from './calendar/plugin.js';  use(calendar);
//   createComponent('calendar', host, { mode: 'range', value: { start: '2026-12-20', end: '2026-12-24' } }, onEvent);

import { CALENDAR_CSS, CALENDAR_TOKENS } from './styles.js';
import { CALENDAR_AR } from './messages.js';
import { CALENDAR_VERSION, calendarApi, calendarComponent } from './plugin-core.js';

export { CALENDAR_VERSION };

export default {
  name: 'calendar',
  version: CALENDAR_VERSION,
  description: 'Month calendar for a single date or a date range: previous and next month, today, arrow keys, Home/End and PageUp/PageDown, light and dark theme.',
  requires: { mudtail: '^0.1.0' },
  tokens: CALENDAR_TOKENS,
  styles: CALENDAR_CSS,
  messages: { ar: CALENDAR_AR },
  components: { calendar: calendarComponent },
  setup: (ctx) => calendarApi(ctx),
};
