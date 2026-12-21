import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createSlider, createSlide, validateSlider, resolveSlides, sliderToScene } from './slider-doc.js';
import { createScene, createLayer, createClip, addLayer } from './scene.js';
import { slideSummaries } from './slider.js';

test('validateSlider lists every problem', () => {
  assert.deepEqual(validateSlider({}), ['not a mudtail-page-slider document']);
  const d = createSlider();
  assert.ok(validateSlider(d).includes('the slider has no slides'));
  d.slides.push(createSlide('simple', {}), createSlide('simple', { title: 'x', image: { src: 'javascript:1' } }), createSlide('post', {}));
  const p = validateSlider(d);
  assert.ok(p.includes('slide 1: empty') && p.includes('slide 2: unsafe image address') && p.includes('slide 3: no post'));
});

test('resolveSlides turns post and query slides into simple ones', () => {
  const d = createSlider();
  d.slides.push(createSlide('post', { postId: 'p1' }), createSlide('post', { postId: 'gone' }), createSlide('query', { query: 'sports', limit: 2 }));
  const r = resolveSlides(d, { p1: { title: 'One' }, __query: () => [{ title: 'A' }, { title: 'B' }, { title: 'C' }] });
  assert.deepEqual(r.slides.map((s) => s.title), ['One', 'A', 'B']);
  assert.ok(r.slides.every((s) => s.kind === 'simple'));
});

test('sliderToScene makes a slides scene with one label per slide, readable by the fallback', () => {
  const d = createSlider({ hold: 5 });
  d.slides.push(createSlide('simple', { title: 'عنوان', text: 'نص', image: { src: '/a.jpg', alt: 'a' } }), createSlide('simple', { title: 'Two' }), createSlide('post', { postId: 'x' }));
  const s = sliderToScene(d);
  assert.equal(s.settings.mode, 'slides');
  assert.equal(s.settings.slideHold, 5);
  assert.deepEqual(s.labels.map((l) => l.time), [0, 4]);
  const sum = slideSummaries(s);
  assert.equal(sum[0].texts[0].text, 'عنوان');
  assert.equal(sum[0].images[0].src, '/a.jpg');
  assert.equal(sum[1].texts[0].text, 'Two');
});

test('a designed slide is merged with its clips moved to its place and ids renewed', () => {
  const inner = createScene();
  const l = addLayer(inner, createLayer('text', { text: 'Designed' }));
  l.clips.push(createClip('tween', { start: 0.5 }));
  const d = createSlider();
  d.slides.push(createSlide('simple', { title: 'First' }), createSlide('designed', { name: 'Hero', scene: inner }));
  const s = sliderToScene(d);
  assert.equal(s.labels[1].name, 'Hero');
  assert.equal(s.labels[1].time, 4);
  const copy = s.layers.find((x) => x.props.text === 'Designed');
  assert.notEqual(copy.id, l.id);
  assert.equal(copy.clips[0].start, 4.5);
  assert.equal(l.clips[0].start, 0.5); // the source is untouched
  assert.equal(slideSummaries(s)[1].texts[0].text, 'Designed');
});

test('a simple slide with a link round-trips into the fallback list as a real <a>', async () => {
  const { fallbackHtml } = await import('./slider.js');
  const d = createSlider();
  d.slides.push(createSlide('simple', { title: 'T & co', href: '/ar/news/x?a=1&b=2', linkText: 'اقرأ المزيد' }), createSlide('simple', { title: 'Bad', href: 'javascript:alert(1)', linkText: 'x' }));
  const html = fallbackHtml(sliderToScene(d));
  assert.match(html, /<a href="\/ar\/news\/x\?a=1&amp;b=2">اقرأ المزيد<\/a>/);
  assert.doesNotMatch(html, /javascript:/);
});
