// MudTail Video: the player. One <video playsinline> for the content, an ad layer above it (a sibling, never inside
// the video element), MudTail-styled controls, captions in our own box, keyboard, RTL, and the ad scheduler wired in.
//
//   createVideoPlayer(host, options, emit, deps) → handle
//
// options:
//   src          URL | { src, type } | [ … ]  (MP4/WebM, HLS .m3u8, DASH .mpd: see sources.js)
//   poster, title, captions: [{ src, srclang, label, default }]
//   adPlan | adPlanSrc   the ad plan (object) or a URL that serves it (the Ads Server's plan endpoint)
//   autoplay     'none' (default) | 'muted' (lazy: starts muted once half the player is on screen) | 'sound'
//   lazy         true (default): the source is attached only when the player nears the viewport
//   reportUrl, consent: { ads }   first-party reporting and the consent gate (see ads/tracking.js: only the counts of
//                our own ads pass it); ad-network ads (type 'ima') also play only with consent.ads
//   tracking     false in previews: no beacons, no reports, a placeholder instead of ad-network ads
//   policy       overrides the plan's policy block (the editor's preview uses this)
//   loop, controls (default true), startAt (seconds)
// Events (emit): ready, play, pause, ended, error, ad ({ event, breakId, adId, … }), state.

import { createScheduler } from './ad-schedule.js';
import { attachSource, pickSource } from './sources.js';
import { createTracker } from './ads/tracking.js';
import { loadIma } from './ads/ima.js';
import { runLinearBreak, showOverlay } from './ads/runner.js';

const ICONS = {
  play: '<path d="M7 4.5v15l12.5-7.5z" fill="currentColor" stroke="none"/>',
  pause: '<rect x="6" y="4.5" width="4" height="15" rx="1" fill="currentColor" stroke="none"/><rect x="14" y="4.5" width="4" height="15" rx="1" fill="currentColor" stroke="none"/>',
  volume: '<path d="M4 9.5h4l5-4v13l-5-4H4z"/><path d="M16.5 8.5a5 5 0 0 1 0 7M19 6a8.5 8.5 0 0 1 0 12"/>',
  muted: '<path d="M4 9.5h4l5-4v13l-5-4H4z"/><path d="m17 9.5 5 5m0-5-5 5"/>',
  cc: '<rect x="3" y="5.5" width="18" height="13" rx="2"/><path d="M10.5 10.5a2 2 0 1 0 0 3M16.5 10.5a2 2 0 1 0 0 3"/>',
  fullscreen: '<path d="M4 9V4h5M15 4h5v5M20 15v5h-5M9 20H4v-5"/>',
  exitFullscreen: '<path d="M9 4v5H4M20 9h-5V4M15 20v-5h5M4 15h5v5"/>',
};
const svg = (name) => `<svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">${ICONS[name]}</svg>`;

/** Clock text for a number of seconds: 1:05, 1:02:03 (digits in the page's numerals). */
export function formatClock(seconds, num = (n) => String(n)) {
  if (!Number.isFinite(seconds)) return '';
  const v = Math.max(0, Math.floor(seconds));
  const h = Math.floor(v / 3600), m = Math.floor((v % 3600) / 60), s = v % 60;
  const two = (n) => (n < 10 ? num(0) : '') + num(n);
  return h ? `${num(h)}:${two(m)}:${two(s)}` : `${num(m)}:${two(s)}`;
}

async function loadPlan(options) {
  if (options.adPlan) return typeof options.adPlan === 'string' ? JSON.parse(options.adPlan) : options.adPlan;
  if (!options.adPlanSrc) return null;
  const res = await fetch(options.adPlanSrc, { credentials: 'same-origin', headers: { Accept: 'application/json' } });
  if (res.status === 204 || res.status === 404) return null;
  if (!res.ok) throw new Error(`ad plan ${res.status}`);
  return res.json();
}

export function createVideoPlayer(host, options = {}, emit = () => {}, deps = {}) {
  const t = deps.t ?? ((k, p, d) => (d ?? k).replace(/\{(\w+)\}/g, (_, n) => p?.[n] ?? ''));
  const num = deps.formatNumber ? (n) => deps.formatNumber(n, { useGrouping: false }) : (n) => String(n);
  const opts = { autoplay: 'none', lazy: true, controls: true, tracking: true, ...options };
  const disposers = [];
  const on = (el, type, fn, o) => { el.addEventListener(type, fn, o); disposers.push(() => el.removeEventListener(type, fn, o)); };

  // ───── DOM ─────
  const root = document.createElement('div');
  root.className = 'mud-video';
  root.setAttribute('role', 'group');
  root.setAttribute('aria-label', opts.title ? t('video.labelTitled', { title: opts.title }, 'Video: {title}') : t('video.label', {}, 'Video player'));
  root.tabIndex = 0;
  root.innerHTML = `
    <div class="mud-video__frame">
      <video class="mud-video__media" playsinline preload="metadata"></video>
      <div class="mud-video__captions" aria-hidden="true"></div>
      <div class="mud-video__overlays"></div>
      <div class="mud-video__ad" role="region" hidden></div>
      <button type="button" class="mud-video__big-play">${svg('play')}</button>
      <div class="mud-video__spinner" hidden></div>
    </div>
    <div class="mud-video__controls" role="toolbar">
      <button type="button" class="mud-video__btn" data-act="play">${svg('play')}</button>
      <span class="mud-video__time"><span data-cur>0:00</span><span class="mud-video__sep"> / </span><span data-dur></span></span>
      <span class="mud-video__live-badge" hidden></span>
      <div class="mud-video__progress"><input type="range" min="0" max="1000" step="1" value="0" class="mud-video__seek"><div class="mud-video__markers" aria-hidden="true"></div></div>
      <button type="button" class="mud-video__btn" data-act="mute">${svg('volume')}</button>
      <button type="button" class="mud-video__btn" data-act="cc" hidden aria-pressed="false">${svg('cc')}</button>
      <button type="button" class="mud-video__btn" data-act="fs">${svg('fullscreen')}</button>
    </div>
    <div class="mud-video__sr" aria-live="polite"></div>`;
  host.append(root);
  const $ = (s) => root.querySelector(s);
  const video = $('.mud-video__media');
  const layer = $('.mud-video__ad');
  const overlays = $('.mud-video__overlays');
  const capBox = $('.mud-video__captions');
  const seekBar = $('.mud-video__seek');
  const markers = $('.mud-video__markers');
  const controls = $('.mud-video__controls');
  const bigPlay = $('.mud-video__big-play');
  const sr = $('.mud-video__sr');
  const btn = (act) => controls.querySelector(`[data-act="${act}"]`);
  if (!opts.controls) controls.hidden = true;
  if (opts.poster) video.poster = opts.poster;
  if (opts.loop) video.loop = true;
  layer.setAttribute('aria-label', t('video.ad.region', {}, 'Advertisement'));
  bigPlay.setAttribute('aria-label', t('video.play', {}, 'Play'));
  btn('mute').setAttribute('aria-label', t('video.mute', {}, 'Mute'));
  btn('cc').setAttribute('aria-label', t('video.captions', {}, 'Captions'));
  btn('fs').setAttribute('aria-label', t('video.fullscreen', {}, 'Full screen'));
  seekBar.setAttribute('aria-label', t('video.seek', {}, 'Seek'));
  controls.setAttribute('aria-label', t('video.controls', {}, 'Video controls'));

  const announce = (text) => { sr.textContent = ''; setTimeout(() => { sr.textContent = text; }, 30); };

  // ───── state ─────
  let adapter = null;
  let sourceAttached = false;
  let sched = null;
  let plan = null;
  let ad = null; // the running linear break's controller
  let adQueue = Promise.resolve();
  let started = false; // pre-rolls handled, content allowed to play
  let userActed = opts.autoplay === 'sound';
  let autoStarted = false;
  let wantPlay = false;
  let disposed = false;
  let consent = { ads: false, ...(opts.consent ?? {}) };
  const live = () => !Number.isFinite(video.duration) && video.duration > 0;
  const overlayHandles = new Map();
  const tracker = createTracker({ reportUrl: opts.reportUrl, consent, enabled: opts.tracking !== false, video: opts.videoId ?? null });
  disposers.push(() => tracker.dispose());

  const env = {
    get policy() { return sched?.policy; },
    t, emit, announce,
    track: (event, info) => tracker.track(event, info),
    muted: () => video.muted,
    focusInside: () => root.contains(document.activeElement),
    network: () => ({ consent: !!consent.ads, preview: opts.tracking === false, autoplayed: autoStarted && !userActed, lang: root.closest('[lang]')?.lang || undefined }),
    onPauseChange: () => syncPlayButton(),
  };

  // ───── ad plan ─────
  const planReady = loadPlan(opts).then((p) => {
    plan = p;
    sched = p ? createScheduler(p, { duration: video.duration, ...(opts.policy ?? {}) }) : null;
    drawMarkers(); // plan errors are reported once the duration is known (loadedmetadata): before that, every
                   // post-roll looks like a post-roll in a live stream
  }, (e) => { emit('error', { code: 'adPlan', message: e.message }); });

  function drawMarkers() {
    markers.replaceChildren();
    if (!sched || !Number.isFinite(video.duration) || !video.duration) return;
    for (const b of sched.breaks) {
      if (b.position !== 'mid' || sched.isDone(b.id)) continue;
      const m = document.createElement('span');
      m.className = `mud-video__marker${b.kind === 'overlay' ? ' is-overlay' : ''}`;
      m.style.insetInlineStart = `${(b.at / video.duration) * 100}%`;
      markers.append(m);
    }
  }

  // ───── linear breaks ─────
  function playBreaks(list) {
    if (!list.length) return adQueue;
    adQueue = adQueue.then(async () => {
      for (const b of list) {
        if (disposed || sched?.isDone(b.id)) continue;
        const resumeAfter = !video.paused || wantPlay;
        video.pause();
        root.classList.add('is-ad');
        seekBar.disabled = true;
        ad = runLinearBreak(b, layer, env);
        syncPlayButton();
        await ad.done;
        ad = null;
        sched?.played(b.id);
        root.classList.remove('is-ad');
        seekBar.disabled = false;
        drawMarkers();
        if (resumeAfter && !disposed && b.position !== 'post') { announce(t('video.resumes', {}, 'Video resumes')); await safePlay(); }
        syncPlayButton();
      }
    });
    return adQueue;
  }

  /** Google's SDK takes seconds on a first visit, so it is fetched before the break, once an ad needs it and may use it. */
  function warmUpNetwork() {
    if (!sourceAttached || !consent.ads || opts.tracking === false) return;
    planReady.then(() => {
      if (!disposed && sched?.breaks.some((b) => b.ads?.some((a) => a.type === 'ima'))) loadIma().catch(() => {}); // the break reports it
    });
  }

  // ───── playback ─────
  async function ensureSource() {
    if (sourceAttached) return;
    sourceAttached = true;
    warmUpNetwork();
    const source = pickSource(opts.src, (type) => video.canPlayType(type) !== '');
    if (!source) { emit('error', { code: 'source', message: 'no source' }); return; }
    try {
      adapter = await attachSource(video, source, { onError: (e) => emit('error', e) });
      if (opts.startAt) video.currentTime = Number(opts.startAt);
    } catch (e) { emit('error', { code: 'source', message: e.message }); }
  }

  async function safePlay() {
    try { await video.play(); return true; }
    catch {
      if (!video.muted && !userActed) { video.muted = true; syncMute(); try { await video.play(); return true; } catch { /* blocked */ } }
      return false;
    }
  }

  async function play() {
    wantPlay = true;
    if (ad) { ad.resume(); syncPlayButton(); return; }
    await ensureSource();
    await planReady;
    if (!started) {
      started = true;
      if (sched) await playBreaks(sched.start());
      if (disposed) return;
    }
    await safePlay();
  }

  function pause() {
    wantPlay = false;
    if (ad) { ad.pause(); syncPlayButton(); return; }
    video.pause();
  }

  const toggle = () => ((ad ? ad.paused : video.paused) ? play() : pause());

  function seek(time) {
    if (ad || !Number.isFinite(video.duration)) return;
    video.currentTime = Math.max(0, Math.min(video.duration, time));
  }

  function setMuted(m) {
    video.muted = !!m;
    ad?.setMuted(video.muted);
    syncMute();
  }

  // ───── captions ─────
  let activeTrack = null;
  for (const c of opts.captions ?? []) {
    const tr = document.createElement('track');
    tr.kind = c.kind ?? 'captions';
    tr.src = c.src;
    if (c.srclang) tr.srclang = c.srclang;
    tr.label = c.label ?? c.srclang ?? 'Captions';
    if (c.default) tr.default = true;
    video.append(tr);
  }
  const textTracks = () => Array.from(video.textTracks ?? []).filter((x) => x.kind === 'captions' || x.kind === 'subtitles');
  function showCaptions(on) {
    for (const tr of textTracks()) tr.mode = 'hidden';
    activeTrack = on ? (textTracks().find((x) => x.language === document.documentElement.lang) ?? textTracks()[0] ?? null) : null;
    btn('cc').setAttribute('aria-pressed', String(!!activeTrack));
    renderCue();
  }
  function renderCue() {
    const cues = activeTrack?.activeCues ? Array.from(activeTrack.activeCues) : [];
    capBox.replaceChildren(...cues.map((c) => { const s = document.createElement('span'); s.textContent = c.text; return s; }));
    capBox.hidden = !cues.length;
  }
  if ((opts.captions ?? []).length) {
    btn('cc').hidden = false;
    on(video.textTracks, 'addtrack', (e) => on(e.track, 'cuechange', renderCue));
    queueMicrotask(() => { for (const tr of textTracks()) on(tr, 'cuechange', renderCue); showCaptions((opts.captions ?? []).some((c) => c.default)); });
  }

  // ───── UI sync ─────
  function syncPlayButton() {
    const playing = ad ? !ad.paused : !video.paused;
    const b = btn('play');
    b.innerHTML = svg(playing ? 'pause' : 'play');
    b.setAttribute('aria-label', playing ? t('video.pause', {}, 'Pause') : t('video.play', {}, 'Play'));
    root.classList.toggle('is-playing', playing);
    bigPlay.hidden = playing || started;
  }
  function syncMute() {
    const b = btn('mute');
    b.innerHTML = svg(video.muted ? 'muted' : 'volume');
    b.setAttribute('aria-label', video.muted ? t('video.unmute', {}, 'Unmute') : t('video.mute', {}, 'Mute'));
  }
  function syncTime() {
    $('[data-cur]').textContent = formatClock(video.currentTime, num);
    if (live()) return;
    $('[data-dur]').textContent = formatClock(video.duration, num);
    if (!seekBar.matches(':active') && video.duration) seekBar.value = String(Math.round((video.currentTime / video.duration) * 1000));
    seekBar.setAttribute('aria-valuetext', `${formatClock(video.currentTime, num)} / ${formatClock(video.duration, num)}`);
  }
  syncMute();
  syncPlayButton();

  // ───── events ─────
  on(video, 'loadedmetadata', async () => {
    await planReady;
    if (live()) {
      root.classList.add('is-live');
      const b = $('.mud-video__live-badge'); b.hidden = false; b.textContent = t('video.live', {}, 'Live');
      $('.mud-video__sep').hidden = true;
    }
    sched?.setDuration(video.duration);
    if (sched?.errors.length) emit('error', { code: 'adPlan', errors: sched.errors });
    drawMarkers();
    syncTime();
    emit('ready', { duration: video.duration, live: live() });
  });
  on(video, 'timeupdate', () => {
    syncTime();
    if (!sched || video.seeking || ad) return;
    const due = sched.update(video.currentTime);
    applyOverlays(due);
    if (due.linear.length) playBreaks(due.linear);
  });
  on(video, 'seeked', () => {
    if (!sched || ad) return;
    const due = sched.update(video.currentTime, { seeking: true });
    applyOverlays(due);
    if (due.linear.length) playBreaks(due.linear);
  });
  on(video, 'play', () => {
    if (!started && !ad) { video.pause(); play(); return; } // a native play() (autoplay, media keys) still gets its pre-roll
    syncPlayButton(); emit('play', { time: video.currentTime });
  });
  on(video, 'pause', () => { syncPlayButton(); if (!ad) emit('pause', { time: video.currentTime }); });
  on(video, 'waiting', () => { $('.mud-video__spinner').hidden = false; });
  on(video, 'playing', () => { $('.mud-video__spinner').hidden = true; });
  on(video, 'volumechange', syncMute);
  on(video, 'error', () => emit('error', { code: 'media', message: video.error?.message || `media error ${video.error?.code ?? ''}`.trim() }));
  on(video, 'ended', async () => {
    if (sched) await playBreaks(sched.ended());
    syncPlayButton();
    emit('ended', {});
  });

  function applyOverlays(due) {
    for (const id of due.overlaysOff) { overlayHandles.get(id)?.hide(); overlayHandles.delete(id); }
    for (const b of due.overlaysOn) {
      overlayHandles.set(b.id, showOverlay(b, overlays, { ...env, onClosed: () => { overlayHandles.delete(b.id); sched?.played(b.id); drawMarkers(); } }));
    }
  }

  const acted = () => { userActed = true; };
  on(bigPlay, 'click', () => { acted(); play(); });
  on(btn('play'), 'click', () => { acted(); toggle(); });
  on(btn('mute'), 'click', () => { acted(); setMuted(!video.muted); });
  on(btn('cc'), 'click', () => showCaptions(!activeTrack));
  on(btn('fs'), 'click', () => toggleFullscreen());
  on(video, 'click', () => { acted(); toggle(); });
  on(seekBar, 'input', () => { if (Number.isFinite(video.duration)) seek((Number(seekBar.value) / 1000) * video.duration); });
  on(document, 'fullscreenchange', () => {
    const fs = document.fullscreenElement === root;
    btn('fs').innerHTML = svg(fs ? 'exitFullscreen' : 'fullscreen');
    btn('fs').setAttribute('aria-label', fs ? t('video.exitFullscreen', {}, 'Exit full screen') : t('video.fullscreen', {}, 'Full screen'));
  });
  function toggleFullscreen() {
    if (document.fullscreenElement === root) document.exitFullscreen?.();
    else root.requestFullscreen?.().catch(() => {});
  }

  // Keyboard (design §7): Space/K, ←/→ ±5 s (swapped in RTL), J/L ±10 s, M, C, F, Home/End.
  on(root, 'keydown', (e) => {
    if (e.target.closest('input, textarea, select, iframe') && e.target !== seekBar) return;
    if (e.ctrlKey || e.metaKey || e.altKey) return;
    const rtl = getComputedStyle(root).direction === 'rtl';
    const k = e.key.length === 1 ? e.key.toLowerCase() : e.key;
    const step = (s) => { if (!ad) seek(video.currentTime + s); };
    const map = {
      ' ': () => { if (e.target.tagName === 'BUTTON') return false; acted(); toggle(); },
      k: () => { acted(); toggle(); },
      ArrowLeft: () => step(rtl ? 5 : -5), ArrowRight: () => step(rtl ? -5 : 5),
      j: () => step(-10), l: () => step(10),
      m: () => { acted(); setMuted(!video.muted); },
      c: () => { if (!btn('cc').hidden) showCaptions(!activeTrack); },
      f: () => toggleFullscreen(),
      Home: () => step(-Infinity), End: () => { if (!ad && Number.isFinite(video.duration)) seek(video.duration - 0.1); },
    };
    if (e.target === seekBar && /^Arrow|Home|End/.test(k)) return; // the range handles its own keys
    const fn = map[k];
    if (fn && fn() !== false) e.preventDefault();
  });

  // ───── lazy loading and muted autoplay ─────
  let io = null;
  if (typeof IntersectionObserver !== 'undefined') {
    io = new IntersectionObserver((entries) => {
      for (const en of entries) {
        if (en.isIntersecting) ensureSource();
        if (opts.autoplay === 'muted' && !userActed) {
          if (en.intersectionRatio >= 0.5 && !autoStarted) { autoStarted = true; video.muted = true; syncMute(); play(); }
          else if (en.intersectionRatio < 0.5 && autoStarted && !video.paused) { autoStarted = false; pause(); }
        }
      }
    }, { rootMargin: '200px 0px', threshold: [0, 0.5] });
    io.observe(root);
    disposers.push(() => io.disconnect());
  }
  if (!opts.lazy || !io) ensureSource();
  if (opts.autoplay === 'sound') play();

  // ───── handle ─────
  const handle = {
    play: () => { acted(); return play(); },
    pause,
    toggle,
    seek,
    mute: (m = true) => setMuted(m),
    skipAd: () => ad?.skip(),
    /** Plays a linear break now (the live operator's "Go to break", or the editor's preview of one break). */
    playBreak: (brk) => playBreaks([{ position: 'mid', kind: 'linear', at: video.currentTime, ...brk, id: brk.id ?? `adhoc-${Date.now()}` }]),
    setConsent: (c) => { consent = { ...consent, ...c }; tracker.setConsent(consent); warmUpNetwork(); },
    async setSource({ src, adPlan = null, adPlanSrc = null, poster } = {}) {
      ad?.dispose(); ad = null;
      for (const h of overlayHandles.values()) h.hide();
      overlayHandles.clear();
      adapter?.dispose(); adapter = null; sourceAttached = false; started = false;
      opts.src = src ?? opts.src; opts.adPlan = adPlan; opts.adPlanSrc = adPlanSrc;
      if (poster !== undefined) video.poster = poster ?? '';
      plan = await loadPlan(opts).catch(() => null);
      sched = plan ? createScheduler(plan, { ...(opts.policy ?? {}) }) : null;
      await ensureSource();
    },
    getState: () => ({ time: video.currentTime, duration: video.duration, paused: ad ? ad.paused : video.paused, muted: video.muted, inAd: !!ad, breakId: null, live: live() }),
    get element() { return root; },
    get video() { return video; },
    get plan() { return plan; },
    dispose() {
      disposed = true;
      ad?.dispose();
      for (const h of overlayHandles.values()) h.hide();
      for (const d of disposers.splice(0)) d();
      adapter?.dispose();
      root.remove();
    },
  };
  return handle;
}
