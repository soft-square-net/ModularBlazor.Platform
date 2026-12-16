// MudTail Task Calendar: tokens and styles, injected by the plugin inside @layer components. Colours come from the
// theme palette (light and dark follow the page); logical properties keep right-to-left layouts correct.

export const TASK_CALENDAR_TOKENS = {
  'tcal-surface': 'var(--mud-palette-surface)',
  'tcal-text': 'var(--mud-palette-text-primary)',
  'tcal-muted': 'var(--mud-palette-text-secondary)',
  'tcal-border': 'var(--mud-palette-lines-default)',
  'tcal-task': 'var(--mud-palette-primary)',
  'tcal-shift': 'var(--mud-palette-success)',
  'tcal-today': 'var(--mud-palette-primary)',
  'tcal-radius': { light: 'var(--mud-default-borderradius, 8px)', dark: 'var(--mud-default-borderradius, 8px)', tailwind: 'radius' },
};

export const TASK_CALENDAR_CSS = `
.mud-tcal { display: flex; flex-direction: column; gap: .75rem; inline-size: 100%; padding: 1rem; background: var(--mud-tcal-surface); color: var(--mud-tcal-text); border: 1px solid var(--mud-tcal-border); border-radius: var(--mud-tcal-radius); font-size: .875rem; }
.mud-tcal__bar { display: flex; flex-wrap: wrap; align-items: center; gap: .5rem; }
.mud-tcal__title { margin: 0 auto; font-size: 1.25rem; font-weight: 600; }
.mud-tcal__nav, .mud-tcal__today, .mud-tcal__seg button { display: inline-flex; align-items: center; gap: .35rem; min-block-size: 2.25rem; padding-inline: .7rem; border: 1px solid var(--mud-tcal-border); border-radius: 6px; background: transparent; color: inherit; cursor: pointer; }
.mud-tcal__nav { min-inline-size: 2.25rem; justify-content: center; padding-inline: 0; }
.mud-tcal__nav:hover, .mud-tcal__today:hover, .mud-tcal__seg button:hover { background: color-mix(in oklab, var(--mud-tcal-text) 8%, transparent); }
.mud-tcal__seg { display: inline-flex; gap: 0; }
.mud-tcal__seg button[aria-pressed="true"] { background: color-mix(in oklab, var(--mud-tcal-task) 18%, transparent); border-color: var(--mud-tcal-task); }
.mud-tcal__seg button + button { margin-inline-start: -1px; }
.mud-tcal__dot { display: inline-block; inline-size: .6rem; block-size: .6rem; border-radius: 999px; background: var(--mud-tcal-task); }
.mud-tcal__dot.is-shift { background: var(--mud-tcal-shift); }
.mud-tcal__icon { inline-size: 1rem; block-size: 1rem; }
.mud-tcal__summary { margin: 0; color: var(--mud-tcal-muted); font-size: .8125rem; }
.mud-tcal__month { display: grid; grid-template-rows: auto; gap: 1px; background: var(--mud-tcal-border); border: 1px solid var(--mud-tcal-border); border-radius: var(--mud-tcal-radius); overflow: hidden; }
.mud-tcal__heads, .mud-tcal__week { display: grid; grid-template-columns: repeat(7, minmax(0, 1fr)); gap: 1px; }
.mud-tcal__heads > div { padding: .4rem; background: var(--mud-tcal-surface); color: var(--mud-tcal-muted); font-weight: 600; text-align: center; font-size: .75rem; }
.mud-tcal__week { background: var(--mud-tcal-border); }
.mud-tcal__cell { display: flex; flex-direction: column; gap: .35rem; min-block-size: 8.5rem; padding: .4rem; background: var(--mud-tcal-surface); cursor: pointer; min-inline-size: 0; }
.mud-tcal__cell:hover { background: color-mix(in oklab, var(--mud-tcal-text) 4%, var(--mud-tcal-surface)); }
.mud-tcal__cell:focus-visible, .mud-tcal__col--time:focus-visible { outline: 2px solid var(--mud-tcal-task); outline-offset: -2px; }
.mud-tcal__cell.is-outside { opacity: .5; }
.mud-tcal__num { align-self: flex-start; min-inline-size: 1.75rem; padding: .1rem .35rem; border-radius: 999px; font-weight: 600; font-variant-numeric: tabular-nums; text-align: center; }
.mud-tcal__cell.is-today .mud-tcal__num { background: var(--mud-tcal-today); color: #fff; }
.mud-tcal__list { display: flex; flex-direction: column; gap: .2rem; min-block-size: 0; overflow: auto; }
.mud-tcal__item { display: flex; flex-direction: column; align-items: flex-start; gap: .05rem; inline-size: 100%; padding: .25rem .4rem; border: 0; border-inline-start: 3px solid var(--mud-tcal-task); border-radius: 4px; background: color-mix(in oklab, var(--mud-tcal-task) 16%, transparent); color: inherit; font: inherit; font-size: .75rem; text-align: start; cursor: pointer; }
.mud-tcal__item.is-shift { border-inline-start-color: var(--mud-tcal-shift); background: color-mix(in oklab, var(--mud-tcal-shift) 18%, transparent); }
.mud-tcal__item:focus-visible { outline: 2px solid var(--mud-tcal-task); outline-offset: 1px; }
.mud-tcal__time { color: var(--mud-tcal-muted); font-variant-numeric: tabular-nums; }
.mud-tcal__name { font-weight: 600; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; max-inline-size: 100%; }
.mud-tcal__who { color: var(--mud-tcal-muted); }
.mud-tcal__week-view { display: flex; flex-direction: column; border: 1px solid var(--mud-tcal-border); border-radius: var(--mud-tcal-radius); overflow: hidden; }
.mud-tcal__week-head, .mud-tcal__allday { display: grid; grid-template-columns: 4rem repeat(7, minmax(0, 1fr)); }
.mud-tcal__week-head { border-block-end: 1px solid var(--mud-tcal-border); }
.mud-tcal__colhead { display: flex; flex-direction: column; align-items: center; padding: .4rem 0; color: var(--mud-tcal-muted); font-size: .75rem; }
.mud-tcal__colhead strong { font-size: 1.1rem; color: var(--mud-tcal-text); }
.mud-tcal__colhead.is-today strong { color: var(--mud-tcal-today); }
.mud-tcal__allday { min-block-size: 2.25rem; border-block-end: 1px solid var(--mud-tcal-border); }
.mud-tcal__allday .mud-tcal__col { display: flex; flex-direction: column; gap: .2rem; padding: .2rem; border-inline-start: 1px solid var(--mud-tcal-border); }
.mud-tcal__gutter { padding: .3rem; color: var(--mud-tcal-muted); font-size: .7rem; }
.mud-tcal__timegrid { display: grid; grid-template-columns: 4rem repeat(7, minmax(0, 1fr)); max-block-size: 40rem; overflow: auto; }
.mud-tcal__hours { position: relative; }
.mud-tcal__hour { block-size: var(--mud-tcal-hour, 3.5rem); padding-inline: .3rem; color: var(--mud-tcal-muted); font-size: .7rem; font-variant-numeric: tabular-nums; }
.mud-tcal__col--time { position: relative; block-size: calc(24 * var(--mud-tcal-hour, 3.5rem)); border-inline-start: 1px solid var(--mud-tcal-border); cursor: pointer; }
.mud-tcal__hline { block-size: var(--mud-tcal-hour, 3.5rem); border-block-end: 1px solid color-mix(in oklab, var(--mud-tcal-border) 60%, transparent); pointer-events: none; }
.mud-tcal__block { position: absolute; display: flex; flex-direction: column; overflow: hidden; padding: .2rem .35rem; border: 0; border-inline-start: 3px solid var(--mud-tcal-task); border-radius: 4px; background: color-mix(in oklab, var(--mud-tcal-task) 22%, var(--mud-tcal-surface)); color: inherit; font: inherit; font-size: .72rem; text-align: start; cursor: pointer; z-index: 1; }
.mud-tcal__block.is-shift { border-inline-start-color: var(--mud-tcal-shift); background: color-mix(in oklab, var(--mud-tcal-shift) 22%, var(--mud-tcal-surface)); }
.mud-tcal__block:focus-visible { outline: 2px solid var(--mud-tcal-task); }
.mud-tcal__block .mud-tcal__who { display: none; }
.mud-tcal__today-mark { font-weight: 600; }
.mud-tcal__item--group { display: flex; flex-direction: column; gap: .3rem; cursor: default; }
.mud-tcal__head { display: flex; flex-direction: column; align-items: flex-start; gap: .05rem; inline-size: 100%; padding: 0; border: 0; background: none; color: inherit; font: inherit; font-size: .75rem; text-align: start; cursor: pointer; }
.mud-tcal__head:focus-visible { outline: 2px solid var(--mud-tcal-task); outline-offset: 2px; border-radius: 2px; }
.mud-tcal__units { display: flex; flex-wrap: wrap; gap: .2rem; margin: 0; padding: 0; list-style: none; }
.mud-tcal__unit { display: inline-flex; flex-direction: column; align-items: flex-start; max-inline-size: 100%; padding: .1rem .35rem; border: 1px solid var(--mud-tcal-border); border-radius: 4px; background: var(--mud-tcal-surface); color: inherit; font: inherit; font-size: .7rem; text-align: start; cursor: pointer; }
.mud-tcal__unit:hover { border-color: var(--mud-tcal-shift); }
.mud-tcal__unit:focus-visible { outline: 2px solid var(--mud-tcal-task); outline-offset: 1px; }
.mud-tcal__unit-name { font-weight: 600; }
.mud-tcal__item--group { display: flex; flex-direction: column; gap: .3rem; cursor: default; }
.mud-tcal__head { display: flex; flex-direction: column; align-items: flex-start; gap: .05rem; inline-size: 100%; padding: 0; border: 0; background: none; color: inherit; font: inherit; font-size: .75rem; text-align: start; cursor: pointer; }
.mud-tcal__head:focus-visible { outline: 2px solid var(--mud-tcal-task); outline-offset: 2px; border-radius: 2px; }
.mud-tcal__units { display: flex; flex-wrap: wrap; gap: .2rem; margin: 0; padding: 0; list-style: none; }
.mud-tcal__unit { display: inline-flex; flex-direction: column; align-items: flex-start; max-inline-size: 100%; padding: .1rem .35rem; border: 1px solid var(--mud-tcal-border); border-radius: 4px; background: var(--mud-tcal-surface); color: inherit; font: inherit; font-size: .7rem; text-align: start; cursor: pointer; }
.mud-tcal__unit:hover { border-color: var(--mud-tcal-shift); }
.mud-tcal__unit:focus-visible { outline: 2px solid var(--mud-tcal-task); outline-offset: 1px; }
.mud-tcal__unit-name { font-weight: 600; }
`;
