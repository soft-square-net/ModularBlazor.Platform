// Every class a lite script part uses has its rules in the CSS a page loads with that part: mudtail.lite.css, the
// part's own sheet (src/styles/lite/plugins/<name>.scss, or the pack src/styles/packs/<name>.scss), and the sheets its
// header names when it draws another part's markup:
//
//   // Also needs stylesheets: dialogs, loading
//
// "Uses" is read from the source: class names in the modules the part adds to the core. A name counts only when the
// full stylesheet has rules for it, so plain hooks (names no stylesheet mentions) pass. Plain Node: node --test.
import test from 'node:test';
import assert from 'node:assert/strict';
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { fileURLToPath, pathToFileURL } from 'node:url';
import * as sass from 'sass';

const src = (p) => fileURLToPath(new URL(`../${p}`, import.meta.url)); // src/<p>
const rel = (file) => file.slice(src('').length).replace(/\\/g, '/');
const plugins = readdirSync(src('lite/plugins')).filter((f) => f.endsWith('.js')).map((f) => f.slice(0, -3));

// Helpers that draw nothing: importing only these from a component does not bring in its markup.
const DRAWS_NOTHING = new Set(['toneColor', 'colorForValue']);

// ---------- what a stylesheet defines ----------

/** The class names a stylesheet has rules for. A class named only inside :not() is excluded there, not styled. */
function styledClasses(css) {
  const bare = css.replace(/\/\*[\s\S]*?\*\//g, '').replace(/:not\([^()]*\)/g, '');
  const names = new Set();
  for (const part of bare.split(/[};]/)) { // split, not one regex: Monaco's sheet holds a font as one very long value
    for (const selector of part.split('{').slice(0, -1)) {
      for (const [, name] of selector.matchAll(/\.(mud-[\w-]+)/g)) names.add(name);
    }
  }
  return names;
}

const compiled = new Map();
function sheet(path) {
  if (!compiled.has(path)) compiled.set(path, styledClasses(sass.compile(src(`styles/${path}.scss`)).css));
  return compiled.get(path);
}

/** A part's sheet: its lite plugin, or its pack; null when it has neither. */
const sheetOf = (name) => [`lite/plugins/${name}`, `packs/${name}`].find((p) => existsSync(src(`styles/${p}.scss`))) ?? null;

const full = sheet('mudtail');
const core = sheet('lite/mudtail.lite');

// ---------- what a script uses ----------

const withoutComments = (code) => code.replace(/\/\*[\s\S]*?\*\//g, '').replace(/(^|\s)\/\/.*$/gm, '$1');

/**
 * The class names in a script's strings. A name after a dot is a selector (it looks an element up, or is CSS text),
 * so it is not a use. `mud-tone-${tone}` and 'mud-tone-' + tone give the prefix 'mud-tone-'.
 */
function usedClasses(code) {
  return new Set([...withoutComments(code).matchAll(/(?<![\w.-])mud-[\w-]*/g)].map((m) => m[0]));
}

/** The used names that the full stylesheet styles and `available` does not. */
function unstyled(used, available) {
  const has = (set, name) => (name.endsWith('-') ? [...set].some((c) => c.startsWith(name)) : set.has(name));
  return [...used].filter((name) => has(full, name) && !has(available, name));
}

/** Every module reachable from an entry through relative imports, leaving out those in `skip`. */
function modules(entry, skip = new Set()) {
  const seen = new Set();
  const visit = (file) => {
    if (seen.has(file) || skip.has(file) || !existsSync(file)) return;
    seen.add(file);
    const code = withoutComments(readFileSync(file, 'utf8'));
    for (const [, names, spec] of code.matchAll(/(?:\b(?:import|export)\s*([^;'"()]*?)\s*from|\bimport\s*\(?)\s*['"](\.[^'"]+)['"]/g)) {
      const list = names?.match(/^\{([^}]*)\}$/)?.[1].split(',').map((n) => n.trim().split(/\s+as\s+/)[0]).filter(Boolean);
      if (list?.every((n) => DRAWS_NOTHING.has(n))) continue;
      visit(fileURLToPath(new URL(spec, pathToFileURL(file))));
    }
  };
  visit(entry);
  return seen;
}

/** The sheets an entry's header names after "Also needs stylesheets:". */
function declared(entry) {
  const line = readFileSync(entry, 'utf8').match(/^\/\/ Also needs stylesheets: (.+)$/m);
  return line ? line[1].replace(/\s*\(.*$/, '').replace(/\.$/, '').split(/,\s*/) : [];
}

/** Unstyled classes of an entry, as "class (module)" lines, given the sheets on the page. */
function missing(files, sheets) {
  const available = new Set([...core, ...sheets.flatMap((s) => [...sheet(s)])]);
  return [...files].flatMap((file) => unstyled(usedClasses(readFileSync(file, 'utf8')), available).map((c) => `${c} (${rel(file)})`));
}

function checkEntry(name, entry, own, files) {
  const extra = declared(entry);
  for (const s of extra) assert.ok(sheetOf(s), `${name}: "${s}" in its header is a lite plugin or a pack`);
  const sheets = [...own, ...extra.map(sheetOf)];
  assert.deepEqual(missing(files, sheets), [],
    `${name}: move these rules to its own stylesheet (or the lite core), or name the sheet that has them in its header`);
  for (const s of extra) {
    assert.notDeepEqual(missing(files, sheets.filter((x) => x !== sheetOf(s))), [], `${name}: its header names "${s}", which it does not need`);
  }
}

// ---------- the tests ----------

const coreFiles = modules(src('lite/index.js'));

test('the checks see what they should (control)', () => {
  assert.deepEqual([...styledClasses('.mud-a:not(.mud-b) > .mud-c{top:0}@media print{.mud-d{top:0.5px}}')], ['mud-a', 'mud-c', 'mud-d']);
  assert.deepEqual([...usedClasses("el.className = `mud-a mud-b-${x}`; q('.mud-c'); // mud-d\n")], ['mud-a', 'mud-b-']);
  assert.ok(coreFiles.has(src('components/MudTooltip.js')), 'the tooltip is in the lite core');
  assert.ok(modules(src('lite/plugins/explorer.js')).has(src('components/MudTreeView.js')), 'the walk follows imports');
  assert.ok(!modules(src('lite/plugins/loading.js')).has(src('components/MudProgress.js')), 'a colour helper brings in no markup');
  // A class whose sheet is not on the page is reported.
  assert.ok(missing([src('components/MudTabs.js')], []).length > 0);
});

test('the lite core styles the classes its own script uses', () => {
  checkEntry('lite core', src('lite/index.js'), [], coreFiles);
});

for (const name of plugins) {
  test(`the ${name} part's stylesheet has the classes its script uses`, () => {
    const entry = src(`lite/plugins/${name}.js`);
    const own = sheetOf(name);
    assert.ok(own, `${name} has a stylesheet of its own`);
    checkEntry(name, entry, [own], modules(entry, coreFiles));
  });
}

test('the tooltip, the autocomplete and the screen-reader text are styled where their scripts are', () => {
  assert.ok(core.has('mud-tooltip') && core.has('mud-sr-only'), 'in mudtail.lite.css');
  assert.ok(sheet('lite/plugins/lookups').has('mud-autocomplete-popover'), 'in lite/plugins/lookups.css');
  for (const path of ['mudtail', 'mudtail.core']) {
    for (const c of ['mud-tooltip', 'mud-sr-only', 'mud-autocomplete-popover']) assert.ok(sheet(path).has(c), `${c} is in ${path}.css`);
  }
});
