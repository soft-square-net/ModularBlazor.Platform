// MudTail Calendar: the plugin with its styles inside, for pages that load it as one file. It adds
//   component   calendar   a month view: a single date or a date range, keyboard navigation, light and dark theme
//   API         getPlugin('calendar'): create, selectionFromValue, applySelection, monthGrid, moveFocus …
//
//   import { use } from 'mudtail';  import calendar from './calendar/plugin.js';  use(calendar);
//   createComponent('calendar', host, { mode: 'range', value: { start: '2026-12-20', end: '2026-12-24' } }, onEvent);

import css from '../styles/packs/calendar.scss?inline';
import { calendar, CALENDAR_VERSION } from './plugin-core.js';

export { CALENDAR_VERSION };

export default { ...calendar, styles: css };
