// MudTail Task Calendar: the plugin with its styles inside, for pages that load it as one file. It adds
//   component   task-calendar   a planning calendar for tasks and shifts: month and week views, filters, shift conflicts
//   API         getPlugin('task-calendar'): create, normalizeItems, layoutDay, shiftConflicts, shiftMinutes …
//
//   import { use } from 'mudtail';  import taskCalendar from './task-calendar/plugin.js';  use(taskCalendar);

import { TASK_CALENDAR_CSS, TASK_CALENDAR_TOKENS } from './styles.js';
import { TASK_CALENDAR_AR } from './messages.js';
import { TASK_CALENDAR_VERSION, taskCalendarApi, taskCalendarComponent } from './plugin-core.js';

export { TASK_CALENDAR_VERSION };

export default {
  name: 'task-calendar',
  version: TASK_CALENDAR_VERSION,
  description: 'Planning calendar for tasks and shifts: a month view and a week view with a time grid, overlapping items side by side, filters and double-booking checks.',
  requires: { mudtail: '^0.1.0' },
  tokens: TASK_CALENDAR_TOKENS,
  styles: TASK_CALENDAR_CSS,
  messages: { ar: TASK_CALENDAR_AR },
  components: { 'task-calendar': taskCalendarComponent },
  setup: (ctx) => taskCalendarApi(ctx),
};
