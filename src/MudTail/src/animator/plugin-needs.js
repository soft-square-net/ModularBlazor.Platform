// MudTail Animator: which GSAP plugins a scene needs. Pure (no DOM, no GSAP): the player-only build loads just these
// before it starts, instead of bundling all of them (about 66 KB gzipped for the full set).
//
//   scenePluginNames(scene, { view })  → string[]  names as registered in gsap-plugins-lazy.js (e.g. 'Observer', 'SplitText')

import { EFFECTS } from './effects.js';
import { sortedLabels } from './scene.js';

/** Ease kinds that need an ease plugin. */
const EASE_PLUGIN = Object.freeze({ bezier: 'CustomEase', custom: 'CustomEase', wiggle: 'CustomWiggle', bounce: 'CustomBounce', rough: 'EasePack', slow: 'EasePack', expoScale: 'EasePack' });

/** The plugins a scene's features use, sorted. Core GSAP is not a plugin and is never listed. */
export function scenePluginNames(scene) {
  const need = new Set();
  const s = scene.settings ?? {};
  const slides = s.mode === 'slides' && sortedLabels(scene).length > 0;
  const trigger = s.trigger ?? 'load';

  if (slides) need.add('Observer'); // swipe, wheel
  if (!slides && (trigger === 'scroll' || trigger === 'visible')) need.add('ScrollTrigger');
  if (s.flipOnViewChange !== false && (scene.views?.length ?? 0) > 1) need.add('Flip'); // smooth change between views

  for (const layer of scene.layers ?? []) {
    if (layer.draggable) { need.add('Draggable'); if (layer.draggable.inertia !== false) need.add('InertiaPlugin'); }
    for (const it of layer.interactions ?? []) if (it.action === 'scrollTo') need.add('ScrollToPlugin');
    for (const clip of layer.clips ?? []) {
      const plugin = EFFECTS[clip.type]?.plugin;
      if (plugin && plugin !== 'GSAP core') need.add(plugin);
      const ease = clip.ease;
      if (ease && typeof ease === 'object' && EASE_PLUGIN[ease.kind]) need.add(EASE_PLUGIN[ease.kind]);
      if (clip.type === 'bounce') need.add('CustomBounce');
    }
  }
  return [...need].sort();
}
