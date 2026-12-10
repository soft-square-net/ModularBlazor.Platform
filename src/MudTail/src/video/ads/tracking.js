// MudTail Video: ad event reporting. One event vocabulary (VAST's), three ways out (design doc §6):
//   1. emit('ad', …) to the page / OnMudEvent in .NET (always, done by the player)
//   2. beacons on the ad itself: ad.tracking = { impression: [url…], complete: [url…], click: [url…], … }
//   3. first-party reporting: options.reportUrl, batched, flushed every 10 s and on pagehide
// Beacons and reporting are both gated by consent: nothing leaves the page until consent.ads is true.

export const AD_EVENTS = Object.freeze([
  'breakStart', 'breakEnd', 'impression', 'start', 'firstQuartile', 'midpoint', 'thirdQuartile', 'complete',
  'skip', 'close', 'click', 'mute', 'unmute', 'pause', 'resume', 'error',
]);

/** Expands VAST macros in a beacon URL. */
export function expandMacros(url, { time = 0, errorCode = '' } = {}, now = Date.now(), random = Math.random) {
  const hms = (s) => {
    const v = Math.max(0, s);
    const h = Math.floor(v / 3600), m = Math.floor((v % 3600) / 60), sec = v % 60;
    return `${String(h).padStart(2, '0')}:${String(m).padStart(2, '0')}:${sec.toFixed(3).padStart(6, '0')}`;
  };
  return String(url)
    .replaceAll('[TIMESTAMP]', encodeURIComponent(new Date(now).toISOString()))
    .replaceAll('[CACHEBUSTING]', String(Math.floor(random() * 1e8)).padStart(8, '0'))
    .replaceAll('[ADPLAYHEAD]', encodeURIComponent(hms(time)))
    .replaceAll('[ERRORCODE]', String(errorCode));
}

/** True for http(s) URLs only: beacons and click-throughs never run javascript: or data: URLs. */
export function isSafeUrl(url) {
  try { const u = new URL(url, typeof location !== 'undefined' ? location.href : 'https://x.invalid/'); return u.protocol === 'https:' || u.protocol === 'http:'; }
  catch { return false; }
}

function send(url, body = null) {
  try {
    if (typeof navigator !== 'undefined' && navigator.sendBeacon && navigator.sendBeacon(url, body)) return;
  } catch { /* fall through */ }
  try { fetch(url, { method: body ? 'POST' : 'GET', body, keepalive: true, mode: body ? 'cors' : 'no-cors', credentials: 'omit' }).catch(() => {}); }
  catch { if (typeof Image !== 'undefined') new Image().src = url; }
}

/**
 * Creates the tracker for one player: track(event, { ad, brk, time, errorCode }) fires the ad's beacons and queues the
 * event for reportUrl. options: { reportUrl, consent: { ads }, enabled (false in the editor's preview), flushMs }.
 */
export function createTracker({ reportUrl = null, consent = { ads: false }, enabled = true, flushMs = 10_000, video = null } = {}) {
  let allowed = !!consent?.ads;
  let queue = [];
  const flush = () => {
    if (!queue.length || !reportUrl || !allowed || !enabled) { queue = []; return; }
    const batch = queue; queue = [];
    send(reportUrl, typeof Blob !== 'undefined' ? new Blob([JSON.stringify({ events: batch })], { type: 'application/json' }) : JSON.stringify({ events: batch }));
  };
  const timer = typeof setInterval !== 'undefined' ? setInterval(flush, flushMs) : null;
  const onHide = () => flush();
  if (typeof window !== 'undefined') window.addEventListener('pagehide', onHide);

  return {
    setConsent(c) { allowed = !!c?.ads; if (!allowed) queue = []; },
    get allowed() { return allowed && enabled; },
    track(event, { ad = null, brk = null, time = 0, errorCode = '' } = {}) {
      if (!enabled || !allowed) return;
      for (const url of ad?.tracking?.[event] ?? []) if (isSafeUrl(url)) send(expandMacros(url, { time, errorCode }));
      if (reportUrl) queue.push({ event, adId: ad?.id ?? null, breakId: brk?.id ?? null, position: brk?.position ?? null, video, time: Math.round(time * 10) / 10, at: Date.now() });
    },
    flush,
    dispose() { flush(); if (timer) clearInterval(timer); if (typeof window !== 'undefined') window.removeEventListener('pagehide', onHide); },
  };
}
