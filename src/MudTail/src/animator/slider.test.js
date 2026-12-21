import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createScene, createLayer, createClip, addLayer } from './scene.js';
import { layerSlideIndex, slideSummaries, fallbackHtml, resolveDirection } from './slider.js';

function slides() {
  const s = createScene({ name: 'Top <stories>', settings: { mode: 'slides' } });
  s.labels = [{ id: 'a', name: 'One', time: 0 }, { id: 'b', name: 'Two', time: 5 }];
  const small = addLayer(s, createLayer('text', { text: 'kicker', fontSize: 20 }));
  const head = addLayer(s, createLayer('text', { text: 'Headline & more', fontSize: 60 }));
  head.clips.push(createClip('tween', { start: 0.5 }), createClip('tween', { start: 4.5 })); // an "out" clip never moves it
  const second = addLayer(s, createLayer('text', { text: 'عنوان الشريحة الثانية', fontSize: 50 }));
  second.clips.push(createClip('tween', { start: 5.3 }));
  const img = addLayer(s, createLayer('image', { src: '/img/a.jpg', alt: 'A "photo"' }));
  img.clips.push(createClip('tween', { start: 5.4 }));
  const unsafe = addLayer(s, createLayer('image', { src: 'javascript:alert(1)' }));
  unsafe.clips.push(createClip('tween', { start: 1 }));
  return { s, small, head, second, img };
}

test('resolveDirection: a forced direction wins, auto follows the page', () => {
  assert.equal(resolveDirection('rtl', 'ltr'), 'rtl');
  assert.equal(resolveDirection('ltr', 'rtl'), 'ltr');
  assert.equal(resolveDirection('auto', 'rtl'), 'rtl');
  assert.equal(resolveDirection(undefined, 'ltr'), 'ltr');
});

test('layerSlideIndex uses the earliest clip, not the "out" clips', () => {
  const { s, small, head, second } = slides();
  assert.equal(layerSlideIndex(s, small), 0); // no clips: first slide
  assert.equal(layerSlideIndex(s, head), 0);
  assert.equal(layerSlideIndex(s, second), 1);
});

test('layerSlideIndex is 0 when the scene has no labels', () => {
  const s = createScene();
  const l = addLayer(s, createLayer('text'));
  l.clips.push(createClip('tween', { start: 9 }));
  assert.equal(layerSlideIndex(s, l), 0);
});

test('slideSummaries puts the biggest text first and drops unsafe images', () => {
  const { s } = slides();
  const [one, two] = slideSummaries(s);
  assert.deepEqual(one.texts.map((t) => t.text), ['Headline & more', 'kicker']);
  assert.equal(one.images.length, 0); // the javascript: image is dropped
  assert.equal(two.texts[0].text, 'عنوان الشريحة الثانية');
  assert.deepEqual(two.images, [{ src: '/img/a.jpg', alt: 'A "photo"' }]);
});

test('fallbackHtml is escaped, one item per slide, first image eager and later ones lazy', () => {
  const { s } = slides();
  const html = fallbackHtml(s, { lang: 'ar' });
  assert.match(html, /^<ol class="mud-anim-fallback" aria-label="Top &lt;stories&gt;" lang="ar">/);
  assert.equal((html.match(/<li>/g) || []).length, 2);
  assert.ok(html.includes('<h3>Headline &amp; more</h3>'));
  assert.ok(html.includes('alt="A &quot;photo&quot;" loading="lazy"'));
  assert.ok(!html.includes('javascript:'));
});
