// MudTail XR: tokens and styles (injected by the plugin inside @layer components). The 3D view is dark in both themes;
// the Designer's panels follow the theme. Logical properties throughout, so RTL needs no extra rules.

export const XR_TOKENS = {
  'xr-bg': '#101820',
  'xr-chrome': 'color-mix(in oklab, #000 62%, transparent)',
  'xr-accent': 'var(--mud-palette-primary, #594ae2)',
  'xr-radius': { light: 'var(--mud-default-borderradius, 8px)', dark: 'var(--mud-default-borderradius, 8px)', tailwind: 'radius' },
};

export const XR_PLAYER_CSS = `
.mud-xr { position: relative; display: flex; flex-direction: column; inline-size: 100%; min-block-size: 0; outline: none; font-size: 14px; line-height: 1.35; }
.mud-xr:focus-visible { box-shadow: 0 0 0 3px var(--mud-xr-accent); }
.mud-xr [hidden] { display: none !important; }
.mud-xr--player { aspect-ratio: 16 / 9; min-block-size: 320px; background: var(--mud-xr-bg); color: #fff; border-radius: var(--mud-xr-radius); overflow: hidden; }
.mud-xr--player:fullscreen { aspect-ratio: auto; border-radius: 0; }
.mud-xr__stage { position: relative; flex: 1; min-block-size: 0; overflow: hidden; background: var(--mud-xr-bg); outline: none; }
.mud-xr--player > .mud-xr__stage { position: absolute; inset: 0; }
.mud-xr__canvas { position: absolute; inset: 0; inline-size: 100%; block-size: 100%; display: block; touch-action: none; }
.mud-xr__overlay { position: absolute; inset: 0; display: flex; flex-direction: column; justify-content: space-between; pointer-events: none; z-index: 2; color: #fff; }
.mud-xr__overlay > * { pointer-events: auto; }
.mud-xr__overlay.is-bare > .mud-xr__top, .mud-xr__overlay.is-bare > .mud-xr__bar { display: none; }
.mud-xr__top, .mud-xr__bar { display: flex; flex-wrap: wrap; align-items: center; gap: .35rem; padding: .4rem .5rem; }
.mud-xr__top { background: linear-gradient(var(--mud-xr-chrome), transparent); }
.mud-xr__bar { background: linear-gradient(transparent, var(--mud-xr-chrome)); }
.mud-xr__title { padding-inline: .25rem; text-shadow: 0 1px 3px rgba(0,0,0,.6); }
.mud-xr__spacer { flex: 1; }
.mud-xr__group { display: inline-flex; gap: .15rem; }
.mud-xr__sr { position: absolute; inline-size: 1px; block-size: 1px; overflow: hidden; clip-path: inset(50%); white-space: nowrap; }
.mud-xr__btn { display: inline-flex; align-items: center; justify-content: center; gap: .35rem; min-inline-size: 36px; min-block-size: 36px; padding: .25rem .6rem; border: 1px solid transparent; border-radius: 6px; background: transparent; color: inherit; font: inherit; cursor: pointer; }
.mud-xr__btn:hover { background: color-mix(in oklab, currentColor 14%, transparent); }
.mud-xr__btn[aria-pressed="true"] { background: var(--mud-xr-accent); color: #fff; }
.mud-xr__btn:disabled { opacity: .4; cursor: default; }
.mud-xr__btn:focus-visible, .mud-xr__select:focus-visible, .mud-xr__input:focus-visible { outline: 2px solid var(--mud-xr-accent); outline-offset: 1px; }
.mud-xr__btn[data-act="vr"], .mud-xr__btn[data-act="ar"], .mud-xr__btn[data-act="exit"] { background: var(--mud-xr-accent); color: #fff; }
.mud-xr__select, .mud-xr__input { min-block-size: 32px; max-inline-size: 100%; padding: .2rem .45rem; border: 1px solid color-mix(in oklab, currentColor 28%, transparent); border-radius: 6px; background: transparent; color: inherit; font: inherit; }
.mud-xr__select option { color: #111; background: #fff; }
.mud-xr__message { align-self: center; max-inline-size: 90%; margin-block: auto; padding: .4rem .8rem; border-radius: 6px; background: var(--mud-xr-chrome); text-align: center; }
.mud-xr__message:empty { visibility: hidden; }
.mud-xr__message[data-kind="quiet"] { margin-block-end: .25rem; font-size: 12px; animation: mud-xr-out .4s ease 3s forwards; }
.mud-xr__message[data-kind="error"] { background: var(--mud-palette-error, #f44336); }
.mud-xr__card { position: absolute; inset-block: 3.25rem; inset-inline-end: .75rem; inline-size: min(360px, calc(100% - 1.5rem)); display: flex; flex-direction: column; background: var(--mud-palette-surface, #fff); color: var(--mud-palette-text-primary, #222); border-radius: var(--mud-xr-radius); box-shadow: 0 8px 30px rgba(0,0,0,.4); overflow: hidden; z-index: 4; }
.mud-xr__card-head { display: flex; align-items: center; justify-content: space-between; gap: .5rem; padding: .25rem .35rem .25rem .9rem; border-block-end: 1px solid var(--mud-palette-lines-default, #e0e0e0); }
.mud-xr__card-body { padding: .75rem 1rem; overflow: auto; text-align: start; }
.mud-xr__card-body img { max-inline-size: 100%; block-size: auto; }
.mud-xr__card-body h1, .mud-xr__card-body h2, .mud-xr__card-body h3 { font-weight: 600; font-size: 1.15em; margin-block: .2em .4em; }
.mud-xr__card-body p, .mud-xr__card-body ul { margin-block: .4em; }
.mud-xr__card-body ul { list-style: disc; padding-inline-start: 1.25rem; }
.mud-xr__card-body a { color: var(--mud-xr-accent); text-decoration: underline; }
.mud-xr__fade { position: absolute; inset: 0; background: #000; z-index: 1; pointer-events: none; animation: mud-xr-in .5s ease both; }
.mud-xr__stick { position: absolute; inset-inline-start: 1rem; inset-block-end: 3.75rem; inline-size: 96px; block-size: 96px; border-radius: 999px; background: rgba(255,255,255,.14); border: 1px solid rgba(255,255,255,.35); touch-action: none; display: none; place-items: center; z-index: 3; }
.mud-xr__stick > span { inline-size: 42px; block-size: 42px; border-radius: 999px; background: rgba(255,255,255,.75); pointer-events: none; }
@media (pointer: coarse) { .mud-xr__stick:not([hidden]) { display: grid; } .mud-xr__btn { min-inline-size: 44px; min-block-size: 44px; } }
@keyframes mud-xr-out { to { opacity: 0; visibility: hidden; } }
@keyframes mud-xr-in { from { opacity: 1; } to { opacity: 0; } }
@media (prefers-reduced-motion: reduce) { .mud-xr__fade { animation-duration: .01s; } }
`;

export const XR_CSS = `${XR_PLAYER_CSS}
.mud-xrd { container-type: inline-size; block-size: 100%; min-block-size: 520px; background: var(--mud-palette-surface, #fff); color: var(--mud-palette-text-primary, #222); }
.mud-xrd__toolbar { display: flex; flex-wrap: wrap; align-items: center; gap: .25rem; padding: .35rem .5rem; border-block-end: 1px solid var(--mud-palette-lines-default, #e0e0e0); }
.mud-xrd__toolbar .mud-xr__btn[data-act="export"] { border-color: var(--mud-xr-accent); }
.mud-xrd__sep { inline-size: 1px; align-self: stretch; margin: .3rem .25rem; background: var(--mud-palette-lines-default, #e0e0e0); }
.mud-xrd__snap { display: inline-flex; align-items: center; gap: .3rem; padding-inline: .3rem; }
.mud-xrd__main { flex: 1; min-block-size: 0; display: grid; grid-template-columns: minmax(150px, 210px) minmax(0, 1fr) minmax(230px, 290px); }
.mud-xrd__side { min-block-size: 0; overflow: auto; border-inline-end: 1px solid var(--mud-palette-lines-default, #e0e0e0); }
.mud-xrd__side[data-panel="inspector"] { border-inline-end: 0; border-inline-start: 1px solid var(--mud-palette-lines-default, #e0e0e0); }
.mud-xrd__view { position: relative; display: flex; flex-direction: column; min-block-size: 0; min-inline-size: 0; }
.mud-xrd__preview-note { position: absolute; inset-block-start: .5rem; inset-inline-start: .5rem; padding: .25rem .6rem; border-radius: 6px; background: var(--mud-xr-chrome); color: #fff; pointer-events: none; font-size: 12px; }
.mud-xrd.is-preview .mud-xrd__side { opacity: .5; pointer-events: none; }
.mud-xrd__head { display: flex; align-items: center; justify-content: space-between; padding: .25rem .5rem; }
.mud-xrd__head h3, .mud-xrd__section h3 { margin: 0; font-size: 11px; font-weight: 700; text-transform: uppercase; letter-spacing: .06em; opacity: .65; }
.mud-xrd__list { list-style: none; margin: 0 0 .5rem; padding: 0; }
.mud-xrd__item { display: flex; align-items: center; gap: .4rem; inline-size: 100%; min-block-size: 30px; padding: .2rem .5rem; border: 0; background: transparent; color: inherit; font: inherit; text-align: start; cursor: pointer; }
.mud-xrd__item > svg { flex: none; inline-size: 15px; block-size: 15px; opacity: .7; }
.mud-xrd__item > span { flex: 1; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.mud-xrd__item > small { opacity: .6; }
.mud-xrd__item:hover { background: color-mix(in oklab, currentColor 8%, transparent); }
.mud-xrd__item[aria-current="true"] { background: color-mix(in oklab, var(--mud-xr-accent) 18%, transparent); font-weight: 600; }
.mud-xrd__hint { margin: .25rem 0; padding-inline: .5rem; font-size: 12px; opacity: .7; }
.mud-xrd__section { padding: .6rem .6rem .4rem; border-block-end: 1px solid var(--mud-palette-lines-default, #e0e0e0); }
.mud-xrd__section h3 { margin-block-end: .4rem; }
.mud-xrd__section .mud-xrd__hint { padding: 0; }
.mud-xrd__row { display: grid; grid-template-columns: minmax(80px, 36%) minmax(0, 1fr); align-items: center; gap: .4rem; margin-block-end: .35rem; }
.mud-xrd__row > span { font-size: 12px; opacity: .8; }
.mud-xrd__row > input[type="checkbox"] { justify-self: start; }
.mud-xrd__row > input[type="color"] { inline-size: 100%; block-size: 30px; padding: 0; border: 0; background: transparent; }
.mud-xrd__row > .mud-xr__input, .mud-xrd__row > .mud-xr__select, .mud-xrd__row > input[type="range"] { inline-size: 100%; min-inline-size: 0; }
.mud-xrd__row > textarea.mud-xr__input { resize: vertical; font-family: ui-monospace, Consolas, monospace; font-size: 12px; }
.mud-xrd__vec { margin: 0 0 .35rem; padding: 0; border: 0; display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: .3rem; direction: ltr; }
.mud-xrd__vec legend { font-size: 12px; opacity: .8; padding: 0; }
.mud-xrd__vec label { display: flex; align-items: center; gap: .2rem; min-inline-size: 0; }
.mud-xrd__vec label > span { font-size: 11px; opacity: .6; }
.mud-xrd__vec input { inline-size: 100%; min-inline-size: 0; }
.mud-xrd__actions { display: flex; flex-wrap: wrap; gap: .25rem; padding-block: .25rem; }
.mud-xrd__section .mud-xr__btn, .mud-xrd__side > .mud-xrd__actions .mud-xr__btn { border-color: var(--mud-palette-lines-default, #ccc); min-block-size: 30px; font-size: 12px; }
.mud-xrd__side > .mud-xrd__actions { padding: .6rem; }
.mud-xrd__status { display: flex; align-items: flex-start; gap: 1rem; padding: .25rem .6rem; border-block-start: 1px solid var(--mud-palette-lines-default, #e0e0e0); font-size: 12px; min-block-size: 26px; }
.mud-xrd__status [data-status] { flex: 1; }
.mud-xrd__status [data-status][data-kind="error"] { color: var(--mud-palette-error, #f44336); }
.mud-xrd__status details summary { cursor: pointer; }
.mud-xrd__status details ul { max-block-size: 120px; overflow: auto; margin: .25rem 0; padding: 0; list-style: none; }
.mud-xrd__status details button { border: 0; background: transparent; color: inherit; font: inherit; text-align: start; cursor: pointer; text-decoration: underline; }
.mud-xrd__status li[data-level="error"] button { color: var(--mud-palette-error, #f44336); }
@container (max-width: 760px) {
  .mud-xrd__main { grid-template-columns: minmax(0, 1fr) minmax(0, 1fr); grid-template-rows: minmax(260px, 55%) minmax(0, 1fr); }
  .mud-xrd__view { grid-column: 1 / -1; grid-row: 1; }
  .mud-xrd__side { grid-row: 2; border-block-start: 1px solid var(--mud-palette-lines-default, #e0e0e0); }
  .mud-xrd { min-block-size: 680px; }
  .mud-xrd__toolbar .mud-xr__btn > span { display: none; }
}
.mud-xrd.is-plan .mud-xrd__side, .mud-xrd.is-plan .mud-xrd__snap, .mud-xrd.is-plan [data-add], .mud-xrd.is-plan [data-act="import"], .mud-xrd.is-plan [data-act^="tool:"] { display: none; }
.mud-xrd.is-plan .mud-xrd__main { display: grid; grid-template-columns: minmax(0, 3fr) minmax(0, 2fr); grid-template-rows: minmax(0, 1fr); }
.mud-xrp { display: flex; flex-direction: column; min-inline-size: 0; min-block-size: 0; border-inline-end: 1px solid var(--mud-palette-lines-default, #e0e0e0); }
.mud-xrp__bar { display: flex; flex-wrap: wrap; align-items: center; gap: .2rem; padding: .3rem .4rem; border-block-end: 1px solid var(--mud-palette-lines-default, #e0e0e0); }
.mud-xrp__bar .mud-xr__btn[data-act^="plan:"][aria-pressed="true"] { background: var(--mud-xr-accent); color: #fff; }
.mud-xrp__work { display: flex; flex: 1; min-block-size: 0; }
.mud-xrp__canvas { flex: 1; min-inline-size: 0; block-size: 100%; background: #fff; color: #222; touch-action: none; user-select: none; cursor: crosshair; outline: none; }
.mud-xrp__canvas[data-tool="select"] { cursor: default; }
.mud-xrp__canvas:focus-visible { box-shadow: inset 0 0 0 2px var(--mud-xr-accent); }
.mud-xrp__props { inline-size: 13rem; flex: none; display: flex; flex-direction: column; gap: .5rem; padding: .6rem; overflow: auto; border-inline-start: 1px solid var(--mud-palette-lines-default, #e0e0e0); text-align: start; }
.mud-xrp__props h3 { font-weight: 600; margin: 0; }
.mud-xrp__field { display: flex; flex-direction: column; gap: .15rem; font-size: 12px; }
.mud-xrp__field > * { inline-size: 100%; }
.mud-xrp__row { display: flex; flex-wrap: wrap; gap: .25rem; }
.mud-xrp__props .mud-xr__btn { border-color: var(--mud-palette-lines-default, #e0e0e0); }
.mud-xrp__props .mud-xr__btn[data-act="plan:cadImport"] { background: var(--mud-xr-accent); color: #fff; }
.mud-xrp__ar { position: fixed; inset: auto 0 0 0; z-index: 2; box-sizing: border-box; display: flex; flex-direction: column; justify-content: flex-end; gap: .5rem; align-items: center; padding: 1rem; color: #fff; text-align: center; }
.mud-xrp__ar[hidden] { display: none; }
.mud-xrp__ar p { margin: 0; padding: .5rem .75rem; border-radius: .5rem; background: rgba(0, 0, 0, .65); white-space: pre-line; }
.mud-xrp__ar .mud-xrp__row button { background: #fff; color: #111; border-color: #111; }
.mud-xrp__hole { fill: none; stroke: #40c4ff; pointer-events: none; }
.mud-xrp__props .mud-xr__btn[aria-pressed="true"] { background: var(--mud-xr-accent); color: #fff; }
.mud-xrp__horizon { fill: none; stroke: #fff; stroke-opacity: .5; stroke-dasharray: 4 3; pointer-events: none; }
.mud-xrp__trace { fill: none; stroke: #ffd54f; pointer-events: none; }
.mud-xrp__note { margin: 0; font-size: 12px; }
.mud-xrp__cad { fill: none; stroke: #78909c; pointer-events: none; }
.mud-xrp__cad.is-wall { stroke: #263238; }
.mud-xrp__cad.is-door { stroke: #c62828; }
.mud-xrp__cad.is-window { stroke: #1565c0; }
.mud-xrp__found { fill: none; stroke: var(--mud-xr-accent); stroke-opacity: .35; }
.mud-xrp__found.is-door { stroke: #ef5350; stroke-opacity: .55; }
.mud-xrp__found.is-window { stroke: #42a5f5; stroke-opacity: .55; }
.mud-xrp__items { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: .3rem; }
.mud-xrp__item { display: flex; flex-direction: column; align-items: center; justify-content: space-between; gap: .2rem; padding: .35rem .2rem; font: inherit; font-size: 11px; line-height: 1.2; text-align: center; color: inherit; background: none; border: 1px solid var(--mud-palette-lines-default, #e0e0e0); border-radius: 6px; cursor: pointer; }
.mud-xrp__item svg { inline-size: 3rem; block-size: 2rem; background: #fff; border-radius: 3px; }
.mud-xrp__item[aria-pressed="true"] { border-color: var(--mud-xr-accent); box-shadow: 0 0 0 1px var(--mud-xr-accent); }
.mud-xrp__piece { cursor: move; }
.mud-xrp__piece.is-ghost { opacity: .6; pointer-events: none; }
.mud-xrp__piece :is(rect, circle), .mud-xrp__item svg :is(rect, circle) { stroke: rgba(0,0,0,.35); stroke-width: 1px; vector-effect: non-scaling-stroke; }
.mud-xrp__piece .mud-xrp__outline { fill: none; stroke: rgba(0,0,0,.55); }
.mud-xrp__piece.is-selected .mud-xrp__outline { stroke: var(--mud-xr-accent); stroke-width: 2.5px; }
.mud-xrp__list { display: flex; flex-direction: column; gap: .4rem; margin: 0; padding: 0; list-style: none; }
.mud-xrp__list li { display: grid; grid-template-columns: auto 1fr auto; align-items: center; gap: .15rem .35rem; }
.mud-xrp__list i { inline-size: .8rem; block-size: .8rem; border-radius: 3px; }
.mud-xrp__list input { min-inline-size: 0; }
.mud-xrp__list small { grid-column: 2; grid-row: 2; opacity: .75; }
.mud-xrp__hint { margin: 0; padding: .3rem .6rem; font-size: 12px; opacity: .75; border-block-start: 1px solid var(--mud-palette-lines-default, #e0e0e0); }
.mud-xrp__grid { fill: none; stroke: rgba(0,0,0,.09); pointer-events: none; }
.mud-xrp__below { fill: none; stroke: rgba(0,0,0,.25); stroke-dasharray: .15 .1; }
.mud-xrp__room { fill: #b8a488; fill-opacity: .22; }
.mud-xrp__room.is-selected { fill-opacity: .5; }
.mud-xrp__wall { fill: #37474f; stroke: #37474f; stroke-width: .005; }
.mud-xrp__wall.is-selected { fill: var(--mud-xr-accent); stroke: var(--mud-xr-accent); }
.mud-xrp__opening { fill: #fff; stroke: #37474f; }
.mud-xrp__opening.is-window { fill: #cfe8fb; }
.mud-xrp__opening.is-selected { stroke: var(--mud-xr-accent); fill: color-mix(in oklab, var(--mud-xr-accent) 30%, #fff); }
.mud-xrp__swing { fill: none; stroke: #607d8b; pointer-events: none; }
.mud-xrp__corner { fill: #fff; stroke: #37474f; cursor: move; }
.mud-xrp__text { fill: #222; stroke: #fff; paint-order: stroke; pointer-events: none; }
.mud-xrp__text.is-dim { fill: #546e7a; }
.mud-xrp__ghost { fill: none; stroke: var(--mud-xr-accent); opacity: .55; pointer-events: none; }
.mud-xrp__snap { fill: #fff; stroke: var(--mud-xr-accent); pointer-events: none; }
.mud-xrp__snap.is-end { fill: var(--mud-xr-accent); }
.mud-xrp__measure { fill: none; stroke: #e53935; pointer-events: none; }
@container (max-width: 900px) {
  .mud-xrd.is-plan .mud-xrd__main { display: flex; flex-direction: column; overflow: auto; }
  .mud-xrp { order: -1; flex: none; block-size: 600px; border-inline-end: 0; }
  .mud-xrd.is-plan .mud-xrd__view { flex: none; block-size: 320px; }
}
@container (max-width: 520px) {
  .mud-xrp__work { flex-direction: column; }
  .mud-xrp__canvas { min-block-size: 240px; }
  .mud-xrp__props { inline-size: auto; max-block-size: 11rem; border-inline-start: 0; border-block-start: 1px solid var(--mud-palette-lines-default, #e0e0e0); }
}
`;

/** The exported page has no MudTail: the player's styles with the tokens' values written in. */
export const XR_EMBED_CSS = `:root { --mud-xr-bg: #101820; --mud-xr-chrome: rgba(0,0,0,.62); --mud-xr-accent: #594ae2; --mud-xr-radius: 0px; }
body { font-family: system-ui, "Segoe UI", Tahoma, sans-serif; }
${XR_PLAYER_CSS}
.mud-xr--player { aspect-ratio: auto; block-size: 100%; min-block-size: 0; }`;
