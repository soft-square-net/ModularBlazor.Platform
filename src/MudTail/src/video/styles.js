// MudTail Video: tokens and styles (injected by the plugin inside @layer components). The player is dark in both
// themes; only the editor follows the theme. Logical properties throughout, so RTL needs no extra rules.

export const VIDEO_TOKENS = {
  'video-bg': '#000',
  'video-controls-bg': 'color-mix(in oklab, #000 60%, transparent)',
  'video-accent': 'var(--mud-palette-primary)',
  'video-ad-marker': 'var(--mud-palette-warning)',
  'video-ad-badge-bg': 'var(--mud-palette-warning)',
  'video-ad-badge-fg': '#111',
  'video-skip-bg': 'rgba(0,0,0,.75)',
  'video-skip-fg': '#fff',
  'video-caption-bg': 'rgba(0,0,0,.75)',
  'video-radius': { light: 'var(--mud-default-borderradius, 8px)', dark: 'var(--mud-default-borderradius, 8px)', tailwind: 'radius' },
};

export const VIDEO_PLAYER_CSS = `
/* ───── player ───── */
.mud-video { position: relative; display: flex; flex-direction: column; inline-size: 100%; background: var(--mud-video-bg); color: #fff; border-radius: var(--mud-video-radius); overflow: hidden; outline: none; font-size: 14px; line-height: 1.3; }
.mud-video:focus-visible { box-shadow: 0 0 0 3px var(--mud-video-accent); }
.mud-video__frame { position: relative; aspect-ratio: 16 / 9; background: var(--mud-video-bg); }
.mud-video__media { position: absolute; inset: 0; inline-size: 100%; block-size: 100%; object-fit: contain; background: #000; }
.mud-video__captions { position: absolute; inset-inline: 5%; inset-block-end: 6%; z-index: 3; display: flex; flex-direction: column; align-items: center; gap: .2em; pointer-events: none; font-size: clamp(14px, 2.6vw, 22px); text-align: center; }
.mud-video__captions > span { background: var(--mud-video-caption-bg); padding: .1em .45em; border-radius: 4px; white-space: pre-line; }
.mud-video__overlays { position: absolute; inset: 0; z-index: 4; pointer-events: none; }
.mud-video__ad { position: absolute; inset: 0; z-index: 5; background: #000; display: flex; flex-direction: column; }
.mud-video__ad[hidden] { display: none; }
.mud-video__ad-stage, .mud-video__ad-mount { position: relative; flex: 1; min-block-size: 0; display: flex; }
.mud-video__ad-mount { cursor: pointer; }
.mud-video__creative { inline-size: 100%; block-size: 100%; object-fit: contain; border: 0; background: #000; }
.mud-video__creative--html { background: #fff; }
.mud-video__ad-bar { position: absolute; inset-inline: 0; inset-block-end: 0; display: flex; align-items: flex-end; gap: .5rem; padding: .75rem; pointer-events: none; }
.mud-video__ad-bar[hidden] { display: none; }
.mud-video__ima { position: absolute; inset: 0; direction: ltr; }
.mud-video__creative--note { display: grid; place-items: center; color: #fff; font-size: 1.1rem; }
.mud-video__ad-bar > * { pointer-events: auto; }
.mud-video__ad-badge { background: var(--mud-video-ad-badge-bg); color: var(--mud-video-ad-badge-fg); font-weight: 600; padding: .2rem .55rem; border-radius: 4px; font-variant-numeric: tabular-nums; }
.mud-video__ad-visit { margin-inline-end: auto; background: rgba(255,255,255,.92); color: #111; border: 0; border-radius: 4px; padding: .35rem .7rem; cursor: pointer; font: inherit; }
.mud-video__ad-visit[hidden] { display: none; }
.mud-video__ad-skip { margin-inline-start: auto; min-block-size: 44px; min-inline-size: 7.5rem; background: var(--mud-video-skip-bg); color: var(--mud-video-skip-fg); border: 1px solid rgba(255,255,255,.5); border-radius: 4px; padding: .5rem 1rem; font: inherit; cursor: pointer; }
.mud-video__ad-visit:not([hidden]) ~ .mud-video__ad-skip { margin-inline-start: 0; }
.mud-video__ad-skip[aria-disabled="true"] { cursor: default; opacity: .8; }
.mud-video__ad-skip[hidden] { display: none; }
.mud-video__ad-skip:focus-visible, .mud-video__ad-visit:focus-visible, .mud-video__overlay-close:focus-visible { outline: 3px solid var(--mud-video-accent); outline-offset: 2px; }
.mud-video__overlay { position: absolute; pointer-events: auto; display: flex; background: rgba(0,0,0,.4); border-radius: 6px; overflow: hidden; box-shadow: 0 4px 16px rgba(0,0,0,.4); animation: mud-video-fade .3s ease-out; }
.mud-video__overlay.is-banner { inline-size: min(80%, 728px); aspect-ratio: 728 / 90; }
.mud-video__overlay.is-square { inline-size: min(30%, 250px); aspect-ratio: 1; }
.mud-video__overlay.is-bottom { inset-block-end: 4.5rem; inset-inline-start: 50%; translate: -50% 0; }
.mud-video__overlay.is-top { inset-block-start: .75rem; inset-inline-start: 50%; translate: -50% 0; }
[dir="rtl"] .mud-video__overlay.is-bottom, [dir="rtl"] .mud-video__overlay.is-top { translate: 50% 0; }
.mud-video__overlay.is-start { inset-inline-start: .75rem; inset-block-start: 50%; translate: 0 -50%; }
.mud-video__overlay.is-end { inset-inline-end: .75rem; inset-block-start: 50%; translate: 0 -50%; }
.mud-video__overlay.is-corner-end { inset-inline-end: .75rem; inset-block-end: 4.5rem; }
.mud-video__overlay-label { position: absolute; inset-block-start: 2px; inset-inline-start: 4px; font-size: 11px; background: var(--mud-video-ad-badge-bg); color: var(--mud-video-ad-badge-fg); padding: 0 .35rem; border-radius: 3px; }
.mud-video__overlay-close { position: absolute; inset-block-start: 0; inset-inline-end: 0; inline-size: 44px; block-size: 44px; display: grid; place-items: start end; padding: 2px 6px; background: transparent; border: 0; color: #fff; font-size: 20px; line-height: 1; cursor: pointer; text-shadow: 0 0 3px #000; }
.mud-video__big-play { position: absolute; inset-block-start: 50%; inset-inline-start: 50%; translate: -50% -50%; z-index: 2; inline-size: 72px; block-size: 72px; border-radius: 999px; border: 0; background: color-mix(in oklab, var(--mud-video-accent) 85%, transparent); color: #fff; display: grid; place-items: center; cursor: pointer; }
[dir="rtl"] .mud-video__big-play { translate: 50% -50%; }
.mud-video__big-play svg { inline-size: 34px; block-size: 34px; }
.mud-video__big-play[hidden] { display: none; }
.mud-video__spinner { position: absolute; inset-block-start: calc(50% - 20px); inset-inline-start: calc(50% - 20px); inline-size: 40px; block-size: 40px; border: 4px solid rgba(255,255,255,.3); border-top-color: #fff; border-radius: 999px; animation: mud-video-spin 1s linear infinite; z-index: 2; }
.mud-video__spinner[hidden] { display: none; }
.mud-video__controls { display: flex; align-items: center; gap: .35rem; padding: .35rem .5rem; background: var(--mud-video-controls-bg); }
.mud-video__controls[hidden] { display: none; }
.mud-video__btn { display: inline-grid; place-items: center; inline-size: 40px; block-size: 40px; border: 0; border-radius: 999px; background: transparent; color: #fff; cursor: pointer; }
.mud-video__btn:hover { background: rgba(255,255,255,.12); }
.mud-video__btn:focus-visible, .mud-video__big-play:focus-visible { outline: 3px solid var(--mud-video-accent); outline-offset: 1px; }
.mud-video__btn[hidden] { display: none; }
.mud-video__btn[aria-pressed="true"] { color: var(--mud-video-accent); }
.mud-video__time { font-variant-numeric: tabular-nums; white-space: nowrap; padding-inline: .25rem; direction: ltr; unicode-bidi: isolate; }
.mud-video__live-badge { background: #dc2626; color: #fff; font-weight: 700; font-size: 12px; padding: .1rem .45rem; border-radius: 3px; }
.mud-video__live-badge[hidden], .mud-video__sep[hidden] { display: none; }
.mud-video__progress { position: relative; flex: 1; display: flex; align-items: center; min-inline-size: 60px; }
.mud-video__seek { inline-size: 100%; accent-color: var(--mud-video-accent); cursor: pointer; margin: 0; }
.mud-video__seek:disabled { opacity: .4; cursor: default; }
.mud-video__markers { position: absolute; inset-inline: 0; inset-block-start: 50%; block-size: 0; pointer-events: none; }
.mud-video__marker { position: absolute; inline-size: 4px; block-size: 10px; margin-inline-start: -2px; translate: 0 -50%; background: var(--mud-video-ad-marker); border-radius: 1px; }
.mud-video__marker.is-overlay { opacity: .55; }
.mud-video.is-live .mud-video__progress { visibility: hidden; }
.mud-video.is-ad .mud-video__captions { display: none; }
.mud-video__sr { position: absolute; inline-size: 1px; block-size: 1px; overflow: hidden; clip-path: inset(50%); white-space: nowrap; }
@keyframes mud-video-fade { from { opacity: 0; } to { opacity: 1; } }
@keyframes mud-video-spin { to { rotate: 360deg; } }
@media (prefers-reduced-motion: reduce) { .mud-video__overlay { animation: none; } .mud-video__spinner { animation-duration: 3s; } }
`;

export const VIDEO_EDITOR_CSS = `
/* ───── editor ───── */
.mud-vedit { container-type: inline-size; display: flex; flex-direction: column; block-size: 100%; min-block-size: 560px; background: var(--mud-palette-background); color: var(--mud-palette-text-primary); font-size: 13px; position: relative; }
.mud-vedit *, .mud-vedit *::before, .mud-vedit *::after { box-sizing: border-box; }
.mud-vedit__bar { display: flex; align-items: center; gap: .5rem; padding: .5rem .75rem; background: var(--mud-palette-surface); border-block-end: 1px solid var(--mud-palette-lines-default); flex-wrap: wrap; }
.mud-vedit__title { font-size: 15px; margin-inline-end: .5rem; }
.mud-vedit__url { display: flex; align-items: center; gap: .35rem; flex: 1 1 280px; }
.mud-vedit__url input { flex: 1; }
.mud-vedit__spacer { flex: 1; }
.mud-vedit__dirty { color: var(--mud-palette-warning); font-weight: 600; }
.mud-vedit__dirty[hidden] { display: none; }
.mud-vedit__btn { border: 1px solid var(--mud-palette-lines-default); background: var(--mud-palette-surface); color: var(--mud-palette-text-primary); border-radius: 6px; padding: .35rem .7rem; font: inherit; cursor: pointer; }
.mud-vedit__btn:hover:not(:disabled) { border-color: var(--mud-palette-primary); color: var(--mud-palette-primary); }
.mud-vedit__btn:disabled { opacity: .45; cursor: default; }
.mud-vedit__btn.is-primary { background: var(--mud-palette-primary); border-color: var(--mud-palette-primary); color: var(--mud-palette-primary-text, #fff); }
.mud-vedit__btn.is-primary[aria-disabled="true"] { opacity: .6; }
.mud-vedit__btn.is-danger { color: var(--mud-palette-error); }
.mud-vedit__btn:focus-visible, .mud-vedit__icon:focus-visible, .mud-vedit__break:focus-visible { outline: 2px solid var(--mud-palette-primary); outline-offset: 2px; }
.mud-vedit__icon { inline-size: 28px; block-size: 28px; border: 1px solid var(--mud-palette-lines-default); background: var(--mud-palette-surface); color: inherit; border-radius: 4px; cursor: pointer; }
.mud-vedit input, .mud-vedit select, .mud-vedit textarea { font: inherit; color: inherit; background: var(--mud-palette-background); border: 1px solid var(--mud-palette-lines-inputs, var(--mud-palette-lines-default)); border-radius: 4px; padding: .3rem .45rem; min-inline-size: 0; }
.mud-vedit__main { display: grid; grid-template-columns: minmax(0, 1fr) 340px; flex: 1; min-block-size: 0; }
.mud-vedit__center { display: flex; flex-direction: column; gap: .6rem; padding: .75rem; min-inline-size: 0; overflow: auto; }
.mud-vedit__video { inline-size: 100%; max-block-size: 52vh; background: #000; border-radius: 6px; }
.mud-vedit__add { display: flex; gap: .4rem; flex-wrap: wrap; }
.mud-vedit__timeline { position: relative; padding-block: 1.4rem .5rem; padding-inline: 1.5rem; background: var(--mud-palette-surface); border: 1px solid var(--mud-palette-lines-default); border-radius: 6px; }
.mud-vedit__ruler { position: relative; block-size: 1rem; color: var(--mud-palette-text-secondary); font-size: 11px; font-variant-numeric: tabular-nums; }
.mud-vedit__tick { position: absolute; translate: -50% -1rem; }
[dir="rtl"] .mud-vedit__tick { translate: 50% -1rem; }
.mud-vedit__track { position: relative; block-size: 44px; background: repeating-linear-gradient(90deg, var(--mud-palette-lines-default) 0 1px, transparent 1px 40px); border-radius: 4px; touch-action: none; }
.mud-vedit__break { position: absolute; inset-block-start: 6px; block-size: 32px; min-inline-size: 32px; translate: -50% 0; padding: 0 .35rem; border-radius: 4px; border: 2px solid transparent; font: 600 11px/1 inherit; cursor: grab; color: #111; background: var(--mud-palette-warning); white-space: nowrap; }
[dir="rtl"] .mud-vedit__break { translate: 50% 0; }
.mud-vedit__break.is-pre { translate: 0 0; }
.mud-vedit__break.is-post { translate: -100% 0; }
[dir="rtl"] .mud-vedit__break.is-post { translate: 100% 0; }
.mud-vedit__break.is-overlay { translate: 0 0; background: color-mix(in oklab, var(--mud-palette-info) 70%, transparent); color: #fff; }
.mud-vedit__break.is-selected { border-color: var(--mud-palette-primary); box-shadow: 0 0 0 2px var(--mud-palette-background); }
.mud-vedit__break.has-problem { outline: 2px dashed var(--mud-palette-error); outline-offset: 2px; }
.mud-vedit__break.is-unplaced { inset-inline-start: 50%; opacity: .6; }
.mud-vedit__playhead { position: absolute; inset-block: .9rem .3rem; inline-size: 2px; background: var(--mud-palette-error); pointer-events: none; margin-inline-start: 1.5rem; }
.mud-vedit__playhead[hidden] { display: none; }
.mud-vedit__problems { margin: 0; padding-inline-start: 1.2rem; color: var(--mud-palette-error); }
.mud-vedit__problems li { cursor: pointer; }
.mud-vedit__inspector { border-inline-start: 1px solid var(--mud-palette-lines-default); background: var(--mud-palette-surface); overflow: auto; padding: .75rem; }
.mud-vedit__section + .mud-vedit__section { margin-block-start: 1rem; padding-block-start: .75rem; border-block-start: 1px solid var(--mud-palette-lines-default); }
.mud-vedit__section h3 { margin: 0 0 .5rem; font-size: 14px; }
.mud-vedit__field { display: flex; flex-direction: column; gap: .2rem; margin-block-end: .5rem; }
.mud-vedit__check { display: flex; align-items: center; gap: .4rem; margin-block-end: .5rem; }
.mud-vedit__field > span { color: var(--mud-palette-text-secondary); font-size: 12px; }
.mud-vedit__row { display: flex; gap: .4rem; align-items: center; margin-block-end: .5rem; }
.mud-vedit__row select { flex: 1; }
.mud-vedit__ads { list-style: none; margin: 0 0 .5rem; padding: 0; display: flex; flex-direction: column; gap: .6rem; }
.mud-vedit__ad { border: 1px solid var(--mud-palette-lines-default); border-radius: 6px; padding: .5rem; background: var(--mud-palette-background); }
.mud-vedit__empty { color: var(--mud-palette-text-secondary); }
.mud-vedit__preview { position: absolute; inset: 0; z-index: 20; background: rgba(0,0,0,.6); display: grid; place-items: center; padding: 1rem; }
.mud-vedit__preview[hidden] { display: none; }
.mud-vedit__preview-box { inline-size: min(960px, 100%); background: var(--mud-palette-surface); border-radius: 8px; padding: .75rem; display: flex; flex-direction: column; gap: .5rem; }
.mud-vedit__preview-head { display: flex; justify-content: space-between; align-items: center; }
@container (max-width: 820px) { .mud-vedit__main { grid-template-columns: 1fr; } .mud-vedit__inspector { border-inline-start: 0; border-block-start: 1px solid var(--mud-palette-lines-default); } .mud-vedit__url { flex-basis: 100%; order: 9; } }
`;

export const VIDEO_CSS = VIDEO_PLAYER_CSS + VIDEO_EDITOR_CSS;
