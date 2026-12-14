// The generator (build.mjs) end to end, with real sass and vite builds. Every part is built alone and checked against
// the rest: its markers are in its bundle, and no marker of a part it does not require is. The sample bundles are
// checked the same way, plus their exports and sizes. A stylesheet marker is looked for in the CSS, a script marker in
// the JS (see manifest.mjs). Plain Node: node --test (about 15 seconds).
import test, { before } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import path from 'node:path';
import { COMPONENTS, CORE } from './manifest.mjs';
import { PACKAGE_ROOT, buildBundle, jsEntry, scssEntry } from './build.mjs';
import { resolveSelection } from './resolve.mjs';
import samples from './samples.json' with { type: 'json' };

const OUT = path.join(PACKAGE_ROOT, 'dist', 'bootstrap-test');
const built = new Map(); // bundle name -> { css, js, bytes }

async function make(name, components) {
  const result = await buildBundle({ name, components, out: OUT });
  const text = { css: readFileSync(result.cssFile, 'utf8'), js: readFileSync(result.jsFile, 'utf8') };
  built.set(name, text);
  return text;
}

/** Every marker of a component is in the bundle's channel: css markers in the CSS, js markers in the JS. */
const hasAll = (text, c) => c.markers.css.every((m) => text.css.includes(m)) && c.markers.js.every((m) => text.js.includes(m));
/** No marker of a component is in the bundle. */
const hasNone = (text, c) => c.markers.css.every((m) => !text.css.includes(m)) && c.markers.js.every((m) => !text.js.includes(m));

/** The names a bundle exports: the minified module ends with `export { a as Name, … };`. */
function exportsOf(js) {
  const tail = js.match(/export\s*\{([^}]*)\}\s*;?\s*$/);
  assert.ok(tail, 'the bundle ends with an export list');
  return new Set(tail[1].split(',').map((part) => part.trim().split(/\s+as\s+/).pop()).filter(Boolean));
}

before(async () => {
  await make('all', COMPONENTS.map((c) => c.id));
  for (const [name, ids] of Object.entries(samples)) await make(name, ids);
});

test('the bundle with every component has every marker in its channel (the markers are real)', () => {
  const all = built.get('all');
  for (const c of COMPONENTS) {
    assert.ok(hasAll(all, c), `${c.id}: markers ${JSON.stringify(c.markers)} are in the full bundle`);
  }
});

test('the core alone has the theme and the core script, and no part', () => {
  const core = built.get('core-only');
  for (const css of ['--mud-', '.mud-button-root', '.mud-sr-only']) assert.ok(core.css.includes(css), `core CSS has ${css}`);
  for (const c of COMPONENTS) assert.ok(hasNone(core, c), `core has no marker of ${c.id}`);
});

test('each part alone: its markers are in its bundle, and no marker of a part it does not require is', async () => {
  for (const c of COMPONENTS) {
    const text = await make(`only-${c.id}`, [c.id]);
    assert.ok(hasAll(text, c), `${c.id} bundle has its own markers`);
    const allowed = new Set(resolveSelection([c.id]).selected);
    for (const other of COMPONENTS) {
      if (allowed.has(other.id)) continue;
      assert.ok(hasNone(text, other), `${c.id} bundle contains no marker of ${other.id}`);
    }
  }
});

test('the news site bundle exports its parts and nothing from the parts it leaves out', () => {
  const names = exportsOf(built.get('news-site').js);
  for (const n of ['MudTabs', 'MudAccordion', 'MudDrawer', 'createStatCard', 'createMudButton', 't']) {
    assert.ok(names.has(n), `news-site exports ${n}`);
  }
  for (const n of ['MudDataTable', 'MudEditForm', 'openWindow', 'MudDock', 'MudTreeView']) {
    assert.ok(!names.has(n), `news-site does not export ${n}`);
  }
});

test('the admin grid bundle brings in the data table and the forms, dialogs, loading and progress it needs', () => {
  const grid = built.get('admin-grid');
  const names = exportsOf(grid.js);
  for (const n of ['MudDataTable', 'MudEditForm', 'MudDialog', 'MudProgressLinear', 'openWindow', 'createAutocomplete']) {
    assert.ok(names.has(n), `admin-grid exports ${n}`);
  }
  for (const marker of ['mud-datatable', 'mud-edit-form', 'mud-dialog-overlay', 'mud-spinner-dots', 'mud-progress-circular', 'mud-window-layer']) {
    assert.ok(grid.css.includes(marker) || grid.js.includes(marker), `admin-grid has ${marker}`);
  }
});

test('a sample bundle is smaller than the bundle with every part, in both CSS and JS', () => {
  const all = built.get('all');
  for (const name of ['news-site', 'admin-grid', 'core-only']) {
    const bundle = built.get(name);
    assert.ok(bundle.css.length > 0 && bundle.js.length > 0, `${name} wrote both files`);
    assert.ok(bundle.css.length < all.css.length, `${name} CSS is smaller than the full CSS`);
    assert.ok(bundle.js.length < all.js.length, `${name} JS is smaller than the full JS`);
  }
});

test('the generated entries are the core, then the selected parts, in order', () => {
  assert.equal(scssEntry([]).trim(), `@use "${CORE.css[0]}";`);
  const js = jsEntry(['lite/plugins/tabs.js'], path.join(PACKAGE_ROOT, 'dist/bootstrap/.work/x.entry.js'));
  const lines = js.trim().split('\n');
  assert.equal(lines[0], 'export * from "../../../src/lite/index.js";');
  assert.equal(lines[1], 'export * from "../../../src/lite/plugins/tabs.js";');
});
