// MudTail Video: what both editions of the plugin share (the Animator's pattern). plugin.js = player + editor,
// player-plugin.js = player only, for public sites. Built against ctx.mudtail, so it works bundled or via loadPlugin.

import { createVideoPlayer } from './player.js';
import { playerOptions, removeFallback } from './options.js';
import { AD_PLAN_TYPE, AD_PLAN_VERSION, DEFAULT_POLICY, resolvePlan } from './ad-schedule.js';

export const VIDEO_VERSION = '1.0.0';

export function depsFor(ctx) {
  const m = ctx?.mudtail ?? {};
  return { t: ctx?.t ?? m.t, formatNumber: m.formatNumber };
}

/** The video-player component: createComponent('video-player', host, options) or Blazor create(). */
export function playerComponent(host, options, emit, ctx) {
  return createVideoPlayer(host, options ?? {}, emit, depsFor(ctx));
}

/**
 * data-mud="video": <div data-mud="video" data-src="…" data-poster="…" data-ad-plan-src="…" data-autoplay="muted"
 * data-report-url="…" data-title="…"></div>, and/or an inline <script type="application/json"> with options over them.
 * The element gets the handle as el.mudVideo; events are raised as "video:<name>" DOM events.
 */
export function videoBehavior(el, ctx) {
  const options = playerOptions(el);
  if (!options.src) { console.warn('[MudTail Video] data-mud="video" needs data-src', el); return null; }
  const emit = (name, payload) => el.dispatchEvent(new CustomEvent(`video:${name}`, { detail: payload, bubbles: true }));
  const handle = playerComponent(el, options, emit, ctx);
  removeFallback(el);
  el.mudVideo = handle;
  const dispose = handle.dispose;
  handle.dispose = () => { delete el.mudVideo; dispose(); };
  return handle;
}

/** getPlugin('video'). */
export function videoApi(ctx, edition, extra = {}) {
  return {
    version: VIDEO_VERSION,
    edition,
    planType: AD_PLAN_TYPE,
    planVersion: AD_PLAN_VERSION,
    defaultPolicy: DEFAULT_POLICY,
    createPlayer: (host, options = {}, onEvent = null) => ctx.handle(createVideoPlayer(host, options, ctx.emitter(onEvent), depsFor(ctx))),
    resolvePlan: (plan, duration = NaN) => resolvePlan(plan, duration),
    ...extra,
  };
}
