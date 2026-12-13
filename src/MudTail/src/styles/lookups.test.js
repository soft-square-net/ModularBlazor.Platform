// The lookup picker's results grid (_lookups.scss, from "Results grid" to the user picker): a header row over subgrid
// rows, a style for every cell kind LookupCells writes, theme tokens only, logical properties only, and a narrow layout
// that follows the picker's own width. Plain Node, no npm install: CI runs it with `node --test`.
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

const source = readFileSync(fileURLToPath(new URL('./_lookups.scss', import.meta.url)), 'utf8');
const section = source.slice(source.indexOf('// Results grid'), source.indexOf('// User picker and user field'));
const css = section.replace(/\/\*[\s\S]*?\*\//g, '').replace(/\/\/.*$/gm, '');

test('the section is there', () => assert.ok(section.length > 200));

test('a style for every cell kind and for the header', () => {
  for (const kind of ['id', 'date', 'bool', 'number', 'text', 'no', 'empty']) {
    assert.match(css, new RegExp(`[.]mud-lookup-picker__cell--${kind}(?![a-z-])`), `cell--${kind}`);
  }
  assert.match(css, /\.mud-lookup-picker__head[^{]*\{[^}]*position:\s*sticky/, 'sticky header');
  assert.match(css, /grid-template-columns:\s*subgrid/, 'rows are subgrids');
  assert.match(css, /repeat\(var\(--lookup-columns/, 'one track per column');
});

test('ids are monospace, dates and numbers tabular', () => {
  assert.match(css, /__cell--id\s*\{[^}]*font-family:\s*var\(--mb-font-mono/);
  assert.match(css, /__cell--date,\s*\.mud-lookup-picker__cell--number\s*\{[^}]*tabular-nums/);
});

test('no literal colours', () => {
  assert.doesNotMatch(css, /#[0-9a-f]{3,8}\b/i, 'hex colour');
  for (const [, value] of css.matchAll(/(?:^|[;{\s])(?:color|background-color|border-block-end)\s*:\s*([^;]+);/gm)) {
    assert.match(value, /var\(--mud-palette-/, `not a theme token: ${value}`);
  }
});

test('logical properties only, so right to left mirrors', () => {
  assert.doesNotMatch(css, /\b(margin|padding|border)-(left|right|top|bottom)\b/, 'physical box side');
  assert.doesNotMatch(css, /(^|[;{\s])(left|right|top|bottom|width|height|max-width|min-width)\s*:/m, 'physical offset or size');
  assert.doesNotMatch(css, /text-align\s*:\s*(left|right)\b/, 'physical alignment');
});

test('the narrow layout follows the picker, not the screen', () => {
  assert.match(source, /\.mud-lookup-picker__results\s*\{[^}]*container-type:\s*inline-size/);
  assert.match(css, /@container \(max-width: \d+px\)/);
});

test('a row outside the grid stays on one line', () => {
  const outside = /:where\(:not\(\.mud-lookup-picker__grid\)\) > \.mud-lookup-picker__row\s*\{[^}]*display:\s*flex;[^}]*flex-wrap:\s*nowrap/;
  assert.match(css, outside, 'flex, one line');
  assert.ok(css.search(outside) > css.indexOf('@container'), 'after the narrow layout, to win over it');
  assert.match(css, /__row\) > \.mud-lookup-picker__text\s*\{[^}]*flex:\s*1 1 auto/, 'the name beside the control');
});
