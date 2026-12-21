// MudTail Animator: what both editions of the plugin share. The full plugin (plugin.js: Studio + player) and the
// player-only plugin (player-plugin.js, for sites that only play scenes) are built from these pieces, so a scene
// behaves the same in both.

import { scenePluginNames } from './plugin-needs.js';
import { sceneFromList } from './slider-dom.js';
import { createPlayer } from './player.js';
import { ANIMATOR_ICONS } from './studio/icons.js';
import { normalizeScene, validateScene, serializeScene, createScene, SCENE_TYPE, SCENE_VERSION } from './scene.js';

export const ANIMATOR_VERSION = '1.0.0';

/** The icons the player's controls use (the player-only plugin registers just these). */
export const PLAYER_ICONS = Object.fromEntries(['anim-play', 'anim-pause', 'anim-prev', 'anim-next', 'anim-restart'].map((k) => [k, ANIMATOR_ICONS[k]]));

/**
 * GSAP, the plugins object and MudTail helpers, from the plugin context. `plugins` is what the edition registered: the full
 * edition registers every GSAP plugin up front (gsap-plugins.js); the player edition passes the shared lazy object and
 * a `loadPlugins(names)` that fills it (gsap-plugins-lazy.js).
 */
export function depsFor(ctx, plugins, loadPlugins = null) {
  const m = ctx.mudtail ?? {};
  return {
    gsap: ctx.gsap,
    plugins,
    loadPlugins,
    getIconSvg: m.getIconSvg,
    hasIcon: m.hasIcon,
    t: ctx.t,
    toast: m.showToast,
  };
}

/** Fetches a scene from a URL (JSON). */
async function fetchScene(src) {
  const res = await fetch(src, { credentials: 'same-origin' });
  if (!res.ok) throw new Error(`[MudTail Animator] could not load ${src} (${res.status})`);
  return res.text();
}

/**
 * The animator-player component factory. Its handle also works while the scene is still loading (options.src):
 * calls made before it is ready are replayed once it is.
 */
export function playerComponentFactory(makeDeps) {
  return (host, options, emit, ctx) => {
    const deps = makeDeps(ctx);
    const { scene, src, ...rest } = options ?? {};
    let player = null;
    let disposed = false;
    const queue = [];
    const call = (name, args) => { if (player) return player[name](...args); queue.push([name, args]); return undefined; };
    const start = (input) => {
      if (disposed) return;
      player = createPlayer(host, input, rest, emit, deps);
      for (const [name, args] of queue.splice(0)) player[name](...args);
    };
    // The player edition loads the GSAP plugins the scene uses first; calls made meanwhile are queued like for options.src.
    const startWhenReady = (input) => {
      if (!deps.loadPlugins) return start(input);
      let names;
      try { names = scenePluginNames(normalizeScene(input)); } catch (e) { start(input); return undefined; } // let createPlayer report it
      return deps.loadPlugins(names).then(() => start(input), (e) => { emit('error', { message: e.message }); console.error(e); });
    };
    if (scene) startWhenReady(scene);
    else if (src) fetchScene(src).then(startWhenReady, (e) => { emit('error', { message: e.message }); console.error(e); });
    else throw new Error('[MudTail Animator] animator-player needs options.scene or options.src');
    const handle = {};
    for (const name of ['play', 'pause', 'toggle', 'restart', 'reverse', 'seek', 'progress', 'timeScale', 'next', 'prev', 'goTo', 'setView', 'load']) handle[name] = (...args) => call(name, args);
    // A new scene may need other plugins: load them first (the player edition).
    if (deps.loadPlugins) handle.load = (next) => deps.loadPlugins(scenePluginNames(normalizeScene(next))).then(() => call('load', [next]));
    Object.defineProperties(handle, {
      duration: { get: () => player?.duration ?? 0 },
      time: { get: () => player?.time ?? 0 },
      view: { get: () => player?.view ?? null },
      slide: { get: () => player?.slide ?? 0 },
      timeline: { get: () => player?.timeline ?? null },
    });
    handle.getState = () => ({ duration: player?.duration ?? 0, time: player?.time ?? 0, view: player?.view ?? null, slide: player?.slide ?? 0, ready: !!player });
    handle.dispose = () => { disposed = true; player?.dispose(); };
    return handle;
  };
}

/**
 * The data-mud="animator-scene" behaviour: data-src="/scenes/x.json" or an inline <script type="application/json">;
 * data-view, data-fit, data-trigger, data-controls, data-loop. The element gets the handle as el.mudAnimator.
 */
export function sceneBehaviorFactory(playerComponent) {
  return (el, ctx) => {
    const d = el.dataset;
    const inline = el.querySelector('script[type="application/json"]')?.textContent;
    const bool = (v) => (v === undefined ? null : v !== 'false');
    const options = {
      view: d.view || 'auto', fit: d.fit || null, trigger: d.trigger || null, controls: bool(d.controls), loop: bool(d.loop), label: d.label || el.getAttribute('aria-label') || undefined,
      ...(inline ? { scene: inline } : { src: d.src }),
    };
    if (!options.scene && !options.src) { console.warn('[MudTail Animator] data-mud="animator-scene" needs data-src or an inline JSON script', el); return null; }
    const emit = (name, payload) => el.dispatchEvent(new CustomEvent(`animator:${name}`, { detail: payload, bubbles: true }));
    const handle = playerComponent(el, options, emit, ctx);
    el.mudAnimator = handle; // page scripts can drive it: document.querySelector('[data-mud=animator-scene]').mudAnimator.next()
    const dispose = handle.dispose;
    handle.dispose = () => { delete el.mudAnimator; dispose(); };
    return handle;
  };
}

/**
 * The data-mud="page-slider" behaviour: the host holds a server-rendered list (the no-JS markup) and no script; the
 * list is read into a slider document, turned into a slides scene and played. data-hold (seconds, default 6),
 * data-direction (auto | ltr | rtl). The list stays in the host: the player restores it if it cannot start.
 */
export function pageSliderBehaviorFactory(playerComponent) {
  return (el, ctx) => {
    const d = el.dataset;
    const scene = sceneFromList(el, { hold: Number(d.hold ?? 6) || 0, direction: d.direction || 'auto' });
    if (!scene) return null; // nothing to slide: leave the list as it is
    const emit = (name, payload) => el.dispatchEvent(new CustomEvent(`animator:${name}`, { detail: payload, bubbles: true }));
    const handle = playerComponent(el, { scene, view: 'auto', controls: true, label: d.label || el.getAttribute('aria-label') || undefined }, emit, ctx);
    el.mudAnimator = handle;
    const dispose = handle.dispose;
    handle.dispose = () => { delete el.mudAnimator; dispose(); };
    return handle;
  };
}

/** The plugin API both editions offer: getPlugin('animator'). */
export function playerApi(ctx, deps, edition) {
  return {
    version: ANIMATOR_VERSION,
    edition, // 'full' (Studio + player) or 'player'
    sceneType: SCENE_TYPE,
    sceneVersion: SCENE_VERSION,
    gsapVersion: ctx.gsap?.version ?? null,
    /** createPlayer(host, scene, options, onEvent) → player handle. */
    createPlayer: (host, scene, options = {}, onEvent = null) => ctx.handle(createPlayer(host, scene, options, ctx.emitter(onEvent), deps)),
    parseScene: (input) => normalizeScene(input),
    validateScene: (input) => validateScene(input),
    serializeScene: (scene, pretty = true) => serializeScene(normalizeScene(scene), { pretty }),
    newScene: (name = 'Untitled scene') => createScene({ name }),
    /** The GSAP plugins a scene needs (names). */
    pluginsFor: (scene) => scenePluginNames(normalizeScene(scene)),
    /** Resolves once the plugins a scene needs are loaded: await it before createPlayer() in the player edition. */
    prepare: (scene) => (deps.loadPlugins ? deps.loadPlugins(scenePluginNames(normalizeScene(scene))).then(() => undefined) : Promise.resolve()),
  };
}
