import { test } from 'node:test';
import assert from 'node:assert/strict';
import {
  parseJson, buildModel, JsonSyntaxError, JsonLimitError, statsOf, pathOf, resolvePath, formatSegment, ancestorsOf,
  visibleRows, expandableIds, idsToDepth, searchModel, fold, serializeNode, truncateText,
} from './model.js';

const kinds = (m) => m.nodes.map((n) => n.kind);
const SAMPLE = '{"a":1,"b":[true,null,"x"],"c":{"d":{}}}';

test('parses every kind, in document order, with parents, depth and subtree ends', () => {
  const m = parseJson(SAMPLE);
  assert.deepEqual(kinds(m), ['object', 'number', 'array', 'boolean', 'null', 'string', 'object', 'object']);
  assert.deepEqual(m.nodes.map((n) => n.key), [null, 'a', 'b', 0, 1, 2, 'c', 'd']);
  assert.deepEqual(m.nodes.map((n) => n.depth), [0, 1, 1, 2, 2, 2, 1, 2]);
  assert.deepEqual(m.nodes.map((n) => n.end), [8, 2, 6, 4, 5, 6, 8, 8]);
  assert.equal(m.nodes[2].parent, 0);
  assert.deepEqual(m.nodes[0].children, [1, 2, 6]);
  assert.deepEqual(statsOf(m), { nodes: 8, depth: 2 });
});

test('numbers keep the digits as written', () => {
  const m = parseJson('[12345678901234567890123, 1e-400, -0, 0.10, 1E+5]');
  assert.deepEqual(m.nodes.slice(1).map((n) => n.value), ['12345678901234567890123', '1e-400', '-0', '0.10', '1E+5']);
});

test('"__proto__" and "constructor" are ordinary keys and nothing is polluted', () => {
  const m = parseJson('{"__proto__":{"polluted":true},"constructor":1,"toString":2}');
  assert.deepEqual(m.nodes[0].children.map((c) => m.nodes[c].key), ['__proto__', 'constructor', 'toString']);
  assert.equal(({}).polluted, undefined);
  assert.equal(pathOf(m, 2), '$.__proto__.polluted');
  const built = buildModel(JSON.parse('{"__proto__":{"x":1}}'));
  assert.equal(built.nodes[1].key, '__proto__');
  assert.equal(({}).x, undefined);
});

test('duplicate keys are all kept', () => {
  const m = parseJson('{"dup":1,"dup":2}');
  assert.deepEqual(m.nodes.slice(1).map((n) => [n.key, n.value]), [['dup', '1'], ['dup', '2']]);
});

test('strings: escapes, unicode, surrogate pairs and Arabic come out right', () => {
  const m = parseJson('["a\\nb \\"q\\" \\u0041", "مرحبا ١٢٣", "😀", "\\ud83d\\ude00"]');
  assert.deepEqual(m.nodes.slice(1).map((n) => n.value), ['a\nb "q" A', 'مرحبا ١٢٣', '😀', '😀']);
});

test('a byte order mark and whitespace are fine; the empty text and trailing data are not', () => {
  assert.equal(parseJson('\uFEFF \n [1] \n').nodes.length, 2);
  assert.throws(() => parseJson(''), JsonSyntaxError);
  assert.throws(() => parseJson('[1] 2'), /Unexpected data after/);
});

test('syntax errors name the line and column', () => {
  try { parseJson('{\n  "a": 1,\n  "b": ,\n}'); assert.fail('should throw'); } catch (e) {
    assert.ok(e instanceof JsonSyntaxError);
    assert.equal(e.line, 3);
    assert.equal(e.column, 8);
  }
  for (const bad of ['{"a":1,}', '[1,]', "{'a':1}", '{"a" 1}', '[01]', '[1.]', '[.5]', '["a\nb"]', '"abc', '{"a":}', 'nul', '[1 2]', '["\\x"]', '+1']) {
    assert.throws(() => parseJson(bad), JsonSyntaxError, bad);
  }
});

test('limits: bytes, depth and nodes', () => {
  assert.throws(() => parseJson('[1,2,3]', { maxBytes: 3 }), (e) => e instanceof JsonLimitError && e.limit === 'bytes');
  assert.throws(() => parseJson('[1,2,3,4]', { maxNodes: 3 }), (e) => e.limit === 'nodes');
  assert.throws(() => parseJson('['.repeat(50) + ']'.repeat(50), { maxDepth: 10 }), (e) => e.limit === 'depth');
  const deep = '['.repeat(100_000) + ']'.repeat(100_000);
  assert.throws(() => parseJson(deep), (e) => e.limit === 'depth', 'a hostile depth is stopped before the stack is');
  assert.equal(parseJson('['.repeat(200) + ']'.repeat(200)).nodes.length, 200);
  // Arabic takes two bytes a letter: the byte limit counts bytes, not characters.
  assert.throws(() => parseJson('"' + 'ع'.repeat(10) + '"', { maxBytes: 15 }), (e) => e.limit === 'bytes');
});

test('buildModel gives the same model as parseJson for a plain value', () => {
  const text = '{"name":"س","n":[1,2.5,{"k":null}],"t":true,"e":{},"l":[]}';
  const a = parseJson(text);
  const b = buildModel(JSON.parse(text));
  assert.deepEqual(b.nodes, a.nodes);
});

test('buildModel: undefined and functions are skipped, odd numbers become null, cycles and depth are stopped', () => {
  const m = buildModel({ a: undefined, f() {}, n: NaN, i: Infinity, big: 10n, d: new Date(0) });
  assert.deepEqual(m.nodes.slice(1).map((n) => [n.key, n.kind, n.value]), [['n', 'null', 'null'], ['i', 'null', 'null'], ['big', 'number', '10'], ['d', 'string', '1970-01-01T00:00:00.000Z']]);
  const loop = {}; loop.self = loop;
  assert.throws(() => buildModel(loop), JsonLimitError);
  assert.deepEqual(kinds(buildModel(undefined)), ['null']);
});

test('paths: dot for names (Arabic too), brackets for the rest, and they resolve back', () => {
  const m = parseJson('{"items":[{"name":"x"},{"عنوان":{"a b":[0]},"q\\"uote":1,"1st":2,"":3}]}');
  const find = (path) => m.nodes.find((n) => pathOf(m, n.id) === path);
  assert.ok(find('$.items[0].name'));
  assert.ok(find('$.items[1].عنوان["a b"][0]'));
  assert.ok(find('$.items[1]["q\\"uote"]'));
  assert.ok(find('$.items[1]["1st"]'));
  assert.ok(find('$.items[1][""]'));
  for (const n of m.nodes) assert.equal(resolvePath(m, pathOf(m, n.id)), n.id, pathOf(m, n.id));
  assert.equal(pathOf(m, 0), '$');
  assert.equal(formatSegment(3), '[3]');
  assert.deepEqual(['$.nope', '$.items[9]', 'items', '$.items.x', '$[', '$.items[a]'].map((p) => resolvePath(m, p)), [-1, -1, -1, -1, -1, -1]);
  assert.deepEqual(ancestorsOf(m, find('$.items[0].name').id), [0, 1, 2]);
});

test('visible rows skip what a collapsed container holds', () => {
  const m = parseJson(SAMPLE);
  assert.deepEqual(visibleRows(m, new Set()), [0]);
  assert.deepEqual(visibleRows(m, new Set([0])), [0, 1, 2, 6]);
  assert.deepEqual(visibleRows(m, new Set([0, 2])), [0, 1, 2, 3, 4, 5, 6]);
  assert.deepEqual(visibleRows(m, expandableIds(m)), [0, 1, 2, 3, 4, 5, 6, 7], 'an empty object has nothing to open');
  assert.deepEqual([...idsToDepth(m, 2)].sort(), [0, 2, 6]);
  assert.deepEqual([...idsToDepth(m, 1)], [0]);
});

test('a document of 100 000 nodes parses and flattens quickly', () => {
  const items = Array.from({ length: 12_500 }, (_, i) => ({ id: i, t: 'x', p: 1.5, a: [1], ok: true }));
  const text = JSON.stringify(items);
  const start = performance.now();
  const m = parseJson(text, { maxNodes: 1_000_000 });
  const rows = visibleRows(m, expandableIds(m));
  const ms = performance.now() - start;
  assert.equal(m.nodes.length, 1 + 12_500 * 7);
  assert.equal(rows.length, m.nodes.length);
  assert.ok(ms < 2000, `took ${ms} ms`);
});

test('search finds keys and values in document order, ignoring case, Arabic marks and digit forms', () => {
  const m = parseJson('{"Title":"Hello","اسم":"أحمد","كتاب":"الكِتَابُ","n":"٤٢","list":["hello world"]}');
  const hit = (q, o) => searchModel(m, q, o).map((id) => pathOf(m, id));
  assert.deepEqual(hit('hello'), ['$.Title', '$.list[0]']);
  assert.deepEqual(hit('hello', { keys: false }), ['$.Title', '$.list[0]']);
  assert.deepEqual(hit('title', { values: false }), ['$.Title']);
  assert.deepEqual(hit('title', { keys: false }), []);
  assert.deepEqual(hit('احمد'), ['$.اسم'], 'alef with hamza matches plain alef');
  assert.deepEqual(hit('الكتاب'), ['$.كتاب'], 'diacritics are ignored');
  assert.deepEqual(hit('42'), ['$.n'], 'Arabic-Indic digits match Latin digits');
  assert.deepEqual(hit('   '), []);
  assert.equal(fold('ٱلْعَرَبِيَّةُ'), 'العربيه'.replace('ه', 'ة'));
});

test('serializeNode writes the subtree back, numbers as written, and the text parses to the same model', () => {
  const text = '{"a":12345678901234567890123,"b":[1,"x\\n",{"c":null}],"__proto__":{"d":[]},"e":{}}';
  const m = parseJson(text);
  assert.equal(serializeNode(m, 0, 0), text);
  assert.deepEqual(parseJson(serializeNode(m, 0, 2)).nodes, m.nodes);
  assert.equal(serializeNode(m, 2, 0), '[1,"x\\n",{"c":null}]');
  assert.equal(serializeNode(m, 1, 2), '12345678901234567890123');
});

test('truncateText counts what a person sees: emoji and Arabic letters with marks stay whole', () => {
  assert.deepEqual(truncateText('short', 10), { text: 'short', truncated: false });
  assert.deepEqual(truncateText('abcdef', 3), { text: 'abc', truncated: true });
  const faces = '😀😀😀😀';
  assert.equal(truncateText(faces, 2).text, '😀😀');
  const marked = 'كِتَابٌ';
  const cut = truncateText(marked, 2);
  assert.equal(cut.truncated, true);
  assert.ok(!/^[\u064B-\u065F]/.test(cut.text), 'never starts with a lone mark');
  assert.equal(truncateText('عربي', 4).truncated, false);
});
