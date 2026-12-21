import { test, beforeEach, afterEach } from 'node:test';
import assert from 'node:assert/strict';
import { ima, loadIma, IMA_SDK_URL } from './ads/ima.js';
import { planPod } from './ads/runner.js';
import { validatePlan } from './editor/model.js';
import { DEFAULT_POLICY } from './ad-schedule.js';

const TAG = 'https://pubads.example/ads?c=[CACHEBUSTING]';
const el = () => ({ children: [], clientWidth: 640, clientHeight: 360, append(c) { this.children.push(c); }, remove() {} });

/** A stand-in for google.ima that keeps what the renderer asked for and lets a test raise the SDK's events. */
function fakeSdk() {
  const calls = { requests: [], volume: [], started: 0, destroyed: 0, paused: 0, resumed: 0, locale: null };
  const target = () => { const m = new Map(); return { addEventListener: (k, f) => m.set(k, [...(m.get(k) ?? []), f]), fire: (k, e = {}) => (m.get(k) ?? []).forEach((f) => f(e)) }; };
  const manager = Object.assign(target(), {
    init() {}, resize() {}, start() { calls.started++; }, setVolume: (v) => calls.volume.push(v), getRemainingTime: () => 6,
    pause() { calls.paused++; manager.fire('pause'); }, resume() { calls.resumed++; manager.fire('resume'); }, destroy() { calls.destroyed++; },
  });
  const loader = Object.assign(target(), { requestAds: (r) => calls.requests.push(r), destroy() {} });
  const names = ['STARTED', 'FIRST_QUARTILE', 'MIDPOINT', 'THIRD_QUARTILE', 'CLICK', 'COMPLETE', 'SKIPPED', 'CONTENT_RESUME_REQUESTED', 'ALL_ADS_COMPLETED'];
  const sdk = {
    settings: { setLocale: (l) => { calls.locale = l; }, setDisableCustomPlaybackForIOS10Plus() {} },
    AdEvent: { Type: { ...Object.fromEntries(names.map((n) => [n, n])), PAUSED: 'pause', RESUMED: 'resume' } },
    AdErrorEvent: { Type: { AD_ERROR: 'error' } },
    AdsManagerLoadedEvent: { Type: { ADS_MANAGER_LOADED: 'loaded' } },
    AdDisplayContainer: function () { return { initialize() {}, destroy() {} }; },
    AdsLoader: function () { return loader; },
    AdsRenderingSettings: function () {},
    AdsRequest: function () { this.setAdWillPlayMuted = (m) => { this.muted = m; }; this.setAdWillAutoPlay = (a) => { this.auto = a; }; },
  };
  const ad = (duration = 10, position = 1, count = 1) => ({ getAd: () => ({ getDuration: () => duration, getAdPodInfo: () => ({ getAdPosition: () => position, getTotalAds: () => count }) }) });
  return { sdk, calls, manager, loader, ad, answer: () => loader.fire('loaded', { getAdsManager: () => manager }) };
}

const tick = () => new Promise((r) => setTimeout(r, 0));
let saved;
beforeEach(() => { saved = { window: globalThis.window, document: globalThis.document }; globalThis.document = { createElement: el }; globalThis.window = {}; });
afterEach(() => { Object.assign(globalThis, saved); });

test('plays the tag, reports quartiles and ends when Google gives the video back', async () => {
  const f = fakeSdk(); window.google = { ima: f.sdk };
  const events = [];
  const r = ima({ type: 'ima', tagUrl: TAG }, el(), null, { consent: true, muted: true, autoplayed: true, lang: 'ar', onQuartile: (q) => events.push(q), onEvent: (e) => events.push(e) });
  await tick();
  assert.match(f.calls.requests[0].adTagUrl, /c=\d{8}$/);
  assert.equal(f.calls.requests[0].muted, true);
  assert.equal(f.calls.requests[0].auto, true);
  assert.equal(f.calls.locale, 'ar');
  f.answer();
  f.manager.fire('STARTED', f.ad());
  await r.ready;
  assert.equal(r.duration, 10);
  assert.equal(r.time, 4);
  f.manager.fire('MIDPOINT'); f.manager.fire('CLICK');
  f.manager.fire('COMPLETE', f.ad());
  f.manager.fire('CONTENT_RESUME_REQUESTED');
  assert.deepEqual(await r.done, { skipped: false });
  assert.deepEqual(events, ['midpoint', 'click']);
  r.dispose();
  assert.equal(f.calls.destroyed, 1);
});

test('a tag that answers with a pod reports every ad once', async () => {
  const f = fakeSdk(); window.google = { ima: f.sdk };
  const events = [];
  const r = ima({ tagUrl: TAG }, el(), null, { consent: true, onEvent: (e) => events.push(e) });
  await tick(); f.answer();
  f.manager.fire('STARTED', f.ad(10, 1, 2)); f.manager.fire('COMPLETE', f.ad(10, 1, 2));
  f.manager.fire('STARTED', f.ad(15, 2, 2)); f.manager.fire('SKIPPED', f.ad(15, 2, 2));
  f.manager.fire('ALL_ADS_COMPLETED');
  assert.deepEqual(await r.done, { skipped: true });
  assert.deepEqual(events, ['complete', 'impression', 'start']); // the runner reports the first start and the last end
  r.dispose();
});

test('mute, pause and resume reach the SDK, and its own pause is passed on', async () => {
  const f = fakeSdk(); window.google = { ima: f.sdk };
  const paused = [];
  const r = ima({ tagUrl: TAG }, el(), null, { consent: true, muted: true, onPaused: (p) => paused.push(p) });
  await tick(); f.answer(); f.manager.fire('STARTED', f.ad());
  r.setMuted(false); r.pause(); r.pause(); r.resume();
  assert.deepEqual(f.calls.volume, [0, 1]);
  assert.equal(f.calls.paused, 1);
  assert.equal(f.calls.resumed, 1);
  assert.deepEqual(paused, [true, false]);
  r.dispose();
});

test('no consent, no tag, no ad, an error and a late answer all reject, so the break moves on', async () => {
  const f = fakeSdk(); window.google = { ima: f.sdk };
  const run = (ad, env = { consent: true }) => { const r = ima(ad, el(), null, env); r.ready.catch(() => {}); return r; };
  await assert.rejects(run({ tagUrl: TAG }, {}).ready, /consent/);
  await assert.rejects(run({ tagUrl: 'javascript:1' }).ready, /tag URL/);
  assert.equal(f.calls.requests.length, 0);
  const empty = run({ tagUrl: TAG }); await tick(); f.loader.fire('error', { getError: () => ({ getMessage: () => 'no ads', getVastErrorCode: () => 1009 }) });
  await assert.rejects(empty.ready, { message: 'no ads', code: 1009 });
  await assert.rejects(run({ tagUrl: TAG, timeout: 20 }).ready, { code: 301 });
});

test('a preview shows a placeholder and never asks Google', async () => {
  const f = fakeSdk(); window.google = { ima: f.sdk };
  const r = ima({ tagUrl: TAG }, el(), null, { consent: true, preview: true });
  await r.ready; await tick();
  assert.equal(f.calls.requests.length, 0);
  r.dispose();
});

test('the SDK is loaded once from Google, and again after a failed load', async () => {
  const scripts = [];
  const win = { document: { createElement: () => ({ remove() {} }), head: { append: (s) => scripts.push(s) } } };
  const a = loadIma(win); const b = loadIma(win);
  assert.equal(scripts.length, 1);
  assert.equal(scripts[0].src, IMA_SDK_URL);
  scripts[0].onerror();
  await assert.rejects(a, { code: 901 }); await assert.rejects(b);
  const c = loadIma(win);
  assert.equal(scripts.length, 2);
  win.google = { ima: {} }; scripts[1].onload();
  assert.equal(await c, win.google.ima);
});

test('a fallback adds nothing to the pod, and takes the place of an ad that was dropped', () => {
  const house = { id: 'house', type: 'image', duration: 60, fallbackOnly: true };
  const kept = planPod([{ id: 'g', type: 'ima' }, house, { id: 'b', duration: 90 }], DEFAULT_POLICY);
  assert.deepEqual(kept.play.map((p) => [p.ad.id, !!p.ad.fallbackOnly]), [['g', false], ['house', true], ['b', false]]);
  const dropped = planPod([{ id: 'g', type: 'ima', endAt: '2020-01-01' }, house], DEFAULT_POLICY);
  assert.deepEqual(dropped.play.map((p) => [p.ad.id, !!p.ad.fallbackOnly]), [['house', false]]);
});

test('the editor accepts a Google ad with a safe tag only, and never as an overlay', () => {
  const plan = (ads, extra = {}) => ({ type: 'mudtail-ad-plan', version: 1, breaks: [{ id: 'pre', offset: 'start', ads, ...extra }] });
  const say = (p) => validatePlan(p, 600).map((x) => x.message).join('\n');
  assert.equal(say(plan([{ id: 'g', type: 'ima', tagUrl: TAG }])), '');
  assert.match(say(plan([{ id: 'g', type: 'ima' }])), /no source/);
  assert.match(say(plan([{ id: 'g', type: 'ima', tagUrl: 'javascript:1' }])), /tag URL must be http/);
  assert.match(say(plan([{ id: 'g', type: 'ima', tagUrl: TAG, fallbackOnly: true }])), /needs an ad before it/);
  assert.match(say(plan([{ id: 'g', type: 'ima', tagUrl: TAG }], { kind: 'overlay', offset: 5, duration: 5 })), /overlays show/);
});
