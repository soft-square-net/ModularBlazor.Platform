import test from 'node:test';
import assert from 'node:assert/strict';
import { diffLines, changeRanges, splitLines, fromMonacoChanges } from './lineDiff.js';

const types = (lines) => lines.map((l) => `${l.type[0]}:${l.text}`);

test('identical texts have no changes', () => {
  const lines = diffLines('a\nb', 'a\nb');
  assert.deepEqual(types(lines), ['s:a', 's:b']);
  assert.deepEqual(changeRanges(lines), []);
});

test('a changed line is a removal then an addition', () => {
  const lines = diffLines('{\n  "a": 1\n}', '{\n  "a": 2\n}');
  assert.deepEqual(types(lines), ['s:{', 'r:  "a": 1', 'a:  "a": 2', 's:}']);
  assert.deepEqual(changeRanges(lines), [{ originalStart: 2, originalEnd: 2, modifiedStart: 2, modifiedEnd: 2 }]);
});

test('insertions and deletions in the middle', () => {
  const lines = diffLines('a\nb\nc\nd', 'a\nx\nb\nd');
  assert.deepEqual(types(lines), ['s:a', 'a:x', 's:b', 'r:c', 's:d']);
  assert.deepEqual(changeRanges(lines), [
    { originalStart: 1, originalEnd: 0, modifiedStart: 2, modifiedEnd: 2 }, // inserted after original line 1
    { originalStart: 3, originalEnd: 3, modifiedStart: 3, modifiedEnd: 0 }, // deleted after modified line 3
  ]);
});

test('line numbers on each side', () => {
  const lines = diffLines('a\nb', 'z\na\nb');
  assert.deepEqual(lines.map((l) => [l.original ?? null, l.modified ?? null]), [[null, 1], [1, 2], [2, 3]]);
});

test('empty sides and CRLF', () => {
  assert.deepEqual(splitLines(''), []);
  assert.deepEqual(splitLines('a\r\nb\rc'), ['a', 'b', 'c']);
  assert.deepEqual(types(diffLines('', 'a')), ['a:a']);
  assert.deepEqual(types(diffLines('a', '')), ['r:a']);
});

test('Arabic text diffs like any other', () => {
  const lines = diffLines('{"title": "مرحبا"}', '{"title": "أهلا"}');
  assert.equal(changeRanges(lines).length, 1);
});

test('Monaco line changes map to the same shape', () => {
  assert.deepEqual(fromMonacoChanges([{ originalStartLineNumber: 2, originalEndLineNumber: 3, modifiedStartLineNumber: 2, modifiedEndLineNumber: 2 }]),
    [{ originalStart: 2, originalEnd: 3, modifiedStart: 2, modifiedEnd: 2 }]);
  assert.deepEqual(fromMonacoChanges(null), []);
});
