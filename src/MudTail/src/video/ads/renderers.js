// MudTail Video: one renderer per creative type. Each draws into a mount inside the ad layer and returns
//   { ready: Promise (first frame shown), done: Promise (natural end), pause(), resume(), time, duration, dispose() }
// `ready` rejects on a load error or timeout, so the runner can count the ad as failed and move on.

import { isSafeUrl } from './tracking.js';
import { ima } from './ima.js';

export const MEDIA_TIMEOUT = 5000;

const reduceMotion = () => typeof matchMedia !== 'undefined' && matchMedia('(prefers-reduced-motion: reduce)').matches;

function withTimeout(promise, ms, signal) {
  return new Promise((resolve, reject) => {
    const id = setTimeout(() => reject(Object.assign(new Error('timeout'), { code: 402 })), ms);
    signal?.addEventListener('abort', () => { clearTimeout(id); reject(new Error('aborted')); }, { once: true });
    promise.then((v) => { clearTimeout(id); resolve(v); }, (e) => { clearTimeout(id); reject(e); });
  });
}

/** A pausable countdown: done resolves after `seconds` of unpaused time. */
function createTimer(seconds) {
  let elapsed = 0, startedAt = null, id = null, resolveDone;
  const done = new Promise((r) => { resolveDone = r; });
  const now = () => (typeof performance !== 'undefined' ? performance.now() : Date.now());
  const arm = () => { id = setTimeout(() => { elapsed = seconds; startedAt = null; resolveDone(); }, Math.max(0, (seconds - elapsed) * 1000)); };
  return {
    done,
    start() { if (startedAt !== null || elapsed >= seconds) return; startedAt = now(); arm(); },
    pause() { if (startedAt === null) return; clearTimeout(id); elapsed += (now() - startedAt) / 1000; startedAt = null; },
    get time() { return Math.min(seconds, elapsed + (startedAt !== null ? (now() - startedAt) / 1000 : 0)); },
    dispose() { clearTimeout(id); },
  };
}

function still(ad, mount, signal, { gif = false } = {}) {
  const img = document.createElement('img');
  img.className = 'mud-video__creative';
  img.decoding = 'async';
  img.alt = ad.alt ?? '';
  img.style.objectFit = ad.fit ?? 'contain';
  const src = gif && reduceMotion() && ad.poster ? ad.poster : ad.src;
  const timer = createTimer(Number(ad.duration ?? 5));
  const loaded = new Promise((resolve, reject) => {
    img.onload = () => resolve();
    img.onerror = () => reject(Object.assign(new Error(`could not load ${src}`), { code: 403 }));
  });
  img.src = src;
  mount.append(img);
  const ready = withTimeout(loaded, ad.timeout ?? MEDIA_TIMEOUT, signal).then(() => timer.start());
  return {
    ready, done: timer.done, duration: Number(ad.duration ?? 5),
    get time() { return timer.time; },
    pause: () => timer.pause(), resume: () => timer.start(),
    dispose: () => { timer.dispose(); img.remove(); },
  };
}

/** A GIF, or its lighter animated alternative (ad.srcVideo: an MP4/WebM loop) when given and motion is allowed. */
function gif(ad, mount, signal, env) {
  if (ad.srcVideo && !reduceMotion()) return video({ ...ad, sources: [{ src: ad.srcVideo }], loop: true }, mount, signal, { ...env, muted: true });
  return still(ad, mount, signal, { gif: true });
}

function video(ad, mount, signal, { muted = true, onQuartile = null } = {}) {
  const v = document.createElement('video');
  v.className = 'mud-video__creative';
  v.playsInline = true;
  v.setAttribute('playsinline', '');
  v.muted = muted;
  v.preload = 'auto';
  if (ad.poster) v.poster = ad.poster;
  for (const s of ad.sources ?? (ad.src ? [{ src: ad.src }] : [])) {
    const el = document.createElement('source');
    el.src = s.src; if (s.type) el.type = s.type;
    v.append(el);
  }
  mount.append(v);
  const loop = !!ad.loop;
  const timer = loop ? createTimer(Number(ad.duration ?? 5)) : null;
  const fired = new Set();
  v.addEventListener('timeupdate', () => {
    if (!v.duration || loop) return;
    const p = v.currentTime / v.duration;
    for (const [name, at] of [['firstQuartile', 0.25], ['midpoint', 0.5], ['thirdQuartile', 0.75]]) {
      if (p >= at && !fired.has(name)) { fired.add(name); onQuartile?.(name); }
    }
  });
  if (loop) v.loop = true;
  const playing = new Promise((resolve, reject) => {
    v.addEventListener('playing', () => resolve(), { once: true });
    v.addEventListener('error', () => reject(Object.assign(new Error('ad video failed'), { code: 405 })), { once: true });
    v.querySelector('source:last-of-type')?.addEventListener('error', () => reject(Object.assign(new Error('ad video failed'), { code: 401 })), { once: true });
  });
  const ended = loop ? timer.done : new Promise((resolve) => v.addEventListener('ended', () => resolve(), { once: true }));
  v.play().catch(() => { v.muted = true; return v.play(); }).catch(() => {});
  const ready = withTimeout(playing, ad.timeout ?? MEDIA_TIMEOUT, signal).then(() => timer?.start());
  return {
    ready, done: ended, el: v,
    get duration() { return loop ? Number(ad.duration ?? 5) : (Number.isFinite(v.duration) ? v.duration : Number(ad.duration ?? 0)); },
    get time() { return loop ? timer.time : v.currentTime; },
    pause: () => { v.pause(); timer?.pause(); },
    resume: () => { v.play().catch(() => {}); timer?.start(); },
    setMuted: (m) => { v.muted = m; },
    dispose: () => { timer?.dispose(); v.pause(); v.removeAttribute('src'); v.replaceChildren(); v.load(); v.remove(); },
  };
}

/** A sponsor card: sanitised HTML (srcdoc) or a URL, always in a sandboxed iframe without same-origin access. */
function html(ad, mount, signal) {
  const f = document.createElement('iframe');
  f.className = 'mud-video__creative mud-video__creative--html';
  f.setAttribute('sandbox', 'allow-scripts allow-popups allow-popups-to-escape-sandbox');
  f.setAttribute('referrerpolicy', 'no-referrer');
  f.title = ad.alt ?? ad.advertiser ?? 'Advertisement';
  const timer = createTimer(Number(ad.duration ?? 10));
  const loaded = new Promise((resolve) => f.addEventListener('load', () => resolve(), { once: true }));
  if (ad.html) f.srcdoc = String(ad.html);
  else if (ad.src && isSafeUrl(ad.src)) f.src = ad.src;
  mount.append(f);
  const ready = withTimeout(loaded, ad.timeout ?? MEDIA_TIMEOUT, signal).then(() => timer.start());
  return {
    ready, done: timer.done, duration: Number(ad.duration ?? 10),
    get time() { return timer.time; },
    pause: () => timer.pause(), resume: () => timer.start(),
    dispose: () => { timer.dispose(); f.remove(); },
  };
}

export const RENDERERS = { image: still, gif, video, html, ima };

/** Renders one creative. Unknown types reject, so the runner skips them. */
export function renderAd(ad, mount, signal, env = {}) {
  const r = RENDERERS[ad?.type];
  if (!r) {
    return { ready: Promise.reject(Object.assign(new Error(`ad type "${ad?.type}" is not supported`), { code: 200 })), done: new Promise(() => {}), duration: 0, time: 0, pause() {}, resume() {}, dispose() {} };
  }
  return r(ad, mount, signal, env);
}
