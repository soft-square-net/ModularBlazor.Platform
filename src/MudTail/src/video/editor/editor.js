// MudTail Video: the ad-break editor. Loads a video, shows a timeline with the breaks, lets an editor add, drag and
// delete breaks, fill each break's pod in an inspector, preview the result in the real player, and save the plan.
// It does not cut or encode video.
//
//   createVideoAdEditor(host, options, emit, deps) → handle
//
// options: { video (URL), poster, plan (object | JSON), policy (the Ads Server's settings, for validation),
//            title, mediaPicker: true (show "Pick from library": emits pickmedia, answered by completePick) }
// Events: change ({ plan, dirty }), save ({ plan, json }), pickmedia ({ requestId, breakId, adIndex, accept }),
//         error. Handle: getPlan, getPlanJson, setPlan, setVideo, save, undo, redo, isDirty, select, completePick,
//         preview, dispose.

import { createVideoPlayer, formatClock } from '../player.js';
import { parseOffset } from '../ad-schedule.js';
import { attachSource } from '../sources.js';
import {
  AD_TYPES, OVERLAY_PLACES, OVERLAY_SIZES, emptyPlan, normalizePlan, addBreak, updateBreak, removeBreak,
  addAd, updateAd, removeAd, moveAd, slotOf, validatePlan, createHistory,
} from './model.js';

const SLOT_NAMES = { pre: 'Pre-roll', mid: 'Mid-roll', post: 'Post-roll', overlay: 'Overlay' };

const esc = (s) => String(s ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));

/** "1:35", "95", "50%", "start", "end" → the plan's offset value (seconds as a number when it is a time). */
function readOffset(text) {
  const s = String(text).trim();
  if (s === 'start' || s === 'end' || s.endsWith('%')) return s;
  const v = parseOffset(s);
  return typeof v === 'number' ? Math.round(v * 10) / 10 : s;
}

export function createVideoAdEditor(host, options = {}, emit = () => {}, deps = {}) {
  const t = deps.t ?? ((k, p, d) => (d ?? k).replace(/\{(\w+)\}/g, (_, n) => p?.[n] ?? ''));
  const L = (key, def, p = {}) => t(`video.editor.${key}`, p, def);
  const history = createHistory(options.plan ? normalizePlan(options.plan) : emptyPlan());
  const policy = options.policy ?? {};
  let selected = history.value.breaks[0]?.id ?? null;
  let duration = NaN;
  let videoUrl = options.video ?? '';
  let previewPlayer = null;
  let adapter = null; // HLS/DASH through the same adapters as the player
  let pickSeq = 0;
  const pending = new Map(); // requestId → { breakId, adIndex }
  const disposers = [];
  const on = (el, type, fn, o) => { el.addEventListener(type, fn, o); disposers.push(() => el.removeEventListener(type, fn, o)); };

  const root = document.createElement('div');
  root.className = 'mud-vedit';
  root.innerHTML = `
    <div class="mud-vedit__bar" role="toolbar">
      <strong class="mud-vedit__title"></strong>
      <label class="mud-vedit__url"><span>${esc(L('video', 'Video'))}</span><input type="url" data-f="url" placeholder="https://…/video.mp4"></label>
      <button type="button" class="mud-vedit__btn" data-act="load">${esc(L('load', 'Load'))}</button>
      <span class="mud-vedit__spacer"></span>
      <span class="mud-vedit__dirty" hidden>${esc(L('unsaved', 'Unsaved changes'))}</span>
      <button type="button" class="mud-vedit__btn" data-act="undo">${esc(L('undo', 'Undo'))}</button>
      <button type="button" class="mud-vedit__btn" data-act="redo">${esc(L('redo', 'Redo'))}</button>
      <button type="button" class="mud-vedit__btn" data-act="preview">${esc(L('preview', 'Preview'))}</button>
      <button type="button" class="mud-vedit__btn is-primary" data-act="save">${esc(L('save', 'Save'))}</button>
    </div>
    <div class="mud-vedit__main">
      <div class="mud-vedit__center">
        <video class="mud-vedit__video" controls playsinline preload="metadata"></video>
        <div class="mud-vedit__add">
          <button type="button" class="mud-vedit__btn" data-add="pre">${esc(L('addPre', '+ Pre-roll'))}</button>
          <button type="button" class="mud-vedit__btn" data-add="mid">${esc(L('addMid', '+ Mid-roll at playhead'))}</button>
          <button type="button" class="mud-vedit__btn" data-add="overlay">${esc(L('addOverlay', '+ Overlay at playhead'))}</button>
          <button type="button" class="mud-vedit__btn" data-add="post">${esc(L('addPost', '+ Post-roll'))}</button>
        </div>
        <div class="mud-vedit__timeline" aria-label="${esc(L('timeline', 'Ad breaks timeline'))}">
          <div class="mud-vedit__ruler"></div>
          <div class="mud-vedit__track"></div>
          <div class="mud-vedit__playhead"></div>
        </div>
        <ul class="mud-vedit__problems" aria-live="polite"></ul>
      </div>
      <aside class="mud-vedit__inspector" aria-label="${esc(L('inspector', 'Break settings'))}"></aside>
    </div>
    <div class="mud-vedit__preview" hidden>
      <div class="mud-vedit__preview-box" role="dialog" aria-modal="true" aria-label="${esc(L('preview', 'Preview'))}">
        <div class="mud-vedit__preview-head"><strong>${esc(L('previewTitle', 'Preview (no tracking)'))}</strong><button type="button" class="mud-vedit__btn" data-act="closePreview">${esc(L('close', 'Close'))}</button></div>
        <div class="mud-vedit__preview-host"></div>
      </div>
    </div>`;
  host.append(root);
  const $ = (s) => root.querySelector(s);
  const vid = $('.mud-vedit__video');
  const track = $('.mud-vedit__track');
  const ruler = $('.mud-vedit__ruler');
  const playhead = $('.mud-vedit__playhead');
  const inspector = $('.mud-vedit__inspector');
  const problemsEl = $('.mud-vedit__problems');
  $('.mud-vedit__title').textContent = options.title ?? L('title', 'Video ad breaks');
  if (options.poster) vid.poster = options.poster;

  // ───── changes ─────
  const plan = () => history.value;
  function commit(next, { select = selected } = {}) {
    history.set(next);
    selected = select;
    render();
    emit('change', { plan: plan(), dirty: history.dirty });
  }
  const tryCommit = (fn) => { try { commit(fn()); } catch (e) { emit('error', { message: e.message }); problemsEl.replaceChildren(Object.assign(document.createElement('li'), { textContent: e.message })); } };

  function setVideo(url) {
    videoUrl = url ?? '';
    $('[data-f="url"]').value = videoUrl;
    duration = NaN;
    adapter?.dispose(); adapter = null;
    if (videoUrl) attachSource(vid, videoUrl, { onError: (e) => emit('error', e) }).then((a) => { adapter = a; }, (e) => emit('error', { message: e.message }));
    else vid.removeAttribute('src');
    render();
  }

  // ───── render ─────
  function render() {
    root.querySelector('[data-act="undo"]').disabled = !history.canUndo;
    root.querySelector('[data-act="redo"]').disabled = !history.canRedo;
    $('.mud-vedit__dirty').hidden = !history.dirty;
    renderTimeline();
    renderInspector();
    renderProblems();
  }

  function renderTimeline() {
    track.replaceChildren();
    ruler.replaceChildren();
    const d = Number.isFinite(duration) && duration > 0 ? duration : null;
    if (d) {
      const room = Math.max(2, Math.floor((track.clientWidth || 600) / 56)); // ~56 px per label
      const step = [5, 10, 15, 30, 60, 120, 300, 600, 900, 1800, 3600].find((x) => d / x <= room) ?? 3600;
      for (let s = 0; s <= d; s += step) {
        const tick = document.createElement('span');
        tick.className = 'mud-vedit__tick';
        tick.style.insetInlineStart = `${(s / d) * 100}%`;
        tick.textContent = formatClock(s);
        ruler.append(tick);
      }
    }
    for (const b of plan().breaks) {
      const slot = slotOf(b);
      const at = parseOffset(b.offset ?? 'start', d ?? NaN);
      const pos = at === 'start' ? 0 : at === 'end' ? 100 : d && typeof at === 'number' ? (at / d) * 100 : null;
      const el = document.createElement('button');
      el.type = 'button';
      el.className = `mud-vedit__break is-${slot}${b.id === selected ? ' is-selected' : ''}`;
      el.dataset.id = b.id;
      el.textContent = b.id;
      el.title = `${b.id} · ${L(`slot.${slot}`, SLOT_NAMES[slot])} · ${b.ads.length} ${L('ads', 'ad(s)')}`;
      el.setAttribute('aria-pressed', String(b.id === selected));
      if (pos === null) el.classList.add('is-unplaced');
      else el.style.insetInlineStart = `${pos}%`;
      if (slot === 'overlay' && d) el.style.inlineSize = `${Math.max(1, (Number(b.duration ?? 10) / d) * 100)}%`;
      track.append(el);
    }
    syncPlayhead();
  }

  function syncPlayhead() {
    const d = duration;
    playhead.hidden = !(Number.isFinite(d) && d > 0);
    if (!playhead.hidden) playhead.style.insetInlineStart = `${(vid.currentTime / d) * 100}%`;
  }

  function field(label, html) { return `<label class="mud-vedit__field"><span>${esc(label)}</span>${html}</label>`; }
  function input(name, value, type = 'text', extra = '') { return `<input data-f="${name}" type="${type}" value="${esc(value)}" ${extra}>`; }
  function select(name, value, values, labels = {}) {
    return `<select data-f="${name}">${values.map((v) => `<option value="${esc(v)}"${String(v) === String(value) ? ' selected' : ''}>${esc(labels[v] ?? v)}</option>`).join('')}</select>`;
  }

  /** The fields of an ad we show ourselves; a Google ad has only its tag (Google decides the rest). */
  function ownAdFields(a, slot, skipMode) {
    return `${field(L('src', a.type === 'html' ? 'or URL' : 'Source URL'), input('a.src', a.type === 'video' ? (a.sources?.[0]?.src ?? a.src ?? '') : (a.src ?? ''), 'url'))}
      ${options.mediaPicker ? `<button type="button" class="mud-vedit__btn" data-act="pick">${esc(L('pick', 'Pick from library…'))}</button>` : ''}
      ${a.type === 'image' || a.type === 'gif' ? field(L('alt', 'Alt text (required)'), input('a.alt', a.alt ?? '')) : ''}
      ${a.type === 'gif' ? field(L('poster', 'Still frame (reduced motion)'), input('a.poster', a.poster ?? '', 'url')) : ''}
      ${a.type !== 'video' ? field(L('adDuration', 'Duration (s)'), input('a.duration', a.duration ?? 5, 'number', 'min="1" step="1"')) : ''}
      ${slot !== 'overlay' ? field(L('skip', 'Skippable'), select('a.skipMode', skipMode, ['policy', 'custom', 'never'], { policy: L('skipPolicy', 'Site setting'), custom: L('skipCustom', 'After…'), never: L('skipNever', 'Not skippable') }))
        + (skipMode === 'custom' ? field(L('skipAfter', 'Skip after (s)'), input('a.skipAfter', a.skipAfter ?? 5, 'number', 'min="0" step="1"')) : '') : ''}
      ${field(L('clickUrl', 'Click-through URL'), input('a.clickUrl', a.clickUrl ?? '', 'url'))}
      ${field(L('advertiser', 'Advertiser'), input('a.advertiser', a.advertiser ?? ''))}
      ${field(L('label', 'Label (blank: "Ad")'), input('a.label', a.label ?? ''))}`;
  }

  function renderInspector() {
    const b = plan().breaks.find((x) => x.id === selected);
    if (!b) {
      inspector.innerHTML = `<p class="mud-vedit__empty">${esc(L('empty', 'Add a break with the buttons under the video, or select one on the timeline.'))}</p>`;
      return;
    }
    const slot = slotOf(b);
    const offsetText = typeof b.offset === 'number' ? formatClock(b.offset) + (b.offset % 1 ? String(b.offset % 1).slice(1, 3) : '') : (b.offset ?? 'start');
    let html = `<div class="mud-vedit__section"><h3>${esc(L(`slot.${slot}`, SLOT_NAMES[slot]))}</h3>
      ${field(L('id', 'Id'), input('b.id', b.id))}
      ${slot === 'mid' || slot === 'overlay' ? field(L('offset', 'Time (m:ss, seconds or %)'), input('b.offset', offsetText)) : ''}
      ${slot === 'overlay' ? field(L('duration', 'Shown for (s)'), input('b.duration', b.duration ?? 10, 'number', 'min="1" step="1"'))
        + field(L('place', 'Place'), select('b.place', b.place ?? 'bottom', OVERLAY_PLACES))
        + field(L('size', 'Size'), select('b.size', b.size ?? 'banner', OVERLAY_SIZES)) : ''}
      <div class="mud-vedit__row"><button type="button" class="mud-vedit__btn" data-act="seekTo">${esc(L('seekTo', 'Go to'))}</button>
      <button type="button" class="mud-vedit__btn is-danger" data-act="deleteBreak">${esc(L('deleteBreak', 'Delete break'))}</button></div></div>
      <div class="mud-vedit__section"><h3>${esc(L('pod', 'Ads in this break'))}</h3><ol class="mud-vedit__ads">`;
    b.ads.forEach((a, i) => {
      const skipMode = Object.prototype.hasOwnProperty.call(a, 'skipAfter') ? (a.skipAfter == null ? 'never' : 'custom') : 'policy';
      html += `<li class="mud-vedit__ad" data-i="${i}">
        <div class="mud-vedit__row">${select('a.type', a.type, AD_TYPES, { image: L('type.image', 'Image'), gif: L('type.gif', 'GIF'), video: L('type.video', 'Video'), html: L('type.html', 'HTML card'), ima: L('type.ima', 'Google ad (IMA)') })}
          <button type="button" class="mud-vedit__icon" data-act="up" aria-label="${esc(L('moveUp', 'Move up'))}">↑</button>
          <button type="button" class="mud-vedit__icon" data-act="down" aria-label="${esc(L('moveDown', 'Move down'))}">↓</button>
          <button type="button" class="mud-vedit__icon" data-act="removeAd" aria-label="${esc(L('removeAd', 'Remove ad'))}">×</button></div>
        ${a.type === 'html' ? field(L('html', 'HTML (sandboxed)'), `<textarea data-f="a.html" rows="3">${esc(a.html ?? '')}</textarea>`) : ''}
        ${i > 0 && slot !== 'overlay' ? `<label class="mud-vedit__check"><input data-f="a.fallbackOnly" type="checkbox"${a.fallbackOnly ? ' checked' : ''}><span>${esc(L('fallbackOnly', 'Only if the ad before it could not be shown'))}</span></label>` : ''}
        ${a.type === 'ima' ? field(L('tagUrl', 'VAST tag URL'), input('a.tagUrl', a.tagUrl ?? '', 'url')) : ownAdFields(a, slot, skipMode)}
      </li>`;
    });
    html += `</ol><button type="button" class="mud-vedit__btn" data-act="addAd">${esc(L('addAd', '+ Add ad'))}</button></div>`;
    inspector.innerHTML = html;
  }

  function renderProblems() {
    const problems = validatePlan(plan(), duration, policy);
    problemsEl.replaceChildren(...problems.map((p) => {
      const li = document.createElement('li');
      li.textContent = p.message;
      if (p.breakId) { li.dataset.id = p.breakId; li.tabIndex = 0; }
      return li;
    }));
    $('[data-act="save"]').setAttribute('aria-disabled', String(problems.length > 0));
    for (const el of track.querySelectorAll('.mud-vedit__break')) el.classList.toggle('has-problem', problems.some((p) => p.breakId === el.dataset.id));
    return problems;
  }

  // ───── inspector edits ─────
  on(inspector, 'change', (e) => {
    const f = e.target.dataset.f;
    if (!f) return;
    const v = e.target.value;
    const b = plan().breaks.find((x) => x.id === selected);
    if (!b) return;
    if (f.startsWith('b.')) {
      const key = f.slice(2);
      const value = key === 'offset' ? readOffset(v) : key === 'duration' ? Number(v) : v.trim();
      if (key === 'id') { if (!value) return render(); tryCommit(() => updateBreak(plan(), b.id, { id: value })); selected = value; render(); return; }
      tryCommit(() => updateBreak(plan(), b.id, { [key]: value }));
      return;
    }
    const i = Number(e.target.closest('[data-i]')?.dataset.i);
    const a = b.ads[i];
    const key = f.slice(2);
    let patch;
    if (key === 'type') patch = v === 'video' ? { type: v, sources: a.src ? [{ src: a.src }] : [], src: undefined, alt: undefined, duration: undefined, tagUrl: undefined }
      // A Google ad keeps only its id and its place in the pod: a click URL or skip time of ours would mean nothing there.
      : v === 'ima' ? { ...Object.fromEntries(Object.keys(a).map((k) => [k, undefined])), id: a.id, type: v, ...(a.fallbackOnly ? { fallbackOnly: true } : {}) }
      : { tagUrl: undefined, type: v, duration: a.duration ?? 5, sources: undefined };
    else if (key === 'src') patch = a.type === 'video' ? { sources: v ? [{ src: v }] : [] } : { src: v || undefined };
    else if (key === 'duration' || key === 'skipAfter') patch = { [key]: Number(v) };
    else if (key === 'fallbackOnly') patch = { fallbackOnly: e.target.checked || undefined };
    else if (key === 'skipMode') patch = { skipAfter: v === 'policy' ? undefined : v === 'never' ? null : (a.skipAfter ?? 5) };
    else patch = { [key]: v || undefined };
    tryCommit(() => updateAd(plan(), b.id, i, patch));
  });

  on(inspector, 'click', (e) => {
    const act = e.target.closest('[data-act]')?.dataset.act;
    if (!act) return;
    const b = plan().breaks.find((x) => x.id === selected);
    if (!b) return;
    const i = Number(e.target.closest('[data-i]')?.dataset.i);
    if (act === 'addAd') commit(addAd(plan(), b.id, b.kind === 'overlay' ? { type: 'image', src: '', alt: '', duration: Number(b.duration ?? 10) } : undefined));
    else if (act === 'removeAd') commit(removeAd(plan(), b.id, i));
    else if (act === 'up') commit(moveAd(plan(), b.id, i, i - 1));
    else if (act === 'down') commit(moveAd(plan(), b.id, i, i + 1));
    else if (act === 'deleteBreak') commit(removeBreak(plan(), b.id), { select: null });
    else if (act === 'seekTo') { const at = parseOffset(b.offset ?? 'start', duration); vid.currentTime = at === 'start' ? 0 : at === 'end' ? duration : at ?? 0; }
    else if (act === 'pick') {
      const requestId = `pick-${++pickSeq}`;
      pending.set(requestId, { breakId: b.id, adIndex: i });
      const type = b.ads[i]?.type;
      emit('pickmedia', { requestId, breakId: b.id, adIndex: i, accept: type === 'video' ? 'video/*' : type === 'html' ? 'text/html' : 'image/*' });
    }
  });

  // ───── timeline: select and drag ─────
  let drag = null;
  on(track, 'pointerdown', (e) => {
    const el = e.target.closest('.mud-vedit__break');
    if (!el) return;
    selected = el.dataset.id;
    const b = plan().breaks.find((x) => x.id === selected);
    const slot = b && slotOf(b);
    render();
    if ((slot === 'mid' || slot === 'overlay') && Number.isFinite(duration)) {
      const elNow = track.querySelector(`[data-id="${CSS.escape(selected)}"]`);
      drag = { id: selected, moved: false, el: elNow };
      track.setPointerCapture(e.pointerId);
    }
  });
  const timeAt = (clientX) => {
    const r = track.getBoundingClientRect();
    const rtl = getComputedStyle(track).direction === 'rtl';
    const x = rtl ? r.right - clientX : clientX - r.left;
    return Math.max(0.1, Math.min(duration - 0.1, (x / r.width) * duration));
  };
  on(track, 'pointermove', (e) => {
    if (!drag) return;
    drag.moved = true;
    drag.at = Math.round(timeAt(e.clientX) * 10) / 10;
    if (drag.el) drag.el.style.insetInlineStart = `${(drag.at / duration) * 100}%`;
  });
  on(track, 'pointerup', () => {
    if (drag?.moved && drag.at !== undefined) tryCommit(() => updateBreak(plan(), drag.id, { offset: drag.at }));
    drag = null;
  });
  on(track, 'keydown', (e) => {
    const el = e.target.closest('.mud-vedit__break');
    if (!el || !['ArrowLeft', 'ArrowRight', 'Delete'].includes(e.key)) return;
    const b = plan().breaks.find((x) => x.id === el.dataset.id);
    if (e.key === 'Delete') { commit(removeBreak(plan(), b.id), { select: null }); return; }
    const slot = slotOf(b);
    if (slot !== 'mid' && slot !== 'overlay') return;
    const cur = parseOffset(b.offset, duration);
    if (typeof cur !== 'number') return;
    const rtl = getComputedStyle(track).direction === 'rtl';
    const dir = (e.key === 'ArrowRight') !== rtl ? 1 : -1;
    e.preventDefault();
    commit(updateBreak(plan(), b.id, { offset: Math.max(0.1, Math.round((cur + dir * (e.shiftKey ? 10 : 1)) * 10) / 10) }));
    track.querySelector(`[data-id="${CSS.escape(b.id)}"]`)?.focus();
  });
  on(problemsEl, 'click', (e) => { const id = e.target.dataset.id; if (id) { selected = id; render(); } });

  // ───── toolbar ─────
  on(root, 'click', (e) => {
    const add = e.target.closest('[data-add]')?.dataset.add;
    if (add) {
      if ((add === 'mid' || add === 'overlay') && !(Number.isFinite(duration) && duration > 0)) { emit('error', { message: L('needVideo', 'Load the video first, so the break has a time.') }); return; }
      const { plan: next, id } = addBreak(plan(), add, vid.currentTime || duration / 2);
      commit(next, { select: id });
      return;
    }
    const act = e.target.closest('.mud-vedit__bar [data-act], .mud-vedit__preview [data-act]')?.dataset.act;
    if (act === 'load') setVideo($('[data-f="url"]').value.trim());
    else if (act === 'undo') handle.undo();
    else if (act === 'redo') handle.redo();
    else if (act === 'save') handle.save();
    else if (act === 'preview') handle.preview();
    else if (act === 'closePreview') closePreview();
  });
  on(root, 'keydown', (e) => {
    if (!(e.ctrlKey || e.metaKey)) return;
    const k = e.key.toLowerCase();
    if (k === 'z' && !e.shiftKey) { e.preventDefault(); handle.undo(); }
    else if (k === 'y' || (k === 'z' && e.shiftKey)) { e.preventDefault(); handle.redo(); }
    else if (k === 's') { e.preventDefault(); handle.save(); }
  });
  on(vid, 'loadedmetadata', () => { duration = vid.duration; render(); });
  if (typeof ResizeObserver !== 'undefined') {
    let lastWidth = 0;
    const ro = new ResizeObserver(() => { const w = track.clientWidth; if (w !== lastWidth) { lastWidth = w; renderTimeline(); renderProblems(); } });
    ro.observe(track);
    disposers.push(() => ro.disconnect());
  }
  on(vid, 'timeupdate', syncPlayhead);
  on($('.mud-vedit__preview'), 'keydown', (e) => { if (e.key === 'Escape') closePreview(); });

  function closePreview() {
    previewPlayer?.dispose();
    previewPlayer = null;
    $('.mud-vedit__preview').hidden = true;
    $('[data-act="preview"]').focus();
  }

  const handle = {
    getPlan: () => normalizePlan(plan()),
    getPlanJson: (pretty = true) => JSON.stringify(plan(), null, pretty ? 2 : 0),
    setPlan(p) { history.reset(normalizePlan(p)); selected = plan().breaks[0]?.id ?? null; render(); },
    setVideo,
    isDirty: () => history.dirty,
    select(id) { selected = id; render(); },
    undo() { history.undo(); if (!plan().breaks.some((b) => b.id === selected)) selected = plan().breaks[0]?.id ?? null; render(); emit('change', { plan: plan(), dirty: history.dirty }); },
    redo() { history.redo(); render(); emit('change', { plan: plan(), dirty: history.dirty }); },
    /** Validates and emits save. Returns the problems (empty when it saved). */
    save() {
      const problems = renderProblems();
      if (problems.length) { problemsEl.querySelector('li')?.focus(); return problems; }
      const p = handle.getPlan();
      emit('save', { plan: p, json: JSON.stringify(p, null, 2) });
      history.markSaved();
      render();
      return [];
    },
    /** .NET's answer to a pickmedia event: media = { url, type?, alt?, poster?, duration? } (null = cancelled). */
    completePick(requestId, media) {
      const req = pending.get(requestId);
      pending.delete(requestId);
      if (!req || !media) return;
      const a = plan().breaks.find((b) => b.id === req.breakId)?.ads[req.adIndex];
      if (!a) return;
      const patch = a.type === 'video' ? { sources: [{ src: media.url, ...(media.type ? { type: media.type } : {}) }], ...(media.poster ? { poster: media.poster } : {}) } : { src: media.url };
      if (media.alt && (a.type === 'image' || a.type === 'gif') && !a.alt) patch.alt = media.alt;
      commit(updateAd(plan(), req.breakId, req.adIndex, patch));
    },
    /** Plays the plan in the real player, with tracking off. */
    preview() {
      if (!videoUrl) { emit('error', { message: L('needVideo', 'Load the video first, so the break has a time.') }); return; }
      $('.mud-vedit__preview').hidden = false;
      previewPlayer?.dispose();
      const p = handle.getPlan();
      p.breaks = p.breaks.filter((b) => b.ads.length);
      previewPlayer = createVideoPlayer($('.mud-vedit__preview-host'), { src: videoUrl, poster: options.poster, adPlan: p, policy, tracking: false, lazy: false, title: options.title }, (name, payload) => emit(`preview:${name}`, payload), deps);
      $('[data-act="closePreview"]').focus();
    },
    dispose() {
      previewPlayer?.dispose();
      for (const d of disposers.splice(0)) d();
      adapter?.dispose();
      root.remove();
    },
  };

  setVideo(videoUrl);
  return handle;
}
