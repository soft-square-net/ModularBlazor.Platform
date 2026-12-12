// The lite stylesheet (mudtail.lite.scss): the core only, with every other part as a plugin in ./plugins. Compiled with
// the sass package (a devDependency), so `npm test` checks what the build writes to dist/. Plain Node: node --test.
import test from 'node:test';
import assert from 'node:assert/strict';
import { readdirSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import * as sass from 'sass';

const lite = new URL('./mudtail.lite.scss', import.meta.url);
const pluginsDir = new URL('./plugins/', import.meta.url);
const full = new URL('../mudtail.scss', import.meta.url);
const compile = (url) => sass.compile(fileURLToPath(url), { style: 'compressed' }).css;

const liteCss = compile(lite);
const plugins = readdirSync(fileURLToPath(pluginsDir)).filter((f) => f.endsWith('.scss')).map((f) => f.slice(0, -5));

test('the lite build keeps the core: layout, typography, buttons, forms, cards and the theme tokens', () => {
  for (const selector of ['.mud-button-root', '.mud-card', '.mud-input-control', '.mud-ripple-span']) {
    assert.ok(liteCss.includes(selector), `${selector} is in the lite build`);
  }
  assert.match(liteCss, /--mud-[a-z-]+:/, 'theme tokens are declared');
  assert.match(liteCss, /data-theme=["']?dark/, 'the dark theme is in the lite build');
});

test('the lite build leaves out the data table and the other plugins', () => {
  for (const selector of ['.mud-datatable', '.mud-dialog', '.mud-tabs', '.mud-drawer', '.mud-appbar', '.mud-accordion', '.mud-progress', '.mud-loading']) {
    assert.ok(!liteCss.includes(selector), `${selector} is not in the lite build`);
  }
});

test('every plugin compiles to its own non-empty stylesheet', () => {
  assert.ok(plugins.includes('datatable') && plugins.length >= 13, `plugins found: ${plugins.join(', ')}`);
  for (const name of plugins) {
    assert.ok(compile(new URL(`${name}.scss`, pluginsDir)).length > 100, `plugin ${name}`);
  }
});

test('a plugin brought back with one @use line adds its rules to the lite build', () => {
  const css = sass.compileString('@use "plugins/datatable";', { url: lite, style: 'compressed' }).css;
  assert.ok(css.includes('.mud-datatable'), 'the data table rules are there');
});

test('the full build still has the data table and the other plugins', () => {
  const fullCss = compile(full);
  for (const selector of ['.mud-datatable', '.mud-dialog', '.mud-tabs', '.mud-progress']) {
    assert.ok(fullCss.includes(selector), `${selector} is in the full build`);
  }
});
