// MudTail Bootstrapper: the generator. For a selection, it writes one stylesheet and one script that hold the core and
// the selected parts, and nothing else:
//
//   CSS  a generated SCSS entry that @uses the core and each selected partial, compiled by sass (the same sass the
//        full build uses). Parts that are not @used are not emitted, so their selectors are simply not in the output.
//   JS   a generated module that re-exports the core (src/lite/index.js) and each selected plugin entry, bundled by
//        vite (rolldown) into one minified ES module. Unused code is removed by the bundler's tree-shaking; gsap, lucide
//        and monaco-editor stay external, as they do in the lite build.
//
// Output, per bundle:   <out>/<name>/<name>.css, <name>/<name>.js, <name>/report.json (selection and sizes).

import { mkdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { gzipSync } from 'node:zlib';
import * as sass from 'sass';
import { build } from 'vite';
import { CORE } from './manifest.mjs';
import { resolveSelection } from './resolve.mjs';

export const PACKAGE_ROOT = fileURLToPath(new URL('../../', import.meta.url));
const SRC = path.join(PACKAGE_ROOT, 'src');
const STYLES = path.join(SRC, 'styles');
export const DEFAULT_OUT = path.join(PACKAGE_ROOT, 'dist', 'bootstrap');

const posix = (p) => p.split(path.sep).join('/');

/**
 * The SCSS entry for a selection: the core, then each selected partial, in manifest order. A partial's namespace is its
 * whole path: sass's default is the file name, which a part's lite stylesheet and its pack may share.
 */
export function scssEntry(cssEntries) {
  const parts = cssEntries.map((entry) => `@use "${entry}" as ${entry.replaceAll('/', '-')};`);
  return [...CORE.css.map((entry) => `@use "${entry}";`), ...parts].join('\n') + '\n';
}

/** The JS entry for a selection: the core's public exports, then each selected plugin's. Paths are relative to it. */
export function jsEntry(jsEntries, entryFile) {
  const from = (target) => {
    const rel = posix(path.relative(path.dirname(entryFile), path.join(SRC, target)));
    return rel.startsWith('.') ? rel : `./${rel}`;
  };
  return [...CORE.js, ...jsEntries].map((target) => `export * from "${from(target)}";`).join('\n') + '\n';
}

function sizeOf(file) {
  const buf = readFileSync(file);
  return { bytes: buf.length, gzip: gzipSync(buf).length };
}

/**
 * Builds one bundle. `name` is a lowercase id used for the folder and the file names. `components` is a list of
 * component ids (requires are added). Returns the paths, the selection and the sizes.
 */
export async function buildBundle({ name, components = [], out = DEFAULT_OUT, minify = true } = {}) {
  if (!/^[a-z0-9][a-z0-9-]*$/.test(name ?? '')) throw new Error(`bundle name "${name}" must be lowercase letters, digits and dashes`);
  const selection = resolveSelection(components);
  const dir = path.join(out, name);
  const cssFile = path.join(dir, `${name}.css`);
  const jsFile = path.join(dir, `${name}.js`);

  rmSync(dir, { recursive: true, force: true });
  mkdirSync(dir, { recursive: true });

  // CSS: sass compiles the entry. The core comes first, so the theme tokens precede every part's rules.
  const css = sass.compileString(scssEntry(selection.cssEntries), {
    loadPaths: [STYLES],
    style: 'compressed',
    quietDeps: true,
  }).css;
  writeFileSync(cssFile, css);

  // JS: the entry lives in a work folder inside dist/ (so the bundler resolves gsap and lucide the same way the lite
  // build does), and is removed after the bundle is written.
  const work = path.join(out, '.work');
  mkdirSync(work, { recursive: true });
  const entry = path.join(work, `${name}.entry.js`);
  writeFileSync(entry, jsEntry(selection.jsEntries, entry));
  try {
    await build({
      configFile: false,
      root: PACKAGE_ROOT,
      publicDir: false,
      logLevel: 'warn',
      build: {
        outDir: dir,
        emptyOutDir: false,
        minify,
        sourcemap: false,
        target: 'es2022',
        lib: { entry, formats: ['es'], fileName: () => `${name}.js` },
        rolldownOptions: {
          external: [/^gsap($|\/)/, /^lucide($|\/)/, /^monaco-editor($|\/)/],
          // The source is marked side-effectful (package.json lists only the built files), so a module's own
          // registrations run; unused exports and the code only they reach are still removed.
          treeshake: { moduleSideEffects: (id) => id.startsWith(SRC) },
        },
      },
    });
  } finally {
    rmSync(entry, { force: true });
  }

  const sizes = { css: sizeOf(cssFile), js: sizeOf(jsFile) };
  const report = {
    name,
    requested: selection.requested,
    selected: selection.selected,
    added: selection.added,
    markers: selection.markers,
    sizes,
  };
  writeFileSync(path.join(dir, 'report.json'), JSON.stringify(report, null, 2) + '\n');
  return { name, dir, cssFile, jsFile, selection, sizes, report };
}
