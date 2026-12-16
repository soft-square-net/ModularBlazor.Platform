// MudTail Task Calendar: what the plugin registers, without its stylesheet. Built against the plugin context, so it
// works bundled or through loadPlugin.

import { createTaskCalendar } from './task-calendar.js';
import * as rules from './model.js';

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
