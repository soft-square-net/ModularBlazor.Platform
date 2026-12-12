// What a bundler keeps of the library. package.json's "sideEffects" tells it which files run code on import; a file
// that does and is not listed there is silently left out of builds (the dev server keeps it), which is how the Arabic
// catalog once went missing from the demo and from dist/mudtail.js. Each case bundles a small consumer of an entry.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { existsSync } from 'node:fs';
import path from 'node:path';
import { build } from 'vite';
import arabic from './locales/ar.js';

const src = import.meta.dirname;

async function bundle(entry, names) {
  const file = JSON.stringify(path.join(src, entry).replace(/\\/g, '/'));
  // Using the imports keeps them: an unused import would be dropped with or without sideEffects.
  const code = names
    ? `import { ${names} } from ${file}; globalThis.used = [${names}];`
    : `import * as used from ${file}; globalThis.used = used;`;
  const result = await build({
    configFile: false,
    root: path.dirname(src),
    logLevel: 'silent',
    publicDir: false,
    plugins: [{
      name: 'consumer',
      resolveId: (id) => (id === 'virtual:consumer' ? '\0consumer' : null),
      load: (id) => (id === '\0consumer' ? code : null),
    }],
    build: {
      write: false,
      minify: false,
      rolldownOptions: {
        input: 'virtual:consumer',
        external: [/^gsap($|\/)/, /^lucide($|\/)/, /^monaco-editor($|\/)/],
      },
    },
  });
  return [result].flat().flatMap((r) => r.output).map((o) => o.code ?? '').join('\n');
}

const cases = [
  ['the main entry', 'index.js', 't, setLocale'],
  ['the Blazor entry', 'blazor.js'],
  ['the Lite entry', 'lite/index.js', 't, setLocale'],
];

for (const [name, entry, names] of cases) {
  test(`${name} keeps the Arabic catalog`, async () => {
    const out = await bundle(entry, names);
    for (const key of ['common.close', 'window.minimize']) {
      assert.ok(out.includes(arabic[key]), `the Arabic text of '${key}' is not in the bundle of src/${entry}`);
    }
  });
}

for (const entry of ['index.js', 'blazor.js', 'lite/plugins/explorer.js']) {
  test(`${entry} keeps the file explorer's English plural forms`, async () => {
    const out = await bundle(entry);
    assert.ok(out.includes('{count} item selected'), `src/explorer/messages.js is not in the bundle of src/${entry}`);
  });
}

// The same for the built package, which is what another project's bundler sees. CI builds it first; without a build
// these are skipped.
for (const entry of ['mudtail.js', 'mudtail.blazor.js', 'mudtail.lite.js']) {
  const built = existsSync(path.join(src, '../dist', entry));
  test(`dist/${entry} keeps the Arabic catalog for a consumer`, { skip: !built && 'not built' }, async () => {
    const out = await bundle(`../dist/${entry}`, 't, setLocale');
    assert.ok(out.includes(arabic['common.close']), `the Arabic catalog is not in the bundle of dist/${entry}`);
  });
}
