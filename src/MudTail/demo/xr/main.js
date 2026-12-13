// MudTail XR demo: the player on the sample scenes, and the Designer, created the way a Blazor page would
// (createComponent / create()).   ?tab=designer opens the Designer;  ?scene=valley or ?scene=flats another one; &plan the floor plan.
import '../i18n/index.js'; // first: sets the language (and direction) before anything renders
import '../../src/styles/mudtail.scss';
import '../styles/demo.css';
import { initTheme, use, createComponent } from 'mudtail';
import xr from 'mudtail/xr';
import { languageButton } from '../i18n/index.js';
import { sampleScene } from './sample.js';
import { embedScript } from './embed.js';

initTheme();
use(xr);

const params = new URLSearchParams(location.search);
const root = document.getElementById('root');
root.innerHTML = `
  <header class="flex items-center gap-3 px-4 py-3 border-b" style="border-color:var(--mud-palette-lines-default);background:var(--mud-palette-surface)">
    <strong class="text-lg" data-i18n>MudTail XR</strong>
    <nav class="flex gap-2" role="tablist">
      <button type="button" role="tab" data-tab="player" class="mud-xr__btn" data-i18n>Player</button>
      <button type="button" role="tab" data-tab="designer" class="mud-xr__btn" data-i18n>Designer</button>
    </nav>
    <span class="flex-1"></span>
    <span data-lang></span>
  </header>
  <main data-pane="player" class="mx-auto p-4" style="max-width:1100px">
    <div data-host="player" data-no-i18n></div>
    <p class="mt-3 text-sm" style="color:var(--mud-palette-text-secondary)" data-i18n>Drag to look, scroll to zoom. In walk and fly modes use W A S D or the arrows (Q and E to go down and up), a gamepad, or the on-screen stick on touch screens. “Enter VR” and “View in AR” appear only when the browser and device support WebXR.</p>
    <ol data-log class="text-xs font-mono" style="max-height:160px;overflow:auto;color:var(--mud-palette-text-secondary)"></ol>
  </main>
  <main data-pane="designer" hidden style="height:calc(100vh - 62px)"><div data-host="designer" data-no-i18n style="height:100%"></div></main>`;
root.querySelector('[data-lang]').append(languageButton('mud-xr__btn'));

const log = root.querySelector('[data-log]');
const write = (name, payload) => {
  const li = document.createElement('li');
  li.textContent = `${new Date().toLocaleTimeString()}  ${name}  ${JSON.stringify(payload)}`;
  log.prepend(li);
};

const player = createComponent('xr-player', root.querySelector('[data-host="player"]'), { scene: sampleScene(), sceneId: params.get('scene') ?? undefined },
  Object.fromEntries(['ready', 'scenechange', 'activate', 'link', 'xr', 'error'].map((name) => [name, (p) => write(name, p)])));

let designer = null;
function showTab(tab) {
  for (const b of root.querySelectorAll('[data-tab]')) { b.setAttribute('aria-selected', String(b.dataset.tab === tab)); b.setAttribute('aria-pressed', String(b.dataset.tab === tab)); }
  for (const p of root.querySelectorAll('[data-pane]')) p.hidden = p.dataset.pane !== tab;
  if (tab === 'designer') {
    designer ??= createComponent('xr-designer', root.querySelector('[data-host="designer"]'), { scene: sampleScene(), sceneId: params.get('scene') ?? undefined, embedScript }, {
      save: ({ json }) => console.info('[demo] save: a Blazor page would POST this scene\n', json.length, 'characters'),
      export: ({ failed }) => console.info('[demo] exported', failed),
      error: ({ message }) => console.warn('[demo] designer:', message),
    });
    if (params.has('plan')) designer.floorPlan?.();
  }
  const q = new URLSearchParams(location.search);
  if (tab === 'designer') q.set('tab', 'designer'); else q.delete('tab');
  history.replaceState(null, '', `${location.pathname}${q.size ? `?${q}` : ''}`);
}
root.addEventListener('click', (e) => {
  const tab = e.target.closest('[data-tab]')?.dataset.tab;
  if (tab) showTab(tab);
});
showTab(params.get('tab') === 'designer' ? 'designer' : 'player');

window.mudXrDemo = { player, get designer() { return designer; } };
