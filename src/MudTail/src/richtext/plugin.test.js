import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, existsSync } from 'node:fs';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { definition } from './plugin-core.js';
import { validatePlugin } from '../core/plugin-tokens.js';
import { toHtml, isSafeSrc, normalizeSrc, formatting } from './html.js';
import { schema, imageSchema } from './schema.js';
import arabic from '../locales/ar.js';

const source = (name) => fileURLToPath(new URL(name, import.meta.url));

test('the plugin definition is valid: one component, one behaviour', () => {
  validatePlugin(definition);
  assert.equal(definition.name, 'richtext');
  assert.deepEqual(Object.keys(definition.components), ['rich-text']);
  assert.deepEqual(Object.keys(definition.behaviors), ['richtext']);
  assert.ok(Object.keys(definition.icons).every((name) => name.startsWith('richtext-')), 'its icons cannot replace others');
});

test('the plugin takes nothing from MudTail modules (texts and icons come from its context)', () => {
  const seen = new Set();
  const visit = (file) => {
    if (seen.has(file) || !existsSync(file)) return;
    seen.add(file);
    for (const [, spec] of readFileSync(file, 'utf8').matchAll(/(?:\bfrom|\bimport)\s*\(?\s*["'](\.[^"']+)["']/g)) {
      visit(fileURLToPath(new URL(spec, pathToFileURL(file))));
    }
  };
  visit(source('./plugin-core.js'));
  const outside = [...seen].filter((f) => !f.startsWith(source('./')));
  assert.deepEqual(outside, []);
});

test('only the images schema has images, and both read the same text nodes', () => {
  assert.equal(schema.nodes.image, undefined);
  assert.ok(imageSchema.nodes.image);
  assert.deepEqual(Object.keys(imageSchema.nodes).filter((n) => n !== 'image'), Object.keys(schema.nodes));
  assert.deepEqual(Object.keys(imageSchema.marks), Object.keys(schema.marks));
});

test('images are written with a safe address and an escaped description only', () => {
  const { paragraph, image } = imageSchema.nodes;
  const doc = imageSchema.node('doc', null, [paragraph.create(null, [image.create({ src: '/a.png', alt: 'a "b" <c>' })])]);
  assert.equal(toHtml(doc.toJSON()), '<p><img src="/a.png" alt="a &quot;b&quot; &lt;c&gt;"></p>');
  const bad = imageSchema.node('doc', null, [paragraph.create(null, [image.create({ src: 'javascript:alert(1)' })])]);
  assert.equal(toHtml(bad.toJSON()), '<p></p>');
});

test('safe image addresses', () => {
  for (const ok of ['https://x.example/a.png', 'http://x.example/a.png', '/media/a.png']) assert.equal(isSafeSrc(ok), true, ok);
  for (const bad of ['javascript:alert(1)', 'data:image/png;base64,AAAA', '//x.example/a.png', 'a.png', 'https://x.example/"onerror="']) assert.equal(isSafeSrc(bad), false, bad);
  assert.equal(normalizeSrc('example.com/a.png'), 'https://example.com/a.png');
  assert.equal(normalizeSrc('nonsense'), null);
});

test('an image is formatting a basic caller must keep', () => {
  assert.notDeepEqual(formatting('<p>a <img src="/a.png" alt=""></p>'), formatting('<p>a </p>'));
});

test('the image texts have Arabic', () => {
  for (const key of ['richtext.image', 'richtext.imageAddress', 'richtext.imageAlt', 'richtext.badImage']) assert.ok(arabic[key], key);
});
