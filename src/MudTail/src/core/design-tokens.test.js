import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { load, stale, outputs, signature, compact, attributeOf, valuesOf } from '../../scripts/design-tokens.mjs';

// design-tokens.json is the one source of the style vocabulary; every copy is generated from it.

test('every generated file matches design-tokens.json', () => {
  assert.deepEqual(stale(), [], 'run `npm run tokens` in src/MudTail');
});

test('the generated C# carries the whole table and the AMP palette', () => {
  const t = load();
  const [, cs] = outputs(t).find(([file]) => file.endsWith('DesignTokens.g.cs'));
  assert.ok(cs.includes(`public const string Signature = "${signature(t)}";`));
  for (const [name, color] of Object.entries(t.colors)) assert.ok(cs.includes(`["${name}"] = ("${color.static}", "${color.staticContrast}")`), name);
  assert.ok(signature(t).startsWith('width=content,wide,full,half,third;align=start,center,end;'));
});

test('the generated SCSS has every scale the stylesheet reads', () => {
  const scss = readFileSync(new URL('../styles/_design-tokens.scss', import.meta.url), 'utf8');
  for (const name of ['$mb-spacing', '$mb-space', '$mb-sizes', '$mb-text', '$mb-levels', '$mb-heading-sizes', '$mb-level-weights', '$mb-weights',
    '$mb-radii', '$mb-shadows', '$mb-text-shadows',
    '$mb-aspects', '$mb-columns', '$mb-rows', '$mb-measures', '$mb-layouts', '$mb-tones', '$mb-theme-colors', '$mb-theme-fonts', '$mb-font-scale'])
    assert.ok(scss.includes(`${name}: `), name);
});

test('radius, shadow and textShadow are Tailwind\'s rounded-*, shadow-* and text-shadow-*', () => {
  const t = load();
  assert.equal(attributeOf(t, 'textShadow'), 'text-shadow');
  assert.equal(t.radii.lg, '0.5rem');
  assert.equal(t.shadows.md, '0 4px 6px -1px rgb(0 0 0 / 0.1), 0 2px 4px -2px rgb(0 0 0 / 0.1)');
  assert.equal(compact(t.shadows.xs), '0 1px 2px 0 rgb(0 0 0/.05)');
  const u = JSON.parse(readFileSync(new URL('../../design-tokens.json', import.meta.url), 'utf8'));
  u.tokens.radius.values.push('5xl');
  assert.throws(() => load(JSON.stringify(u)), /radii must be/);
});

test('typed tokens take their type\'s set, attributes are fg, bg and kebab case', () => {
  const t = load();
  assert.deepEqual(valuesOf(t, 'foreground'), t.sets.color);
  assert.equal(attributeOf(t, 'foreground'), 'fg');
  assert.equal(attributeOf(t, 'fontSize'), 'font-size');
  assert.equal(compact('0.5rem'), '.5rem');
  assert.equal(compact('16 / 9'), '16/9');
});

test('the source is checked: a color without its static value fails', () => {
  const t = JSON.parse(readFileSync(new URL('../../design-tokens.json', import.meta.url), 'utf8'));
  delete t.colors.accent.static;
  assert.throws(() => load(JSON.stringify(t)), /colors\.accent\.static/);
  const u = JSON.parse(readFileSync(new URL('../../design-tokens.json', import.meta.url), 'utf8'));
  u.tokens.spacing.values.push('xxl');
  assert.throws(() => load(JSON.stringify(u)), /space must be/);
});
