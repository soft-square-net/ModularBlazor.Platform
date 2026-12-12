// MudTail XR: what both editions of the plugin share. plugin.js = player + Designer, player-plugin.js = player only,
// for public sites. Three.js is in chunks next to the plugin and loads when a player first comes on screen.

import { createXrPlayer } from './player.js';
import { XR_SCENE_TYPE, XR_SCENE_VERSION, emptyProject, normalizeProject, validateProject } from './schema.js';

export const XR_VERSION = '1.0.0';

export function depsFor(ctx) {
  return { t: ctx?.t ?? ctx?.mudtail?.t };
}

/** The xr-player component: createComponent('xr-player', host, options) or Blazor create(). */
export function playerComponent(host, options, emit, ctx) {
  return createXrPlayer(host, options ?? {}, emit, depsFor(ctx));
}

/**
 * data-mud="xr": <div data-mud="xr" data-scene-src="/scenes/hall.json" data-scene-id="lobby"></div>, or an inline
 * <script type="application/json"> with the options. The element gets the handle as el.mudXr; events are raised as
 * "xr:<name>" DOM events.
 */
export function xrBehavior(el, ctx) {
  const d = el.dataset;
  const inline = el.querySelector('script[type="application/json"]')?.textContent;
  const options = inline ? JSON.parse(inline) : { sceneSrc: d.sceneSrc, sceneId: d.sceneId, controls: d.controls !== 'false', xr: d.xr !== 'false' };
  if (!options.scene && !options.sceneSrc) { console.warn('[MudTail XR] data-mud="xr" needs data-scene-src', el); return null; }
  const emit = (name, payload) => el.dispatchEvent(new CustomEvent(`xr:${name}`, { detail: payload, bubbles: true }));
  const handle = playerComponent(el, options, emit, ctx);
  el.mudXr = handle;
  const dispose = handle.dispose;
  handle.dispose = () => { delete el.mudXr; dispose(); };
  return handle;
}

/** getPlugin('xr'). */
export function xrApi(ctx, edition, extra = {}) {
  return {
    version: XR_VERSION,
    edition,
    sceneType: XR_SCENE_TYPE,
    sceneVersion: XR_SCENE_VERSION,
    createPlayer: (host, options = {}, onEvent = null) => ctx.handle(createXrPlayer(host, options, ctx.emitter(onEvent), depsFor(ctx))),
    emptyScene: (title) => emptyProject(title),
    normalizeScene: (scene) => normalizeProject(scene),
    validateScene: (scene) => validateProject(normalizeProject(scene)),
    ...extra,
  };
}
