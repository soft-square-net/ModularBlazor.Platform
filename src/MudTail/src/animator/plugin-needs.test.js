import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createScene, createLayer, createClip, addLayer } from './scene.js';
import { scenePluginNames } from './plugin-needs.js';
import { LOADERS } from './gsap-plugins-lazy.js';
import { TEMPLATES, sceneFromTemplate } from './templates.js';

test('an empty timeline scene needs only Flip (three views)', () => {
  assert.deepEqual(scenePluginNames(createScene()), ['Flip']);
});

test('slides mode needs Observer; scroll and visible triggers need ScrollTrigger', () => {
  const slides = createScene({ settings: { mode: 'slides' } });
  slides.labels = [{ id: 'a', name: 'A', time: 0 }];
  assert.ok(scenePluginNames(slides).includes('Observer'));
  assert.ok(!scenePluginNames(slides).includes('ScrollTrigger'));
  assert.ok(scenePluginNames(createScene({ settings: { trigger: 'scroll' } })).includes('ScrollTrigger'));
  assert.ok(scenePluginNames(createScene({ settings: { trigger: 'visible' } })).includes('ScrollTrigger'));
  assert.ok(!scenePluginNames(createScene({ settings: { trigger: 'click' } })).includes('ScrollTrigger'));
});

test('clip effects, eases, draggable layers and scrollTo interactions add their plugins', () => {
  const s = createScene({ settings: { flipOnViewChange: false } });
  const l = addLayer(s, createLayer('text'));
  l.clips.push(createClip('split'), createClip('tween', { ease: { kind: 'bezier' } }), createClip('tween', { ease: { kind: 'rough' } }), createClip('wiggle'));
  l.draggable = { type: 'x,y' };
  l.interactions.push({ on: 'click', action: 'scrollTo' });
  assert.deepEqual(scenePluginNames(s), ['CustomEase', 'CustomWiggle', 'Draggable', 'EasePack', 'InertiaPlugin', 'ScrollToPlugin', 'SplitText']);
});

test('every plugin name a template needs has a loader', () => {
  for (const t of TEMPLATES) for (const name of scenePluginNames(sceneFromTemplate(t.id))) assert.ok(LOADERS[name] || ['CustomEase', 'CustomWiggle', 'CustomBounce'].includes(name), `${t.id}: ${name}`);
});
