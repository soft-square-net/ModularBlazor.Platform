// The lite JavaScript entry (src/lite/index.js, built to dist/mudtail.lite.js) and its plugin entries
// (src/lite/plugins/*.js, built to dist/lite/plugins/<name>.js). Plain Node: node --test.
// The source checks follow the import statements, so they need no build. The built checks run `vite build --mode lite`
// first (about a second), then read and load what it wrote.
import test, { before } from 'node:test';
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { fileURLToPath, pathToFileURL } from 'node:url';

const root = fileURLToPath(new URL('../../', import.meta.url)); // the MudTail package folder
const src = (p) => fileURLToPath(new URL(`../${p}`, import.meta.url)); // src/<p>
const dist = (p) => fileURLToPath(new URL(`../../dist/${p}`, import.meta.url));
const pluginNames = readdirSync(src('lite/plugins')).filter((f) => f.endsWith('.js')).map((f) => f.slice(0, -3));

// Parts that stay out of the lite core: the large areas, the data table, and the components that are lite plugins
// (their CSS is a plugin too). Matched against the path under src/.
const EXCLUDED_SOURCE = [
  /^areas\//, /^datatable\//, /^dock\//, /^explorer\//, /^image-editor\//, /^monaco\//, /^richtext\//, /^designer\//,
  /^video\//, /^ads\//, /^animator\//, /^windows\//, /^journal-entry-grid\//, /^calendar\//, /^task-calendar\//,
  /^components\/(MudDialog|MudDrawer|MudTabs|MudAccordion|MudLoading|MudProgress|MudEditForm|MudStatCard|MudAutocomplete|MudTreeView)\.js$/,
];

// Strings that only the excluded parts contain (checked in the built files). Each one must also be in its own
// plugin's file, so a marker that stops matching fails the test instead of passing silently.
const MARKERS = [
  { plugin: 'datatable', marker: 'mud-datatable' },
  { plugin: 'dock', marker: 'mud-dock' },
  { plugin: 'tree', marker: 'mud-tree' },
  { plugin: 'explorer', marker: 'mud-explorer' },
  { plugin: 'designer', marker: 'mud-canvas' },
  { plugin: 'richtext', marker: 'mud-richtext' },
  { plugin: 'monaco', marker: 'mud-monaco' },
  { plugin: 'image-editor', marker: 'mud-ie' },
  { plugin: 'journal-entry-grid', marker: 'mud-journal' },
  { plugin: 'calendar', marker: 'mud-calendar' },
  { plugin: 'task-calendar', marker: 'mud-tcal' },
];

// The import specifiers in a file: static imports, re-exports and dynamic import(). Relative ones are resolved.
function specifiersIn(file) {
  const text = readFileSync(file, 'utf8');
  return [...text.matchAll(/(?:\bfrom|\bimport)\s*\(?\s*["'](\.[^"']+)["']/g)].map((m) => m[1]);
}

// Every file reachable from an entry through relative imports (the source graph, or the built one).
function reachable(entry) {
  const seen = new Set();
  const visit = (file) => {
    if (seen.has(file) || !existsSync(file)) return;
    seen.add(file);
    for (const spec of specifiersIn(file)) visit(fileURLToPath(new URL(spec, pathToFileURL(file))));
  };
  visit(entry);
  return seen;
}

test('the lite core reaches none of the excluded parts (source)', () => {
  const files = reachable(src('lite/index.js'));
  assert.ok(files.has(src('core/i18n.js')) && files.has(src('behaviors/autoInit.js')), 'the walk reaches the core');
  const bad = [...files].filter((f) => EXCLUDED_SOURCE.some((re) => re.test(f.slice(src('').length).replace(/\\/g, '/'))));
  assert.deepEqual(bad.map((f) => f.slice(src('').length)), [], 'no excluded module is imported by the lite core');
});

test('every plugin entry re-exports only what its part of the full build exports', () => {
  for (const name of pluginNames) {
    const text = readFileSync(src(`lite/plugins/${name}.js`), 'utf8');
    assert.match(text, /export/, `${name} exports something`);
    assert.ok(text.includes(`'mudtail/lite/${name}'`), `${name} names its import in its header`);
  }
  assert.ok(pluginNames.length >= 18, `plugins: ${pluginNames.join(', ')}`);
});

test("a plugin's exports are in the full build, except richtext, whose header says so", async () => {
  const full = await import('../index.js');
  for (const name of pluginNames) {
    const absent = Object.keys(await import(`./plugins/${name}.js`)).filter((e) => !(e in full));
    const claims = readFileSync(src(`lite/plugins/${name}.js`), 'utf8').includes('Same exports as the full build');
    if (name === 'richtext') {
      assert.ok(absent.includes('MudRichText') && !claims, 'if the full build exports the editor now, correct the header and README');
    } else {
      assert.ok(claims, `${name} says it has the same exports`);
      assert.deepEqual(absent, [], `${name}: every export is in src/index.js`);
    }
  }
});

test('a plugin is named by a package export, and the lite entry is exported too', () => {
  const pkg = JSON.parse(readFileSync(new URL('../../package.json', import.meta.url), 'utf8'));
  assert.equal(pkg.exports['./lite'], './dist/mudtail.lite.js');
  assert.equal(pkg.exports['./lite/*'], './dist/lite/plugins/*.js');
  assert.match(pkg.scripts.build, /npm run build:lite\b/, 'npm run build runs the lite build');
  assert.equal(pkg.scripts['build:lite'], 'vite build --mode lite');
});

test.describe('built lite entry', { timeout: 120_000 }, () => {
  before(() => {
    execFileSync(process.execPath, [fileURLToPath(new URL('../../node_modules/vite/bin/vite.js', import.meta.url)), 'build', '--mode', 'lite'], { cwd: root, stdio: 'pipe' });
  });

  test('the built core closure has no excluded part, and each marker is in its own plugin', () => {
    const files = reachable(dist('mudtail.lite.js'));
    assert.ok(files.size > 3, 'the built core imports its chunks');
    const core = [...files].map((f) => readFileSync(f, 'utf8')).join('\n');
    for (const { plugin, marker } of MARKERS) {
      assert.ok(!core.includes(marker), `${marker} (${plugin}) is not in the lite core`);
      const own = readFileSync(dist(`lite/plugins/${plugin}.js`), 'utf8');
      const reach = [...reachable(dist(`lite/plugins/${plugin}.js`))].map((f) => readFileSync(f, 'utf8')).join('\n');
      assert.ok(reach.includes(marker), `${marker} is in the ${plugin} plugin (control)`);
      assert.ok(own.length > 0);
    }
  });

  test('each plugin entry loads from dist on its own', async () => {
    assert.ok(pluginNames.length >= 18);
    for (const name of pluginNames) {
      const mod = await import(pathToFileURL(dist(`lite/plugins/${name}.js`)).href);
      assert.ok(Object.keys(mod).length > 0, `${name} exports at least one name`);
    }
  });

  test('the core entry loads on its own and exports the core API, not the plugins', async () => {
    const core = await import(pathToFileURL(dist('mudtail.lite.js')).href);
    for (const name of ['t', 'setLocale', 'getIconSvg', 'autoInit', 'createMudButton', 'use', 'attachTooltip', 'createRipple']) {
      assert.ok(name in core, `${name} is in the lite core`);
    }
    for (const name of ['MudDataTable', 'MudDialog', 'MudDock', 'MudTabs', 'MudEditForm', 'MudMonaco', 'createAutocomplete']) {
      assert.ok(!(name in core), `${name} is not in the lite core`);
    }
  });
});
