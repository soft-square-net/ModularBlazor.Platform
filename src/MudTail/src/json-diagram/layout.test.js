import { test } from 'node:test';
import assert from 'node:assert/strict';
import { parseJson, idsToDepth } from './model.js';
import { layoutGraph, cardsInRect, fitTransform, zoomAt, GRAPH_DEFAULTS } from './layout.js';

const measure = (text) => text.length * 7;
const lay = (json, extra = {}) => {
  const model = parseJson(json);
  return { model, ...layoutGraph(model, { open: idsToDepth(model, 10), measure, ...extra }) };
};
const overlap = (a, b) => a.x < b.x + b.w && a.x + a.w > b.x && a.y < b.y + b.h && a.y + a.h > b.y;

test('one card for the root and one for each open container, with edges from their rows', () => {
  const { cards, edges, model } = lay('{"name":"x","a":{"b":1,"c":[1,2]},"e":{}}');
  assert.deepEqual(cards.map((c) => c.header), ['$', 'a', 'c']);
  assert.equal(edges.length, 2);
  const root = cards[0];
  assert.deepEqual(root.rows.map((r) => [r.key, r.text, r.container]), [['name', '"x"', false], ['a', '{2}', true], ['e', '{0}', false]]);
  assert.equal(model.nodes[cards[1].id].key, 'a');
  // the edge leaves the row of `a` at the right of the root card and enters the middle of a's header
  const row = root.rows[1];
  assert.equal(edges[0].x1, root.x + root.w);
  assert.equal(edges[0].y1, root.y + row.y + GRAPH_DEFAULTS.rowHeight / 2);
  assert.equal(edges[0].x2, cards[1].x);
  assert.equal(edges[0].y2, cards[1].y + GRAPH_DEFAULTS.headerHeight / 2);
});

test('cards in the same column never overlap, and each level is a column left to right', () => {
  const items = Array.from({ length: 30 }, (_, i) => ({ id: i, tags: ['a', 'b'], deep: { x: { y: i } } }));
  const { cards } = lay(JSON.stringify({ items }), { maxRows: 100 });
  for (let i = 0; i < cards.length; i += 1) for (let j = i + 1; j < cards.length; j += 1) assert.ok(!overlap(cards[i], cards[j]), `${i} and ${j} overlap`);
  for (const c of cards) if (c.parent !== -1) assert.ok(c.x > cards[c.parent].x + cards[c.parent].w - 0.001, 'a child is to the right of its parent');
});

test('a parent sits in the middle of its children', () => {
  const { cards } = lay('{"a":{"x":{"p":1},"y":{"q":1},"z":{"r":1}}}');
  const a = cards.find((c) => c.header === 'a');
  const kids = a.kids.map((k) => cards[k]);
  const top = Math.min(...kids.map((k) => k.y));
  const bottom = Math.max(...kids.map((k) => k.y + k.h));
  assert.ok(Math.abs((a.y + a.h / 2) - (top + bottom) / 2) < 0.001);
});

test('right to left mirrors the whole layout and its edges', () => {
  const ltr = lay('{"a":{"b":{"c":1}},"d":[1]}');
  const rtl = lay('{"a":{"b":{"c":1}},"d":[1]}', { rtl: true });
  assert.equal(rtl.cards.length, ltr.cards.length);
  rtl.cards.forEach((c, i) => {
    assert.equal(c.y, ltr.cards[i].y);
    assert.equal(c.x, -(ltr.cards[i].x + ltr.cards[i].w), 'mirrored around x = 0');
  });
  assert.equal(rtl.edges[0].x1, rtl.cards[0].x, 'the edge leaves the inline end of the parent: its left side');
  assert.ok(rtl.edges[0].x2 > rtl.edges[0].x1 === false, 'and runs towards the left');
});

test('only open containers become cards; a closed one stays a row', () => {
  const model = parseJson('{"a":{"b":{"c":1}}}');
  const closed = layoutGraph(model, { open: new Set(), measure });
  assert.equal(closed.cards.length, 1);
  assert.equal(closed.cards[0].rows[0].open, false);
  const some = layoutGraph(model, { open: new Set([1]), measure });
  assert.deepEqual(some.cards.map((c) => c.header), ['$', 'a']);
  const orphan = layoutGraph(model, { open: new Set([2]), measure });
  assert.equal(orphan.cards.length, 1, 'b is open but its parent is closed: it is not reached');
});

test('a long array shows a page of members and says how many are hidden; showing more adds them', () => {
  const model = parseJson(JSON.stringify({ list: Array.from({ length: 100 }, (_, i) => i) }));
  const first = layoutGraph(model, { open: idsToDepth(model, 5), measure });
  const list = first.cards[1];
  assert.equal(list.rows.length, GRAPH_DEFAULTS.maxRows + 1);
  assert.deepEqual([list.rows.at(-1).kind, list.rows.at(-1).more], ['more', 60]);
  const more = layoutGraph(model, { open: idsToDepth(model, 5), shown: new Map([[list.id, 100]]), measure });
  assert.equal(more.cards[1].rows.length, 100);
});

test('the card limit stops the layout and says so', () => {
  const model = parseJson(JSON.stringify(Array.from({ length: 500 }, (_, i) => ({ i }))));
  const res = layoutGraph(model, { open: idsToDepth(model, 5), measure, maxCards: 50, maxRows: 500 });
  assert.equal(res.cards.length, 50);
  assert.equal(res.truncated, true);
  assert.equal(layoutGraph(model, { open: idsToDepth(model, 5), measure, maxRows: 10 }).truncated, false);
});

test('a primitive root and an empty document each get one card', () => {
  assert.deepEqual(lay('"hello"').cards[0].rows.map((r) => r.text), ['"hello"']);
  assert.equal(lay('[]').cards.length, 1);
  assert.equal(lay('{}').cards[0].rows.length, 0);
});

test('widths follow the text (Arabic included) within the limits; long strings are cut', () => {
  const { cards } = lay(JSON.stringify({ k: 'x'.repeat(500), 'عنوان طويل جداً لمفتاح': 'قيمة' }));
  assert.ok(cards[0].w <= GRAPH_DEFAULTS.maxWidth && cards[0].w >= GRAPH_DEFAULTS.minWidth);
  assert.ok(cards[0].rows[0].text.length <= GRAPH_DEFAULTS.maxText + 3);
  assert.equal(cards[0].rows[1].key, 'عنوان طويل جداً لمفتاح');
});

test('cardsInRect gives only what touches the view', () => {
  const items = Array.from({ length: 200 }, (_, i) => ({ id: i }));
  const res = lay(JSON.stringify(items), { maxRows: 500 });
  const view = { x: res.bounds.x, y: res.bounds.y, w: res.bounds.w, h: 300 };
  const seen = cardsInRect(res, view);
  assert.ok(seen.cards.length > 0 && seen.cards.length < res.cards.length / 4, `${seen.cards.length} of ${res.cards.length}`);
  assert.ok(seen.edges.length > 0 && seen.edges.length < res.edges.length / 4);
});

test('layout of 20 000 cards is quick and fit/zoom keep their promises', () => {
  const model = parseJson(JSON.stringify(Array.from({ length: 20_000 }, (_, i) => ({ id: i }))));
  const start = performance.now();
  const res = layoutGraph(model, { open: idsToDepth(model, 5), measure, maxRows: 30_000, maxCards: 25_000 });
  const ms = performance.now() - start;
  assert.equal(res.cards.length, 20_001);
  assert.ok(ms < 1500, `${ms} ms`);
  const t = fitTransform({ x: 0, y: 0, w: 1000, h: 500 }, 500, 500);
  assert.equal(t.scale, 0.452);
  const z = zoomAt({ scale: 1, tx: 10, ty: 20 }, 2, 110, 120);
  assert.deepEqual(z, { scale: 2, tx: -90, ty: -80 }, 'the point under the cursor stays: (110-10)/1 = (110+90)/2');
  assert.equal(zoomAt({ scale: 3.9, tx: 0, ty: 0 }, 10, 0, 0).scale, 4);
});
