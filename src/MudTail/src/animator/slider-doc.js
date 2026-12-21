// MudTail Animator: the page-slider document (`mudtail-page-slider` v1). Pure data and pure functions.
//
//   { type, version, id, name, direction: 'auto'|'ltr'|'rtl', hold, background, views?,
//     slides: [ { id, kind: 'simple',   title, text, image: {src, alt}, href, background }
//             | { id, kind: 'designed', name, scene }                 an embedded animator scene (its own timeline)
//             | { id, kind: 'post',     postId }                      resolved to 'simple' with resolveSlides()
//             | { id, kind: 'query',    query, limit } ] }            resolved to many 'simple' slides
//
// `sliderToScene(doc)` turns a document whose slides are all simple / designed into a normal animator scene in
// slides mode, so the one player plays everything. Post and query slides need data, so the host (Blazor / the
// Content Designer) calls `resolveSlides(doc, items)` first.

import { createScene, createLayer, createClip, addLayer, sceneDuration, uid, DEFAULT_VIEWS } from './scene.js';
import { isSafeUrl } from './sanitize.js';

export const SLIDER_TYPE = 'mudtail-page-slider';
export const SLIDER_VERSION = 1;
export const SLIDE_KINDS = ['simple', 'designed', 'post', 'query'];
const SLIDE_SECONDS = 4;
const escText = (v) => String(v ?? '').replace(/[&<>]/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;' }[c]));
const escAttr = (v) => escText(v).replace(/"/g, '&quot;');

export function createSlider({ name = 'Slider', direction = 'auto', hold = 6, background = '#0f172a' } = {}) {
  return { type: SLIDER_TYPE, version: SLIDER_VERSION, id: uid('slider'), name, direction, hold, background, slides: [] };
}

export function createSlide(kind = 'simple', fields = {}) {
  if (!SLIDE_KINDS.includes(kind)) throw new Error(`[MudTail Animator] unknown slide kind "${kind}"`);
  return { id: uid('slide'), kind, ...fields };
}

/** A list of problems (empty = fine). Never throws, so an editor can show them all. */
export function validateSlider(doc) {
  const out = [];
  if (!doc || doc.type !== SLIDER_TYPE) return ['not a mudtail-page-slider document'];
  if (doc.version !== SLIDER_VERSION) out.push(`unsupported version ${doc.version}`);
  if (!Array.isArray(doc.slides) || !doc.slides.length) out.push('the slider has no slides');
  const seen = new Set();
  (doc.slides ?? []).forEach((s, i) => {
    const at = `slide ${i + 1}`;
    if (!SLIDE_KINDS.includes(s?.kind)) return out.push(`${at}: unknown kind "${s?.kind}"`);
    if (s.id) { if (seen.has(s.id)) out.push(`${at}: duplicate id`); seen.add(s.id); }
    if (s.kind === 'simple' && !(s.title || s.text || s.image?.src)) out.push(`${at}: empty`);
    if (s.kind === 'simple' && s.image?.src && !isSafeUrl(s.image.src)) out.push(`${at}: unsafe image address`);
    if (s.kind === 'simple' && s.href && !isSafeUrl(s.href)) out.push(`${at}: unsafe link address`);
    if (s.kind === 'designed' && !s.scene?.layers) out.push(`${at}: no scene`);
    if (s.kind === 'post' && !s.postId) out.push(`${at}: no post`);
    if (s.kind === 'query' && !s.query) out.push(`${at}: no query`);
  });
  return out;
}

/**
 * Replaces post / query slides with simple ones. `items` maps a postId to {title, text, image, href} and
 * `items.__query(slide)` (optional) returns an array of such objects for a query slide.
 */
export function resolveSlides(doc, items = {}) {
  const slides = [];
  for (const s of doc.slides) {
    if (s.kind === 'post') { const it = items[s.postId]; if (it) slides.push(createSlide('simple', { ...it, sourceId: s.postId })); }
    else if (s.kind === 'query') {
      const list = (typeof items.__query === 'function' ? items.__query(s) : items[s.id]) ?? [];
      for (const it of list.slice(0, s.limit ?? 5)) slides.push(createSlide('simple', { ...it }));
    } else slides.push(s);
  }
  return { ...doc, slides };
}

/** The scene for a document whose slides are simple / designed. Unresolved post / query slides are skipped. */
export function sliderToScene(doc, { views = DEFAULT_VIEWS } = {}) {
  const scene = createScene({ name: doc.name, views, settings: { mode: 'slides', slideHold: doc.hold ?? 0, background: doc.background, controls: true, direction: doc.direction ?? 'auto' } });
  const base = scene.views[0];
  let t = 0;
  for (const s of doc.slides) {
    if (s.kind === 'designed' && s.scene) {
      const len = Math.max(SLIDE_SECONDS, sceneDuration(s.scene));
      scene.labels.push({ id: uid('label'), name: s.name || s.scene.name || `Slide ${scene.labels.length + 1}`, time: t });
      const assetIds = new Map();
      for (const a of s.scene.assets ?? []) { const copy = { ...a, id: uid('asset') }; assetIds.set(a.id, copy.id); scene.assets.push(copy); }
      const idMap = new Map((s.scene.layers ?? []).map((l) => [l.id, uid(l.kind)]));
      for (const l of s.scene.layers ?? []) {
        const copy = structuredClone(l);
        copy.id = idMap.get(l.id);
        copy.parentId = l.parentId ? idMap.get(l.parentId) ?? null : null;
        if (copy.props?.assetId) copy.props.assetId = assetIds.get(copy.props.assetId) ?? copy.props.assetId;
        for (const c of copy.clips ?? []) { c.id = uid('clip'); c.start += t; }
        scene.layers.push(copy);
      }
      t += len;
      continue;
    }
    if (s.kind !== 'simple') continue;
    scene.labels.push({ id: uid('label'), name: s.title || `Slide ${scene.labels.length + 1}`, time: t });
    const at = (kind, props, name) => {
      const layer = addLayer(scene, createLayer(kind, props, { name, view: base }));
      layer.clips.push(createClip('tween', { start: t + 0.1, duration: 0.6, from: { opacity: 0, y: 24 }, to: { opacity: 1, y: 0 } }));
      return layer;
    };
    if (s.background) addLayer(scene, createLayer('shape', { shape: 'rect', x: 0, y: 0, width: base.width, height: base.height, background: s.background }, { name: 'Background' })).clips.push(createClip('tween', { start: t, duration: 0.01, from: { opacity: 0 }, to: { opacity: 1 } }));
    if (s.image?.src && isSafeUrl(s.image.src)) at('image', { src: s.image.src, alt: s.image.alt ?? '', x: 0, y: 0, width: base.width, height: base.height, fit: 'cover' }, 'Image');
    if (s.title) at('text', { text: s.title, fontSize: 64, fontWeight: 700, x: 80, y: Math.round(base.height * 0.55), width: base.width - 160, height: 90, color: '#ffffff' }, 'Title');
    if (s.href && isSafeUrl(s.href) && s.linkText) at('html', { x: 80, y: Math.round(base.height * 0.55) + 190, width: 280, height: 56, html: `<a href="${escAttr(s.href)}" style="display:flex;align-items:center;justify-content:center;height:100%;border-radius:999px;background:#fff;color:#111827;font:600 18px/1 system-ui,sans-serif;text-decoration:none">${escText(s.linkText)}</a>` }, 'Link');
    if (s.text) at('text', { text: s.text, fontSize: 28, x: 80, y: Math.round(base.height * 0.55) + 100, width: base.width - 160, height: 80, color: '#e2e8f0' }, 'Text');
    t += SLIDE_SECONDS;
  }
  scene.settings.duration = Math.max(t, 1);
  return scene;
}
