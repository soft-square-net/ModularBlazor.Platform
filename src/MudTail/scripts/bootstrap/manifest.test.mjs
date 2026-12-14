// The component manifest (manifest.mjs) against the source tree: every file it names exists, every lite plugin and pack
// is listed, and each component's JavaScript imports only what its declared requires provide. Plain Node: node --test.
import test from 'node:test';
import assert from 'node:assert/strict';
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { COMPONENTS, CORE } from './manifest.mjs';
import { resolveSelection } from './resolve.mjs';
import { PACKAGE_ROOT } from './build.mjs';

const SRC = path.join(PACKAGE_ROOT, 'src');
const STYLES = path.join(SRC, 'styles');
const rel = (file) => path.relative(PACKAGE_ROOT, file).split(path.sep).join('/');

/** The relative imports of a source file (static, re-exports and dynamic), as absolute paths. */
function importsOf(file) {
  const text = readFileSync(file, 'utf8');
  return [...text.matchAll(/(?:\bfrom|\bimport)\s*\(?\s*["'](\.[^"']+)["']/g)]
    .map((m) => fileURLToPath(new URL(m[1], pathToFileURL(file))));
}

/** Every file reached from the entries through relative imports. */
function reachable(entries) {
  const seen = new Set();
  const visit = (file) => {
    if (seen.has(file) || !existsSync(file)) return;
    seen.add(file);
    for (const next of importsOf(file)) visit(next);
  };
  for (const entry of entries) visit(entry);
  return seen;
}

const jsAbs = (entries) => entries.map((e) => path.join(SRC, e));
const coreFiles = reachable(jsAbs(CORE.js));

test('every stylesheet and script the manifest names exists', () => {
  for (const c of COMPONENTS) {
    for (const css of c.css) {
      assert.ok(existsSync(path.join(STYLES, `${css}.scss`)), `${c.id}: styles/${css}.scss`);
    }
    for (const js of c.js) assert.ok(existsSync(path.join(SRC, js)), `${c.id}: src/${js}`);
    for (const m of c.modules) assert.ok(existsSync(path.join(SRC, m)), `${c.id}: src/${m}`);
  }
  for (const css of CORE.css) assert.ok(existsSync(path.join(STYLES, `${css}.scss`)), `core: styles/${css}.scss`);
  for (const js of CORE.js) assert.ok(existsSync(path.join(SRC, js)), `core: src/${js}`);
});

test('the manifest lists every lite plugin and every pack, so none is left out of the choice', () => {
  const css = new Set(COMPONENTS.flatMap((c) => c.css));
  const js = new Set(COMPONENTS.flatMap((c) => c.js));
  for (const f of readdirSync(path.join(STYLES, 'lite/plugins'))) {
    if (f.endsWith('.scss')) assert.ok(css.has(`lite/plugins/${f.slice(0, -5)}`), `lite plugin style ${f} is in the manifest`);
  }
  for (const f of readdirSync(path.join(STYLES, 'packs'))) {
    if (f.endsWith('.scss')) assert.ok(css.has(`packs/${f.slice(0, -5)}`), `pack ${f} is in the manifest`);
  }
  for (const f of readdirSync(path.join(SRC, 'lite/plugins'))) {
    if (f.endsWith('.js')) assert.ok(js.has(`lite/plugins/${f}`), `lite plugin script ${f} is in the manifest`);
  }
});

test('ids are unique and every require names a component', () => {
  const ids = COMPONENTS.map((c) => c.id);
  assert.equal(new Set(ids).size, ids.length, 'unique ids');
  for (const c of COMPONENTS) {
    for (const dep of c.requires) assert.ok(ids.includes(dep), `${c.id} requires ${dep}`);
    assert.ok(c.markers.css.length + c.markers.js.length > 0, `${c.id} has at least one marker`);
    assert.ok(c.css.length + c.js.length > 0, `${c.id} contributes a stylesheet or a script`);
  }
  // Resolving every component at once also checks the requires form no cycle.
  assert.equal(resolveSelection(ids).selected.length, ids.length);
});

test('each component imports only its own modules and the modules of what it requires (JavaScript)', () => {
  const owner = new Map();
  for (const c of COMPONENTS) for (const m of c.modules) owner.set(path.join(SRC, m), c.id);

  for (const c of COMPONENTS.filter((c) => c.js.length)) {
    const closure = resolveSelection([c.id]).selected; // c and its requires, transitively
    const allowed = new Set(closure);
    const reached = reachable(jsAbs(c.js)).values();
    for (const file of reached) {
      if (coreFiles.has(file)) continue;
      const who = owner.get(file);
      if (!who) continue; // a shared helper, not owned by a component
      assert.ok(allowed.has(who), `${c.id} imports ${rel(file)} (owned by ${who}), which it does not require`);
    }
  }
});
