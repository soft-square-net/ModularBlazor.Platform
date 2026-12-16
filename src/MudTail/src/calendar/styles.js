// MudTail Calendar: tokens and styles. The plugin injects the CSS inside @layer components. Colours are the theme's
// palette, so the calendar follows light and dark mode with the page; logical properties keep RTL working unchanged.

export const CALENDAR_TOKENS = {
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

export const CALENDAR_CSS = `
.mud-calendar { display: flex; flex-direction: column; gap: .75rem; inline-size: 100%; max-inline-size: 22rem; padding: .75rem; background: var(--mud-calendar-surface); color: var(--mud-calendar-text); border: 1px solid var(--mud-calendar-border); border-radius: var(--mud-calendar-radius); font-size: .875rem; }
.mud-calendar__bar { display: flex; align-items: center; gap: .5rem; }
.mud-calendar__title { flex: 1; font-weight: 600; text-align: center; }
.mud-calendar__nav, .mud-calendar__today { display: inline-flex; align-items: center; justify-content: center; min-block-size: 2rem; min-inline-size: 2rem; border: 1px solid transparent; border-radius: 6px; background: transparent; color: inherit; cursor: pointer; }
.mud-calendar__today { padding-inline: .6rem; border-color: var(--mud-calendar-border); }
.mud-calendar__nav:hover, .mud-calendar__today:hover { background: var(--mud-calendar-hover); }
.mud-calendar__icon { inline-size: 1rem; block-size: 1rem; }
.mud-calendar__grid { inline-size: 100%; border-collapse: separate; border-spacing: 2px; table-layout: fixed; }
.mud-calendar__grid th { padding-block: .25rem; color: var(--mud-calendar-muted); font-size: .75rem; font-weight: 500; text-align: center; }
.mud-calendar__cell { position: relative; padding: 0; text-align: center; cursor: pointer; border-radius: 6px; }
.mud-calendar__cell:hover { background: var(--mud-calendar-hover); }
.mud-calendar__cell:focus-visible { outline: 2px solid var(--mud-calendar-accent); outline-offset: -2px; }
.mud-calendar__day { display: flex; align-items: center; justify-content: center; block-size: 2.25rem; font-variant-numeric: tabular-nums; }
.mud-calendar__cell.is-outside { color: var(--mud-calendar-muted); opacity: .6; }
.mud-calendar__cell.is-today .mud-calendar__day { box-shadow: inset 0 0 0 1px var(--mud-calendar-accent); border-radius: 999px; font-weight: 600; }
.mud-calendar__cell.is-in-range { background: var(--mud-calendar-range); border-radius: 0; }
.mud-calendar__cell.is-range-start { border-start-start-radius: 6px; border-end-start-radius: 6px; }
.mud-calendar__cell.is-range-end { border-start-end-radius: 6px; border-end-end-radius: 6px; }
.mud-calendar__cell.is-selected { background: var(--mud-calendar-accent); color: var(--mud-calendar-accent-text); }
.mud-calendar__cell.is-selected .mud-calendar__day { box-shadow: none; }
.mud-calendar__status { min-block-size: 1.25rem; margin: 0; color: var(--mud-calendar-muted); font-size: .8125rem; }
`;
