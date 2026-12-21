// MudTail Video editor: plan editing as pure functions (every change returns a new plan), validation and undo/redo.
// The editor UI only calls these, so the rules are tested without a DOM.

import { AD_PLAN_TYPE, AD_PLAN_VERSION, DEFAULT_POLICY, parseOffset, resolvePlan } from '../ad-schedule.js';
import { isSafeUrl } from '../ads/tracking.js';
import { skipOffset } from '../ads/runner.js';

export const AD_TYPES = Object.freeze(['image', 'gif', 'video', 'html', 'ima']);
export const OVERLAY_PLACES = Object.freeze(['bottom', 'top', 'start', 'end', 'corner-end']);
export const OVERLAY_SIZES = Object.freeze(['banner', 'square']);

const clone = (x) => (typeof structuredClone === 'function' ? structuredClone(x) : JSON.parse(JSON.stringify(x)));

export function emptyPlan() {
  return { type: AD_PLAN_TYPE, version: AD_PLAN_VERSION, breaks: [] };
}

/** Reads a plan (object or JSON text) into the editor's shape: always type, version and a breaks array. */
export function normalizePlan(input) {
  const p = typeof input === 'string' ? JSON.parse(input) : clone(input ?? {});
  return { ...emptyPlan(), ...p, breaks: Array.isArray(p.breaks) ? p.breaks : [] };
}

function nextId(plan, prefix) {
  const ids = new Set(plan.breaks.map((b) => b.id));
  let i = 1;
  while (ids.has(`${prefix}${i}`)) i++;
  return `${prefix}${i}`;
}

/** Adds a break. slot: 'pre' | 'mid' | 'post' | 'overlay'; at: seconds (mid and overlay). → { plan, id } */
export function addBreak(plan, slot, at = 0) {
  const p = clone(plan);
  const round = (s) => Math.round(Math.max(0, s) * 10) / 10;
  const b = slot === 'pre' ? { id: nextId(p, 'pre'), offset: 'start', ads: [] }
    : slot === 'post' ? { id: nextId(p, 'post'), offset: 'end', ads: [] }
    : slot === 'overlay' ? { id: nextId(p, 'ovl'), kind: 'overlay', offset: round(at), duration: 10, place: 'bottom', size: 'banner', ads: [] }
    : { id: nextId(p, 'mid'), offset: round(at), ads: [] };
  p.breaks.push(b);
  return { plan: p, id: b.id };
}

export function updateBreak(plan, id, patch) {
  const p = clone(plan);
  const b = p.breaks.find((x) => x.id === id);
  if (!b) return plan;
  if (patch.id !== undefined && patch.id !== id && p.breaks.some((x) => x.id === patch.id)) throw new Error(`the id "${patch.id}" is already used`);
  Object.assign(b, patch);
  for (const [k, v] of Object.entries(patch)) if (v === undefined) delete b[k];
  return p;
}

export function removeBreak(plan, id) {
  const p = clone(plan);
  p.breaks = p.breaks.filter((b) => b.id !== id);
  return p;
}

export function addAd(plan, breakId, ad = { type: 'image', src: '', alt: '', duration: 5 }) {
  const p = clone(plan);
  const b = p.breaks.find((x) => x.id === breakId);
  if (!b) return plan;
  const ids = new Set(p.breaks.flatMap((x) => x.ads.map((a) => a.id)));
  let i = 1;
  while (ids.has(`ad${i}`)) i++;
  b.ads.push({ id: `ad${i}`, ...ad });
  return p;
}

export function updateAd(plan, breakId, index, patch) {
  const p = clone(plan);
  const a = p.breaks.find((x) => x.id === breakId)?.ads[index];
  if (!a) return plan;
  Object.assign(a, patch);
  for (const [k, v] of Object.entries(patch)) if (v === undefined) delete a[k];
  return p;
}

export function removeAd(plan, breakId, index) {
  const p = clone(plan);
  const b = p.breaks.find((x) => x.id === breakId);
  if (b) b.ads.splice(index, 1);
  return p;
}

export function moveAd(plan, breakId, from, to) {
  const p = clone(plan);
  const ads = p.breaks.find((x) => x.id === breakId)?.ads;
  if (!ads || to < 0 || to >= ads.length) return plan;
  const [a] = ads.splice(from, 1);
  ads.splice(to, 0, a);
  return p;
}

/** The slot a break is in, for the UI: 'pre' | 'mid' | 'post' | 'overlay'. */
export function slotOf(b) {
  if (b.kind === 'overlay') return 'overlay';
  const at = parseOffset(b.offset ?? 'start');
  return at === 'start' ? 'pre' : at === 'end' ? 'post' : 'mid';
}

/**
 * Everything wrong with a plan, as [{ breakId, adIndex?, message }]. Saving is blocked while there are any.
 * Covers resolvePlan's checks plus the editor's: alt text on images and GIFs, a source on every ad, safe click URLs,
 * the non-skippable limit, overlays only with image/GIF/HTML, and the pod length.
 */
export function validatePlan(plan, duration = NaN, policy = {}) {
  const pol = { ...DEFAULT_POLICY, ...(plan.policy ?? {}), ...policy };
  const problems = [];
  const { errors } = resolvePlan({ ...plan, breaks: plan.breaks.filter((b) => b.ads?.length) }, duration);
  for (const e of errors) problems.push({ breakId: /^break "([^"]+)"/.exec(e)?.[1] ?? null, message: e });
  for (const b of plan.breaks) {
    if (!b.ads?.length) { problems.push({ breakId: b.id, message: `break "${b.id}": add at least one ad` }); continue; }
    let pod = 0;
    b.ads.forEach((a, i) => {
      const at = (m) => problems.push({ breakId: b.id, adIndex: i, message: `break "${b.id}", ad ${i + 1}: ${m}` });
      if (!AD_TYPES.includes(a.type)) at(`type "${a.type}" is not supported (${AD_TYPES.join(', ')})`);
      const hasSource = a.type === 'video' ? (a.sources?.length || a.src) : a.type === 'html' ? (a.html || a.src) : a.type === 'ima' ? a.tagUrl : a.src;
      if (!hasSource) at('it has no source');
      if ((a.type === 'image' || a.type === 'gif') && !String(a.alt ?? '').trim()) at('alt text is required for images and GIFs');
      if (a.clickUrl && !isSafeUrl(a.clickUrl)) at('the click URL must be http or https');
      if (a.type === 'ima' && a.tagUrl && !isSafeUrl(a.tagUrl)) at('the tag URL must be http or https');
      if (a.fallbackOnly && i === 0) at('a fallback ad needs an ad before it');
      const len = Number(a.duration ?? 0);
      if (a.type !== 'video' && a.type !== 'ima' && !(len > 0)) at('it needs a duration in seconds');
      if (skipOffset(a, pol) === null && len > pol.maxNonSkippable) at(`a non-skippable ad can be at most ${pol.maxNonSkippable} s`);
      if (b.kind === 'overlay' && (a.type === 'video' || a.type === 'ima')) at('overlays show images, GIFs or HTML, not video');
      if (!a.fallbackOnly) pod += len;
    });
    if (b.kind !== 'overlay' && pod > pol.maxPodLength) problems.push({ breakId: b.id, message: `break "${b.id}": its ads add up to ${pod} s, more than the ${pol.maxPodLength} s pod limit` });
  }
  return problems;
}

/** Undo/redo over immutable plans. */
export function createHistory(initial, limit = 100) {
  let past = [];
  let future = [];
  let present = initial;
  let saved = initial;
  return {
    get value() { return present; },
    get canUndo() { return past.length > 0; },
    get canRedo() { return future.length > 0; },
    get dirty() { return present !== saved; },
    set(next) { if (next === present) return; past.push(present); if (past.length > limit) past.shift(); present = next; future = []; },
    replace(next) { present = next; },
    undo() { if (!past.length) return present; future.push(present); present = past.pop(); return present; },
    redo() { if (!future.length) return present; past.push(present); present = future.pop(); return present; },
    reset(next) { past = []; future = []; present = next; saved = next; },
    markSaved() { saved = present; },
  };
}
