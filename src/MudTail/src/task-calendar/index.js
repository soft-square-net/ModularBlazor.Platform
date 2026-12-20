// The package entry 'mudtail/task-calendar' (dist/mudtail.task-calendar.js): the plugin (the default export) and the rules, for servers and tools.

export { default } from './plugin.js';
export { TASK_CALENDAR_VERSION } from './plugin-core.js';
export {
  KINDS, normalizeItem, normalizeItems, normalizeUnits, coversDay, segmentOnDay, itemsOnDay, itemsByDay, layoutDay, shiftMinutes,
  shiftConflicts, inDays, formatMinutes, monthWeeks, weekDays,
} from './model.js';
