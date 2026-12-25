// The DynamicFields block rules (_df-blocks.scss): theme tokens only (no literal colours), logical properties only (so
// right to left mirrors), no specificity (every selector in :where()), every DF marker styled, and in the core and
// full stylesheets. Plain Node, no npm install: CI runs it with `node --test`.
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

const here = (name) => fileURLToPath(new URL(name, import.meta.url));
const source = readFileSync(here('./_df-blocks.scss'), 'utf8');
// The rules without comments.
const css = source.replace(/\/\*[\s\S]*?\*\//g, '').replace(/\/\/.*$/gm, '');
// The same with Sass interpolation (#{$v}) written as a plain word, so selectors and values can be read.
const plain = css.replace(/#\{[^}]*\}/g, 'x');

test('no literal colours: hex, rgb(), hsl() or named', () => {
  assert.doesNotMatch(css, /#[0-9a-f]{3,8}\b/i, 'hex colour');
  assert.doesNotMatch(css, /\b(rgba?|hsla?|oklch|lab|lch)\(/i, 'colour function');
  assert.doesNotMatch(css, /:\s*(white|black|red|blue|green|gray|grey)\b/i, 'named colour');
  // Every colour comes from the palette.
  for (const [, value] of css.matchAll(/(?:^|[;{\s])(?:color|background|border(?:-[a-z-]+)?|outline)\s*:\s*([^;]+);/gm)) {
    if (/^(0|none|transparent|inherit|solid|dashed)$/.test(value.trim())) continue;
    if (/\d+px\s+(solid|dashed)\s*$/.test(value.trim())) continue;
    assert.match(value, /var\(--mud-|\$df-/, `not a theme token: ${value}`);
  }
});

test('logical properties only', () => {
  assert.doesNotMatch(css, /\b(margin|padding|border)-(left|right|top|bottom)\b/, 'physical box side');
  assert.doesNotMatch(css, /(^|[;{\s])(left|right|top|bottom|width|height|max-width|min-width)\s*:/m, 'physical offset or size');
  assert.doesNotMatch(css, /\b(float|text-align|clear)\s*:\s*(left|right)\b/, 'physical direction');
  assert.doesNotMatch(css, /border-(top|bottom|left|right)-(left|right)-radius/, 'physical radius');
  // Shorthands with different sides would not mirror: margins and paddings take one value, or the block/inline pair.
  for (const [, value] of css.matchAll(/(?:^|[;{\s])(?:margin|padding)\s*:\s*([^;]+);/gm)) {
    assert.equal(value.trim().split(/\s+/).length, 1, `two-sided shorthand: ${value}`);
  }
});

test('every selector adds no specificity', () => {
  for (const [, selector] of plain.matchAll(/(?:^|[;}])\s*([^;{}@$]+?)\s*\{/g)) {
    if (selector.startsWith('&')) continue;
    assert.equal(selector.replace(/:where\((?:[^()]|\([^()]*\))*\)/g, '').trim(), '', `outside :where(): ${selector}`);
  }
});

test('every DynamicFields marker is styled', () => {
  const markers = [
    '[data-df-embed]', '[data-df-embed-consent]', '[data-df-embed-card]', '[data-df-embed-load]',
    '[data-df-box="sidebar"]', '[data-df-list]', '[data-df-source]',
    '[data-df-box="note"]', '[data-df-note-head]', '[data-df-note-label]',
    '[data-df-note="correction"]', '[data-df-note="update"]', '[data-df-note="clarification"]',
    '[data-df-preview-card]',
    '[data-df-node="stack"]', '[data-df-node="row"]', '[data-df-node="grid"]', '[data-df-node="media"]',
    '[data-df-node="divider"]', '[data-mb-spacing=',
  ];
  for (const marker of markers) assert.ok(css.includes(marker), marker);
});

test('the note kinds use the secondary, accent (info) and muted colours', () => {
  assert.match(css, /\[data-df-note="correction"\]\)\s*\{\s*--mud-df-note-accent:\s*var\(--mud-palette-secondary\)/);
  assert.match(css, /\[data-df-note="update"\]\)\s*\{\s*--mud-df-note-accent:\s*var\(--mud-palette-info\)/);
  assert.match(css, /\[data-df-note="clarification"\]\)\s*\{\s*--mud-df-note-accent:\s*var\(--mud-palette-text-secondary\)/);
  assert.match(css, /border-inline-start:\s*4px solid var\(--mud-df-note-accent\)/);
});

test('layout nodes: a row is a wrapping flex line, a stack and a grid are grids, all gapped by the spacing token', () => {
  const rule = (selector) => {
    const at = plain.indexOf(`:where(${selector}) {`);
    assert.ok(at >= 0, selector);
    return plain.slice(at, plain.indexOf('}', at));
  };
  const row = rule('[data-df-node="row"]');
  assert.match(row, /display:\s*flex;/);
  assert.match(row, /flex-wrap:\s*wrap;/);
  assert.match(row, /gap:\s*var\(--mb-gap\);/);
  for (const kind of ['stack', 'grid']) {
    const r = rule(`[data-df-node="${kind}"]`);
    assert.match(r, /display:\s*grid;/, kind);
    assert.match(r, /gap:\s*var\(--mb-gap\);/, kind);
  }
  assert.match(rule('[data-df-node="media"]'), /display:\s*flex;/);
  // Every spacing token sets the gap from MudTail's scale, and the scale is on the root (no [data-mb-page] needed).
  assert.match(plain, /@each \$v in dt\.\$mb-spacing\s*\{\s*:where\(\[data-df-node\]\[data-mb-spacing="x"\]\)\s*\{\s*--mb-gap:\s*var\(--mb-space-x\);/);
  assert.match(plain, /:where\(:root\)\s*\{\s*@each \$k, \$v in dt\.\$mb-space\s*\{\s*--mb-space-x:\s*x;/);
  // Alignment along a row uses flex-start / flex-end, which follow the direction (never left / right).
  assert.doesNotMatch(plain, /justify-content:\s*(left|right)\b/);
});

test('a value has no margin of its own above or below: the parent\'s gap is the only space between two values', () => {
  assert.match(plain, /:where\(\[data-df-node="value"\]\)\s*\{\s*margin-block:\s*0;\s*\}/);
  // Only the value itself: the paragraphs inside a rich text keep their margins.
  assert.equal(plain.match(/\[data-df-node="value"\]/g).length, 1);
});

test('in the core and the full stylesheet', () => {
  for (const sheet of ['mudtail.core.scss', 'mudtail.scss']) {
    assert.match(readFileSync(here(`./${sheet}`), 'utf8'), /^@use "df-blocks" as \*;$/m, sheet);
  }
});
