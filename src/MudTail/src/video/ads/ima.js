// MudTail Video: Google's video ads (Ad Manager, AdSense, AdX, or any VAST tag) through Google's IMA SDK. An ad is
//   { type: 'ima', tagUrl: 'https://pubads.g.doubleclick.net/gampad/ads?…', timeout? }
// The SDK is loaded from Google (it may not be self-hosted or changed), only for a plan that has such an ad and
// only with ads consent; the player fetches it as it nears the screen, so the break itself does not wait for it.
// IMA draws its own label, countdown, skip button and click-through; our ad bar stays hidden meanwhile.
// One tag may answer with a pod of several ads. A tag that answers nothing, is blocked or is late rejects `ready`,
// so the runner goes on to the break's fallback ads (`fallbackOnly`), or to the video.

import { expandMacros, isSafeUrl } from './tracking.js';

export const IMA_SDK_URL = 'https://imasdk.googleapis.com/js/sdkloader/ima3.js';
/** The whole wait, from loading the SDK to the first ad frame. */
export const IMA_TIMEOUT = 8000;
const PREVIEW_SECONDS = 5;

const fail = (message, code) => Object.assign(new Error(message), { code });

let loading = null;
/** Loads the SDK once per page → google.ima. A failed load (ad blocker, offline) may be tried again later. */
export function loadIma(win = window) {
  if (win.google?.ima) return Promise.resolve(win.google.ima);
  loading ??= new Promise((resolve, reject) => {
    const s = win.document.createElement('script');
    s.src = IMA_SDK_URL;
    s.async = true;
    s.onload = () => (win.google?.ima ? resolve(win.google.ima) : reject(fail('the IMA SDK did not start', 901)));
    s.onerror = () => { s.remove(); reject(fail('the IMA SDK could not be loaded', 901)); };
    win.document.head.append(s);
  }).catch((e) => { loading = null; throw e; });
  return loading;
}

/** The editor's preview never asks Google for ads (that would be invalid traffic): it shows a placeholder. */
function placeholder(mount, env) {
  const box = document.createElement('div');
  box.className = 'mud-video__creative mud-video__creative--note';
  box.textContent = env.t?.('video.ad.networkPreview', {}, 'A Google ad plays here') ?? 'A Google ad plays here';
  mount.append(box);
  let time = 0;
  let paused = false;
  let id;
  const done = new Promise((resolve) => { id = setInterval(() => { if (!paused && (time += 0.25) >= PREVIEW_SECONDS) { clearInterval(id); resolve(); } }, 250); });
  return {
    ready: Promise.resolve(), done, duration: PREVIEW_SECONDS, get time() { return time; },
    pause() { paused = true; }, resume() { paused = false; }, dispose() { clearInterval(id); box.remove(); },
  };
}

/**
 * The renderer. env: { muted, consent (ads allowed), preview, autoplayed (the viewer did not press play), lang, t,
 * onQuartile(name), onEvent(name) (clicks, and the pod's later ads), onPaused(paused) }.
 * `done` resolves with { skipped }.
 */
export function ima(ad, mount, signal, env = {}) {
  if (env.preview) return placeholder(mount, env);

  let manager = null;
  let loader = null;
  let display = null;
  let observer = null;
  let duration = 0;
  let paused = false;
  let muted = env.muted ?? true;
  let started = false;
  let skipped = false;
  let over = false;
  let settleReady, failReady, settleDone, failDone;
  const ready = new Promise((a, b) => { settleReady = a; failReady = b; });
  const done = new Promise((a, b) => { settleDone = a; failDone = b; });
  done.catch(() => {}); // a failure before the first frame is reported through `ready`

  const box = document.createElement('div');
  box.className = 'mud-video__ima';
  mount.append(box);

  const timer = setTimeout(() => stop(fail('the ad network took too long', 301)), Number(ad.timeout ?? IMA_TIMEOUT));
  const stop = (error) => {
    if (over) return;
    over = true;
    clearTimeout(timer);
    failReady(error);
    failDone(error);
  };
  const finish = () => {
    if (over) return;
    if (!started) { stop(fail('the ad network sent no ad', 303)); return; }
    over = true;
    settleDone({ skipped });
  };
  signal?.addEventListener('abort', () => stop(new Error('aborted')), { once: true });

  const size = () => [Math.max(1, mount.clientWidth), Math.max(1, mount.clientHeight)];
  const imaError = (e) => { const x = e.getError?.(); return fail(x?.getMessage?.() ?? 'the ad network failed', x?.getVastErrorCode?.() ?? 900); };

  function wire(sdk) {
    const E = sdk.AdEvent.Type;
    const on = (type, fn) => { if (type) manager.addEventListener(type, (e) => { if (!over) fn(e); }); };
    manager.addEventListener(sdk.AdErrorEvent.Type.AD_ERROR, (e) => stop(imaError(e)));
    on(E.STARTED, (e) => {
      const d = e.getAd?.()?.getDuration?.();
      duration = d > 0 ? d : 0;
      skipped = false;
      if (started) { env.onEvent?.('impression'); env.onEvent?.('start'); return; } // a later ad of the tag's own pod
      started = true;
      clearTimeout(timer);
      settleReady();
    });
    on(E.FIRST_QUARTILE, () => env.onQuartile?.('firstQuartile'));
    on(E.MIDPOINT, () => env.onQuartile?.('midpoint'));
    on(E.THIRD_QUARTILE, () => env.onQuartile?.('thirdQuartile'));
    on(E.CLICK, () => env.onEvent?.('click'));
    on(E.PAUSED, () => { paused = true; env.onPaused?.(true); });
    on(E.RESUMED, () => { paused = false; env.onPaused?.(false); });
    // The runner reports how the last ad ended; the ones before it are reported here.
    const ended = (name) => (e) => {
      const pod = e.getAd?.()?.getAdPodInfo?.();
      if (pod && pod.getAdPosition() < pod.getTotalAds()) env.onEvent?.(name);
      else skipped = name === 'skip';
    };
    on(E.COMPLETE, ended('complete'));
    on(E.SKIPPED, ended('skip'));
    on(E.CONTENT_RESUME_REQUESTED, finish);
    on(E.ALL_ADS_COMPLETED, finish);
  }

  (async () => {
    if (!env.consent) throw fail('no consent for network ads', 900);
    if (!ad.tagUrl || !isSafeUrl(ad.tagUrl)) throw fail('the ad has no tag URL', 900);
    const sdk = await loadIma();
    if (over) return;
    if (env.lang) sdk.settings?.setLocale?.(env.lang);
    sdk.settings?.setDisableCustomPlaybackForIOS10Plus?.(true); // the ad plays inline in its own element on iPhones too
    display = new sdk.AdDisplayContainer(box);
    display.initialize();
    loader = new sdk.AdsLoader(display);
    loader.addEventListener(sdk.AdErrorEvent.Type.AD_ERROR, (e) => stop(imaError(e)));
    loader.addEventListener(sdk.AdsManagerLoadedEvent.Type.ADS_MANAGER_LOADED, (e) => {
      if (over) return;
      try {
        const settings = new sdk.AdsRenderingSettings();
        settings.loadVideoTimeout = Number(ad.timeout ?? IMA_TIMEOUT);
        manager = e.getAdsManager({ currentTime: 0, duration: -1 }, settings);
        wire(sdk);
        const [w, h] = size();
        manager.init(w, h, sdk.ViewMode?.NORMAL);
        manager.setVolume(muted ? 0 : 1);
        if (typeof ResizeObserver !== 'undefined') {
          observer = new ResizeObserver(() => { if (!over) manager.resize(...size(), sdk.ViewMode?.NORMAL); });
          observer.observe(mount);
        }
        manager.start();
      } catch (x) { stop(x); }
    });
    const request = new sdk.AdsRequest();
    request.adTagUrl = expandMacros(ad.tagUrl);
    [request.linearAdSlotWidth, request.linearAdSlotHeight] = size();
    [request.nonLinearAdSlotWidth, request.nonLinearAdSlotHeight] = size();
    request.setAdWillAutoPlay?.(!!env.autoplayed);
    request.setAdWillPlayMuted?.(muted);
    loader.requestAds(request);
  })().catch(stop);

  return {
    ready, done, ownUi: true,
    get duration() { return duration; },
    get time() { const left = started ? manager?.getRemainingTime?.() ?? -1 : -1; return left >= 0 ? Math.max(0, duration - left) : 0; },
    pause() { if (!paused) manager?.pause(); },
    resume() { if (paused) manager?.resume(); },
    skip() { if (manager?.getAdSkippableState?.()) manager.skip(); },
    setMuted(m) { muted = !!m; manager?.setVolume(muted ? 0 : 1); },
    dispose() {
      over = true;
      clearTimeout(timer);
      observer?.disconnect();
      manager?.destroy();
      loader?.destroy();
      display?.destroy();
      box.remove();
    },
  };
}
