// MudTail Calendar: what the plugin registers, without its stylesheet, so a page that links the stylesheet itself (or
// the tests) can import it. Built against the plugin context, so it works bundled or through loadPlugin.

import { createCalendar } from './calendar.js';
import { EMPTY_SELECTION, applySelection, monthGrid, moveFocus, selectionFromValue, rangeDays, inSelection } from './model.js';

export const CALENDAR_VERSION = '1.0.0';

/** The calendar component: createComponent('calendar', host, options, onEvent) or Blazor create(). */
export function calendarComponent(host, options, emit, ctx) {
  return createCalendar(host, options ?? {}, emit, depsFor(ctx));
}

export function depsFor(ctx) {
  const m = ctx?.mudtail ?? {};
  return { t: ctx?.t ?? m.t };
}

/** getPlugin('calendar'): the component's factory and the pure rules (no DOM), for servers and tests. */
export function calendarApi(ctx) {
  return {
    version: CALENDAR_VERSION,
    create: (host, options = {}, onEvent = null) => ctx.handle(createCalendar(host, options ?? {}, ctx.emitter(onEvent), depsFor(ctx))),
    selectionFromValue,
    applySelection,
    inSelection,
    rangeDays,
    monthGrid,
    moveFocus,
    emptySelection: EMPTY_SELECTION,
  };
}
