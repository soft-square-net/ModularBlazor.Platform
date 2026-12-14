// The selection step (resolve.mjs): requires are added transitively, the result is in manifest order, and a typo or a
// broken manifest fails loudly. Plain Node: node --test.
import test from 'node:test';
import assert from 'node:assert/strict';
import { COMPONENTS } from './manifest.mjs';
import { SelectionError, indexManifest, resolveSelection, unselected } from './resolve.mjs';

const manifest = [
  { id: 'a', css: ['a'], js: [], modules: [], requires: ['b'], markers: { css: ['mud-a'], js: [] } },
  { id: 'b', css: ['b'], js: [], modules: [], requires: [], markers: { css: ['mud-b'], js: [] } },
  { id: 'c', css: ['c'], js: [], modules: [], requires: ['a'], markers: { css: ['mud-c'], js: [] } },
];

test('a requested component brings in its requires, transitively', () => {
  const r = resolveSelection(['c'], manifest);
  assert.deepEqual(r.selected, ['a', 'b', 'c'], 'manifest order, with the requires');
  assert.deepEqual(r.added, ['a', 'b']);
  assert.deepEqual(r.requested, ['c']);
});

test('the bundle lists the core-less entries in manifest order and collects markers', () => {
  const r = resolveSelection(['b', 'a'], manifest);
  assert.deepEqual(r.selected, ['a', 'b']);
  assert.deepEqual(r.cssEntries, ['a', 'b']);
  assert.deepEqual(r.markers, { css: ['mud-a', 'mud-b'], js: [] });
  assert.deepEqual(unselected(r, manifest), ['c']);
});

test('names are trimmed, lower-cased, split on commas, and repeats count once', () => {
  const r = resolveSelection([' C ', 'a,b', 'b', ''], manifest);
  assert.deepEqual(r.requested, ['c', 'a', 'b']);
  assert.deepEqual(r.selected, ['a', 'b', 'c']);
});

test('an empty selection is the core only', () => {
  const r = resolveSelection([], manifest);
  assert.deepEqual(r.selected, []);
  assert.deepEqual(r.cssEntries, []);
  assert.deepEqual(r.jsEntries, []);
  assert.deepEqual(unselected(r, manifest), ['a', 'b', 'c']);
});

test('an unknown name fails and lists every unknown name, rather than dropping it', () => {
  assert.throws(() => resolveSelection(['a', 'nope', 'zzz'], manifest), (error) => {
    assert.ok(error instanceof SelectionError);
    assert.deepEqual(error.unknown, ['nope', 'zzz']);
    assert.match(error.message, /nope, zzz/);
    return true;
  });
});

test('a require cycle is reported, with the path', () => {
  const cyclic = [
    { id: 'x', css: [], js: [], modules: [], requires: ['y'], markers: { css: [], js: [] } },
    { id: 'y', css: [], js: [], modules: [], requires: ['x'], markers: { css: [], js: [] } },
  ];
  assert.throws(() => resolveSelection(['x'], cyclic), /cycle: x -> y -> x/);
});

test('a require that is not in the manifest is reported', () => {
  const broken = [{ id: 'x', css: [], js: [], modules: [], requires: ['ghost'], markers: { css: [], js: [] } }];
  assert.throws(() => resolveSelection(['x'], broken), /requires "ghost", which is not in the manifest/);
});

test('a duplicate id is reported', () => {
  assert.throws(() => indexManifest([manifest[0], manifest[0]]), /duplicate component id "a"/);
});

test('the shipped manifest resolves: the data table pulls in its forms, dialogs, loading and progress', () => {
  const r = resolveSelection(['datatable'], COMPONENTS);
  for (const id of ['edit-form', 'dialogs', 'loading', 'progress', 'datatable']) {
    assert.ok(r.selected.includes(id), `${id} is selected`);
  }
});
