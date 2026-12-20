// MudTail Task Calendar: the plugin with its styles inside, for pages that load it as one file. It adds
//   component   task-calendar   a planning calendar for tasks and shifts: month and week views, filters, shift conflicts
//   API         getPlugin('task-calendar'): create, normalizeItems, layoutDay, shiftConflicts, shiftMinutes …
//
//   import { use } from 'mudtail';  import taskCalendar from './task-calendar/plugin.js';  use(taskCalendar);

import css from '../styles/packs/task-calendar.scss?inline';
import { taskCalendar, TASK_CALENDAR_VERSION } from './plugin-core.js';

export { TASK_CALENDAR_VERSION };

export default { ...taskCalendar, styles: css };
