// MudTail Calendar: what the plugin registers, without its stylesheet (plugin.js adds it), so a page that links the stylesheet itself (or
// the tests) can import it. Built against the plugin context, so it works bundled or through loadPlugin.

import { createCalendar } from './calendar.js';
import { EMPTY_SELECTION, applySelection, monthGrid, moveFocus, selectionFromValue, rangeDays, inSelection } from './model.js';
import { CALENDAR_AR } from './messages.js';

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

const CALENDAR_TOKENS = {
  'calendar-surface': 'var(--mud-palette-surface)',
  'calendar-text': 'var(--mud-palette-text-primary)',
  'calendar-muted': 'var(--mud-palette-text-secondary)',
  'calendar-border': 'var(--mud-palette-lines-default)',
  'calendar-accent': 'var(--mud-palette-primary)',
  'calendar-accent-text': 'var(--mud-palette-primary-text, #fff)',
  'calendar-range': 'color-mix(in oklab, var(--mud-palette-primary) 16%, transparent)',
  'calendar-hover': 'color-mix(in oklab, var(--mud-palette-text-primary) 8%, transparent)',
  'calendar-radius': { light: 'var(--mud-default-borderradius, 8px)', dark: 'var(--mud-default-borderradius, 8px)', tailwind: 'radius' },
};

/** The plugin definition without its styles: for a page that links the stylesheet itself (the full or Lite sheet). */
export const calendar = {
  name: 'calendar',
  version: CALENDAR_VERSION,
  description: 'Month calendar for a single date or a date range: previous and next month, today, arrow keys, Home/End and PageUp/PageDown, light and dark theme.',
  requires: { mudtail: '^0.1.0' },
  tokens: CALENDAR_TOKENS,
  messages: { ar: CALENDAR_AR },
  components: { calendar: calendarComponent },
  setup: (ctx) => calendarApi(ctx),
};
