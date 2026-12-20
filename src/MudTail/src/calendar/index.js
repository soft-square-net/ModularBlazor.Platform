// The package entry 'mudtail/calendar' (dist/mudtail.calendar.js): the plugin (the default export) and the pure rules, for servers and tools.

export { default } from './plugin.js';
export { CALENDAR_VERSION } from './plugin-core.js';
export {
  toDate, toISO, toMonthISO, sameDay, addDays, addMonths, startOfMonth, startOfWeek, endOfWeek, monthGrid, moveFocus,
  applySelection, inSelection, rangeDays, selectionFromValue, orderRange, EMPTY_SELECTION,
} from './model.js';
