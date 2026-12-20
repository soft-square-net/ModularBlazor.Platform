// MudTail Task Calendar: what the plugin registers, without its stylesheet (plugin.js adds it). Built against the plugin context, so it
// works bundled or through loadPlugin.

import { createTaskCalendar } from './task-calendar.js';
import * as rules from './model.js';
import { TASK_CALENDAR_AR } from './messages.js';

export const TASK_CALENDAR_VERSION = '1.0.0';

export function depsFor(ctx) {
  const m = ctx?.mudtail ?? {};
  return { t: ctx?.t ?? m.t };
}

/** The component: createComponent('task-calendar', host, options, onEvent) or Blazor create(). */
export function taskCalendarComponent(host, options, emit, ctx) {
  return createTaskCalendar(host, options ?? {}, emit, depsFor(ctx));
}

/** getPlugin('task-calendar'): the component's factory and the rules without a DOM. */
export function taskCalendarApi(ctx) {
  return {
    version: TASK_CALENDAR_VERSION,
    create: (host, options = {}, onEvent = null) => ctx.handle(createTaskCalendar(host, options ?? {}, ctx.emitter(onEvent), depsFor(ctx))),
    normalizeItems: rules.normalizeItems,
    layoutDay: rules.layoutDay,
    shiftConflicts: rules.shiftConflicts,
    shiftMinutes: rules.shiftMinutes,
    itemsByDay: rules.itemsByDay,
  };
}

const TASK_CALENDAR_TOKENS = {
  'tcal-surface': 'var(--mud-palette-surface)',
  'tcal-text': 'var(--mud-palette-text-primary)',
  'tcal-muted': 'var(--mud-palette-text-secondary)',
  'tcal-border': 'var(--mud-palette-lines-default)',
  'tcal-task': 'var(--mud-palette-primary)',
  'tcal-shift': 'var(--mud-palette-success)',
  'tcal-today': 'var(--mud-palette-primary)',
  'tcal-radius': { light: 'var(--mud-default-borderradius, 8px)', dark: 'var(--mud-default-borderradius, 8px)', tailwind: 'radius' },
};

/** The plugin definition without its styles: for a page that links the stylesheet itself (the full or Lite sheet). */
export const taskCalendar = {
  name: 'task-calendar',
  version: TASK_CALENDAR_VERSION,
  description: 'Planning calendar for tasks and shifts: a month view and a week view with a time grid, overlapping items side by side, filters and double-booking checks.',
  requires: { mudtail: '^0.1.0' },
  tokens: TASK_CALENDAR_TOKENS,
  messages: { ar: TASK_CALENDAR_AR },
  components: { 'task-calendar': taskCalendarComponent },
  setup: (ctx) => taskCalendarApi(ctx),
};
