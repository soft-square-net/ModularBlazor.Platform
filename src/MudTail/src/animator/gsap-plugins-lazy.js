// MudTail Animator: the GSAP plugins, loaded on demand (the player-only edition). Each plugin is its own chunk, so a page
// with a plain slider downloads Observer and Flip, not Draggable, MorphSVG, SplitText and the rest.
//
//   lazyPlugins(gsap)             the shared plugins object (filled as plugins load; what the effects receive as `plugins`)
//   ensurePlugins(gsap, names)    loads and registers the named plugins; resolves with the plugins object

/** name → loader. Names are the ones EFFECTS[type].plugin and plugin-needs.js use. */
export const LOADERS = Object.freeze({
  Observer: () => import('gsap/Observer').then((m) => ({ Observer: m.Observer })),
  Flip: () => import('gsap/Flip').then((m) => ({ Flip: m.Flip })),
  ScrollTrigger: () => import('gsap/ScrollTrigger').then((m) => ({ ScrollTrigger: m.ScrollTrigger })),
  ScrollToPlugin: () => import('gsap/ScrollToPlugin').then((m) => ({ ScrollToPlugin: m.ScrollToPlugin })),
  SplitText: () => import('gsap/SplitText').then((m) => ({ SplitText: m.SplitText })),
  TextPlugin: () => import('gsap/TextPlugin').then((m) => ({ TextPlugin: m.TextPlugin })),
  ScrambleTextPlugin: () => import('gsap/ScrambleTextPlugin').then((m) => ({ ScrambleTextPlugin: m.ScrambleTextPlugin })),
  MorphSVGPlugin: () => import('gsap/MorphSVGPlugin').then((m) => ({ MorphSVGPlugin: m.MorphSVGPlugin })),
  DrawSVGPlugin: () => import('gsap/DrawSVGPlugin').then((m) => ({ DrawSVGPlugin: m.DrawSVGPlugin })),
  MotionPathPlugin: () => import('gsap/MotionPathPlugin').then((m) => ({ MotionPathPlugin: m.MotionPathPlugin })),
  Draggable: () => import('gsap/Draggable').then((m) => ({ Draggable: m.Draggable })),
  InertiaPlugin: () => import('gsap/InertiaPlugin').then((m) => ({ InertiaPlugin: m.InertiaPlugin })),
  Physics2DPlugin: () => import('gsap/Physics2DPlugin').then((m) => ({ Physics2DPlugin: m.Physics2DPlugin })),
  PhysicsPropsPlugin: () => import('gsap/PhysicsPropsPlugin').then((m) => ({ PhysicsPropsPlugin: m.PhysicsPropsPlugin })),
  CustomEase: () => import('gsap/CustomEase').then((m) => ({ CustomEase: m.CustomEase })),
  CustomBounce: () => import('gsap/CustomBounce').then((m) => ({ CustomBounce: m.CustomBounce })),
  CustomWiggle: () => import('gsap/CustomWiggle').then((m) => ({ CustomWiggle: m.CustomWiggle })),
  EasePack: () => import('gsap/EasePack').then((m) => ({ RoughEase: m.RoughEase, SlowMo: m.SlowMo, ExpoScaleEase: m.ExpoScaleEase })),
});

// CustomBounce and CustomWiggle build on CustomEase.
const DEPENDS = Object.freeze({ CustomBounce: ['CustomEase'], CustomWiggle: ['CustomEase'] });

const registries = new WeakMap(); // gsap → { plugins, loaded: Set, pending: Map }

function registry(gsap) {
  let r = registries.get(gsap);
  if (!r) { r = { plugins: {}, loaded: new Set(), pending: new Map() }; registries.set(gsap, r); }
  return r;
}

export function lazyPlugins(gsap) {
  return registry(gsap).plugins;
}

/** Loads and registers `names` (unknown names are ignored with a warning). Safe to call again with the same names. */
export async function ensurePlugins(gsap, names = []) {
  const r = registry(gsap);
  const all = new Set();
  for (const n of names) { all.add(n); for (const d of DEPENDS[n] ?? []) all.add(d); }
  await Promise.all([...all].map((name) => {
    if (r.loaded.has(name)) return null;
    if (r.pending.has(name)) return r.pending.get(name);
    const load = LOADERS[name];
    if (!load) { console.warn(`[MudTail Animator] unknown GSAP plugin "${name}"`); return null; }
    const p = load().then((exports) => {
      gsap.registerPlugin(...Object.values(exports));
      Object.assign(r.plugins, exports);
      r.loaded.add(name);
      r.pending.delete(name);
    });
    r.pending.set(name, p);
    return p;
  }));
  return r.plugins;
}
