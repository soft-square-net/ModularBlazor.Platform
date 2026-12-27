import { test } from 'node:test';
import assert from 'node:assert/strict';
import { parseJson, resolvePath } from './model.js';
import { locate, indicesOf, repairJson } from './source.js';
import { layoutGraph } from './layout.js';
import { buildSvg, pngSize, ExportLimitError, MAX_SIDE, mix } from './export.js';

const TEXT = '{\n  "a": 1,\n  "list": [10, {"x": "y", "x": "z"}, "end"],\n  "ar": "أحمد",\n  "e": {}\n}';

const slice = (text, path) => {
  const model = parseJson(text);
  const id = resolvePath(model, path);
  const r = locate(text, indicesOf(model, id));
  return r && text.slice(r.start, r.end);
};

test('locate finds a member: key and value for an object member, the value for an item', () => {
  assert.equal(slice(TEXT, '$.a'), '"a": 1');
  assert.equal(slice(TEXT, '$.list[0]'), '10');
  assert.equal(slice(TEXT, '$.list[1]'), '{"x": "y", "x": "z"}');
  assert.equal(slice(TEXT, '$.list[2]'), '"end"');
  assert.equal(slice(TEXT, '$.ar'), '"ar": "أحمد"');
  assert.equal(slice(TEXT, '$.e'), '"e": {}');
  assert.equal(slice(TEXT, '$').trim().startsWith('{'), true);
});

test('locate tells duplicate keys apart by position and reports line and column', () => {
  const model = parseJson(TEXT);
  const list = model.nodes.find((n) => n.key === 'list');
  const obj = model.nodes[list.children[1]];
  const second = model.nodes[obj.children[1]];
  const r = locate(TEXT, indicesOf(model, second.id));
  assert.equal(TEXT.slice(r.start, r.end), '"x": "z"');
  assert.equal(r.line, 3);
  assert.ok(r.column > 1);
});

test('locate copes with brackets and escaped quotes inside strings, and gives null for a wrong shape', () => {
  const t = '{"s": "a } \\" ] b", "t": [1,2]}';
  assert.equal(slice(t, '$.t'), '"t": [1,2]');
  assert.equal(locate('[1]', [0, 0]), null);
  assert.equal(locate('{"a":1}', [3]), null);
});

test('repairJson fixes the usual mistakes and the result parses', () => {
  const messy = "\uFEFF// note\n{ name: 'Ali', \"ok\": True, n: None, list: [1, 2, 3,], /* x */ \"s\": \"it's\", }";
  const r = repairJson(messy);
  assert.deepEqual(JSON.parse(r.text), { name: 'Ali', ok: true, n: null, list: [1, 2, 3], s: "it's" });
  for (const f of ['bom', 'comments', 'quotes', 'bareKeys', 'literals', 'trailingComma']) assert.ok(r.fixes.includes(f), f);
  assert.equal(r.changed, true);
});

test('repairJson closes a document that stops early and leaves valid JSON alone', () => {
  assert.deepEqual(JSON.parse(repairJson('{"a": [1, {"b": 2').text), { a: [1, { b: 2 }] });
  assert.deepEqual(JSON.parse(repairJson('{"a": 1,').text), { a: 1 });
  const ok = '{"a": [1, 2], "b": "x"}';
  const r = repairJson(ok);
  assert.equal(r.text, ok);
  assert.equal(r.changed, false);
  assert.deepEqual(r.fixes, []);
});

test('repairJson drops a key that has no value', () => {
  assert.deepEqual(JSON.parse(repairJson('{"a": 1, "}"}').text), { a: 1 });
  assert.deepEqual(JSON.parse(repairJson('{"a": 1, "b"').text), { a: 1 });
  assert.deepEqual(JSON.parse(repairJson('{"b"}').text), {});
});

test('repairJson keeps Arabic text, escapes quotes inside single-quoted strings and numbers like +1 and .5', () => {
  const r = repairJson("{'ع': 'قال \"مرحبا\"', n: +1, m: .5}");
  assert.deepEqual(JSON.parse(r.text), { 'ع': 'قال "مرحبا"', n: 1, m: 0.5 });
});

const measure = (text) => text.length * 7;
const layoutOf = (value, rtl = false) => {
  const model = parseJson(JSON.stringify(value));
  const open = new Set(model.nodes.filter((n) => n.children?.length).map((n) => n.id));
  return layoutGraph(model, { open, measure, rtl });
};

test('buildSvg draws every open card, every edge and escapes text', () => {
  const layout = layoutOf({ a: '<b> & "q"', list: [1, { n: null }] });
  const { svg, width, height } = buildSvg(layout, { title: 'T & U' });
  assert.match(svg, /^<svg xmlns="http:\/\/www.w3.org\/2000\/svg"/);
  assert.equal((svg.match(/<path d="M[-\d.]+ [-\d.]+C/g) ?? []).length, layout.edges.length);
  assert.equal((svg.match(/<circle /g) ?? []).length, layout.edges.length);
  assert.ok(svg.includes('&lt;b&gt; &amp; &quot;q&quot;'));
  assert.ok(svg.includes('<title>T &amp; U</title>'));
  assert.ok(!/<b>/.test(svg));
  assert.ok(width > 100 && height > 50);
  assert.ok(svg.includes(`width="${width}"`));
});

test('buildSvg mirrors for RTL: keys at the right edge, anchors worked out from direction, numbers stay ltr', () => {
  const ltr = buildSvg(layoutOf({ ar: 'أحمد', n: 5 }), { rtl: false }).svg;
  const rtl = buildSvg(layoutOf({ ar: 'أحمد', n: 5 }, true), { rtl: true }).svg;
  assert.match(ltr, /text-anchor="start" direction="ltr"[^>]*font-weight="600">ar</);
  assert.match(rtl, /text-anchor="start" direction="rtl"[^>]*font-weight="600">ar</);
  assert.match(rtl, /direction="ltr" unicode-bidi="isolate"[^>]*>5</);
  assert.match(rtl, /direction="rtl"/);
});

test('buildSvg handles an empty layout and a transparent background', () => {
  const empty = buildSvg({ cards: [], edges: [], bounds: { x: 0, y: 0, w: 0, h: 0 } }, { background: false });
  assert.ok(empty.width >= 1 && empty.height >= 1);
  assert.ok(!empty.svg.includes('<rect width'));
});

test('pngSize refuses a picture a canvas cannot hold', () => {
  assert.deepEqual(pngSize(100, 50, 2), { width: 200, height: 100 });
  assert.throws(() => pngSize(MAX_SIDE, 10, 2), ExportLimitError);
  assert.throws(() => pngSize(11000, 11000, 1), ExportLimitError);
});

test('mix blends two rgb colours', () => {
  assert.equal(mix('rgb(0,0,0)', 'rgb(255,255,255)', 50), 'rgb(128,128,128)');
  assert.equal(mix('nope', 'rgb(1,2,3)', 50), 'rgb(1,2,3)');
});
