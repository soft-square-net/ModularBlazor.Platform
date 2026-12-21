// MudTail Video: plays ad breaks in the ad layer. A linear break plays its pod in order (content paused); an overlay
// shows one creative over the playing content until its window ends or the viewer closes it. Nothing here can stop
// the video for good: every creative has a load timeout, and a failed creative is skipped.

import { DEFAULT_POLICY } from '../ad-schedule.js';
import { isSafeUrl } from './tracking.js';
import { renderAd } from './renderers.js';

/** An ad's skip offset: its own skipAfter (null = not skippable) wins over the policy's. */
export function skipOffset(ad, policy = DEFAULT_POLICY) {
  if (ad && Object.prototype.hasOwnProperty.call(ad, 'skipAfter')) return ad.skipAfter == null ? null : Math.max(0, Number(ad.skipAfter));
  return policy.skipAfter == null ? null : Math.max(0, Number(policy.skipAfter));
}

/** Weighted pick between alternatives sharing a slot: ads with the same `slot` are rotated by `weight`. */
function rotate(ads, random) {
  const out = [];
  const groups = new Map();
  for (const ad of ads) {
    if (!ad?.slot) { out.push(ad); continue; }
    if (!groups.has(ad.slot)) { groups.set(ad.slot, []); out.push({ __slot: ad.slot }); }
    groups.get(ad.slot).push(ad);
  }
  return out.map((a) => {
    if (!a.__slot) return a;
    const list = groups.get(a.__slot);
    const total = list.reduce((s, x) => s + Math.max(0, Number(x.weight ?? 1)), 0);
    let r = random() * total;
    return list.find((x) => (r -= Math.max(0, Number(x.weight ?? 1))) < 0) ?? list[0];
  });
}

/**
 * Which ads of a break actually play, under the policy: out-of-flight ads are dropped, alternatives rotated,
 * non-skippable ads longer than maxNonSkippable refused, and the pod cut once it reaches maxPodLength. An ad marked
 * `fallbackOnly` stands in for the ad before it, so it adds nothing to the pod's length; when that ad was dropped,
 * the fallback takes its place.
 * Pure (dates and randomness injectable), so it is unit-tested. → { play: [{ ad, skipAfter }], dropped: [{ ad, reason }] }
 */
export function planPod(ads, policy = DEFAULT_POLICY, { now = Date.now(), random = Math.random } = {}) {
  const play = [];
  const dropped = [];
  let total = 0;
  let hasPrimary = false; // the last ad that is not a fallback made it into the pod
  for (const entry of rotate(ads ?? [], random)) {
    if (!entry) continue;
    const ad = entry.fallbackOnly && !hasPrimary ? { ...entry, fallbackOnly: false } : entry;
    if (!ad.fallbackOnly) hasPrimary = false;
    if (ad.startAt && Date.parse(ad.startAt) > now) { dropped.push({ ad, reason: 'flight' }); continue; }
    if (ad.endAt && Date.parse(ad.endAt) < now) { dropped.push({ ad, reason: 'flight' }); continue; }
    const skipAfter = skipOffset(ad, policy);
    const length = Number(ad.duration ?? 0);
    if (skipAfter === null && length > (policy.maxNonSkippable ?? Infinity)) { dropped.push({ ad, reason: 'nonSkippableTooLong' }); continue; }
    if (!ad.fallbackOnly && play.length && total + length > (policy.maxPodLength ?? Infinity)) { dropped.push({ ad, reason: 'podLength' }); continue; }
    if (!ad.fallbackOnly) { total += length; hasPrimary = true; }
    play.push({ ad, skipAfter });
  }
  return { play, dropped };
}

const fmt = (s) => { const v = Math.max(0, Math.ceil(s)); return `${Math.floor(v / 60)}:${String(v % 60).padStart(2, '0')}`; };

/**
 * Plays a linear break in `layer`. A `fallbackOnly` ad plays only when the ad before it could not be shown.
 * env: { policy, t, track(event, info), emit(name, payload), muted(), focusInside(), announce(text),
 * network() → { consent, preview, autoplayed, lang } for ad-network ads, onPauseChange() }. Returns a controller: { done (Promise → { skipped, errors }), pause, resume, skip,
 * setMuted, get paused, get index, dispose }.
 */
export function runLinearBreak(brk, layer, env) {
  const { policy = DEFAULT_POLICY, t, track, emit } = env;
  const { play } = planPod(brk.ads, policy);
  const abort = new AbortController();
  let current = null;
  let paused = false;
  let index = -1;
  let shown = false; // the last ad reached its first frame
  let number = 0; // the ad's number for the viewer; a fallback keeps the number of the ad it replaces
  const total = Math.max(1, play.filter((p) => !p.ad.fallbackOnly).length);
  let skippedAny = false;
  const errors = [];
  let skipNow = null;
  let tick = null;

  layer.hidden = false;
  layer.classList.add('is-linear');
  const stage = document.createElement('div');
  stage.className = 'mud-video__ad-stage';
  const bar = document.createElement('div');
  bar.className = 'mud-video__ad-bar';
  const badge = document.createElement('span');
  badge.className = 'mud-video__ad-badge';
  const visit = document.createElement('button');
  visit.type = 'button';
  visit.className = 'mud-video__ad-visit';
  visit.textContent = t('video.ad.visit', {}, 'Visit advertiser');
  const skip = document.createElement('button');
  skip.type = 'button';
  skip.className = 'mud-video__ad-skip';
  bar.append(badge, visit, skip);
  layer.replaceChildren(stage, bar);

  const info = (ad, extra = {}) => ({ ad, brk, time: current?.time ?? 0, ...extra });
  const report = (event, ad, extra = {}) => {
    track(event, info(ad, extra));
    emit('ad', { event, breakId: brk.id, position: brk.position, adId: ad?.id ?? null, index, count: play.length, time: current?.time ?? 0, ...extra });
  };

  const click = (ad) => {
    if (!ad?.clickUrl || !isSafeUrl(ad.clickUrl)) return;
    report('click', ad);
    window.open(ad.clickUrl, '_blank', 'noopener');
    if (!paused) controller.pause();
  };

  const updateBar = (ad, skipAfter) => {
    const left = Math.max(0, (current?.duration || 0) - (current?.time || 0));
    const label = ad?.label ?? t('video.ad.label', {}, 'Ad');
    badge.textContent = total > 1
      ? t('video.ad.ofCount', { label, n: number, count: total, time: fmt(left) }, '{label} {n} of {count} · {time}')
      : t('video.ad.single', { label, time: fmt(left) }, '{label} · {time}');
    if (skipAfter === null) { skip.hidden = true; return; }
    skip.hidden = false;
    const wait = skipAfter - (current?.time ?? 0);
    if (wait > 0) {
      skip.setAttribute('aria-disabled', 'true');
      skip.textContent = t('video.ad.skipIn', { n: Math.ceil(wait) }, 'Skip in {n}');
    } else {
      if (skip.getAttribute('aria-disabled') === 'true' && env.focusInside?.()) skip.focus();
      skip.setAttribute('aria-disabled', 'false');
      skip.textContent = t('video.ad.skip', {}, 'Skip ad');
    }
  };

  const playOne = async ({ ad, skipAfter }) => {
    shown = false;
    skip.setAttribute('aria-disabled', 'true');
    stage.replaceChildren();
    const mount = document.createElement('div');
    mount.className = 'mud-video__ad-mount';
    stage.append(mount);
    visit.hidden = !(ad.clickUrl && isSafeUrl(ad.clickUrl));
    visit.onclick = () => click(ad);
    mount.onclick = (e) => { if (e.target === mount || e.target.classList.contains('mud-video__creative')) click(ad); };
    current = renderAd(ad, mount, abort.signal, {
      t, ...env.network?.(), muted: env.muted?.() ?? true, onQuartile: (q) => report(q, ad), onEvent: (name) => report(name, ad),
      // An ad network's own controls pause and resume too (IMA pauses an ad when it is clicked).
      onPaused: (p) => { if (p === paused) return; paused = p; report(p ? 'pause' : 'resume', ad); env.onPauseChange?.(); },
    });
    bar.hidden = !!current.ownUi;
    let skipped = false;
    const skipped$ = new Promise((resolve) => { skipNow = () => { skipped = true; resolve(); }; });
    skip.onclick = () => { if (skip.getAttribute('aria-disabled') !== 'false') return; skipNow(); };
    try {
      await current.ready;
      shown = true;
      if (paused) current.pause();
      report('impression', ad);
      report('start', ad);
      env.announce?.(t('video.ad.announce', { n: Math.round(current.duration || 0) }, 'Advertisement, {n} seconds'));
      tick = setInterval(() => updateBar(ad, skipAfter), 250);
      updateBar(ad, skipAfter);
      const end = await Promise.race([current.done, skipped$, new Promise((_, rej) => abort.signal.addEventListener('abort', () => rej(new Error('aborted')), { once: true }))]);
      if (skipped || end?.skipped) { skippedAny = true; report('skip', ad); }
      else report('complete', ad);
    } catch (e) {
      if (abort.signal.aborted) throw e;
      errors.push({ adId: ad.id, message: e.message, code: e.code });
      report('error', ad, { errorCode: e.code ?? 900, message: e.message });
    } finally {
      clearInterval(tick);
      current.dispose();
      current = null;
    }
  };

  const done = (async () => {
    emit('ad', { event: 'breakStart', breakId: brk.id, position: brk.position, count: play.length });
    track('breakStart', { brk });
    try {
      for (index = 0; index < play.length; index++) {
        const { ad } = play[index];
        if (ad.fallbackOnly && shown) continue;
        if (!ad.fallbackOnly) number++;
        await playOne(play[index]);
      }
    } catch { /* aborted (disposed) */ }
    emit('ad', { event: 'breakEnd', breakId: brk.id, position: brk.position, skipped: skippedAny, errors: errors.length });
    track('breakEnd', { brk });
    layer.replaceChildren();
    layer.classList.remove('is-linear');
    layer.hidden = true;
    return { skipped: skippedAny, errors };
  })();

  const controller = {
    done,
    get index() { return index; },
    get count() { return play.length; },
    get paused() { return paused; },
    pause() { if (paused) return; paused = true; current?.pause(); if (current) report('pause', play[index]?.ad); },
    resume() { if (!paused) return; paused = false; current?.resume(); if (current) report('resume', play[index]?.ad); },
    skip() { if (current?.skip) current.skip(); else if (skip.getAttribute('aria-disabled') === 'false') skipNow?.(); },
    setMuted(m) { current?.setMuted?.(m); if (current) report(m ? 'mute' : 'unmute', play[index]?.ad); },
    dispose() { abort.abort(); clearInterval(tick); },
  };
  return controller;
}

/**
 * Shows an overlay break: its first playable creative (image, gif or html) at brk.position ('bottom' | 'top' |
 * 'start' | 'end' | 'corner-end') and brk.size ('banner' | 'square'). Always closable (× and Esc).
 * Returns { hide(), dispose() }; env.onClosed() runs when the viewer closes it.
 */
export function showOverlay(brk, host, env) {
  const { policy = DEFAULT_POLICY, t, track, emit } = env;
  const { play } = planPod(brk.ads, policy);
  const ad = play.map((p) => p.ad).find((a) => a.type !== 'video' && a.type !== 'ima') ?? null;
  if (!ad) { env.onClosed?.(); return { hide() {}, dispose() {} }; }
  const abort = new AbortController();
  const box = document.createElement('div');
  box.className = `mud-video__overlay is-${brk.place ?? 'bottom'} is-${brk.size ?? 'banner'}`;
  box.setAttribute('role', 'region');
  box.setAttribute('aria-label', t('video.ad.region', {}, 'Advertisement'));
  const label = document.createElement('span');
  label.className = 'mud-video__overlay-label';
  label.textContent = ad.label ?? t('video.ad.sponsored', {}, 'Sponsored');
  const mount = document.createElement('div');
  mount.className = 'mud-video__ad-mount';
  const close = document.createElement('button');
  close.type = 'button';
  close.className = 'mud-video__overlay-close';
  close.setAttribute('aria-label', t('video.ad.close', {}, 'Close ad'));
  close.textContent = '×';
  box.append(mount, label, close);
  host.append(box);
  const r = renderAd({ ...ad, duration: brk.end - brk.at }, mount, abort.signal, {});
  const say = (event, extra = {}) => { track(event, { ad, brk, ...extra }); emit('ad', { event, breakId: brk.id, position: 'overlay', adId: ad.id ?? null, ...extra }); };
  r.ready.then(() => say('impression'), (e) => { say('error', { errorCode: e.code ?? 900, message: e.message }); hide(); env.onClosed?.(); });
  mount.onclick = () => { if (ad.clickUrl && isSafeUrl(ad.clickUrl)) { say('click'); window.open(ad.clickUrl, '_blank', 'noopener'); } };
  const onKey = (e) => { if (e.key === 'Escape') { e.stopPropagation(); closeIt(); } };
  box.addEventListener('keydown', onKey);
  let gone = false;
  function hide() { if (gone) return; gone = true; abort.abort(); r.dispose(); box.remove(); }
  function closeIt() { say('close'); hide(); env.onClosed?.(); }
  close.onclick = closeIt;
  return { hide, dispose: hide };
}
