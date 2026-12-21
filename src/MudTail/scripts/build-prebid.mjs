// Builds the custom Prebid.js for the MudTail ads plugin: dist/mudtail.prebid.js (a classic script that defines
// window.pbjs; the plugin loads it lazily, only for pages whose config has prebid.enabled).
//
//   npm run build:prebid                          modules from src/ads/prebid/build.config.mjs
//   PREBID_BIDDERS=rubiconBidAdapter npm run build:prebid   extra browser bidders for this build
//
// Our own modules (LOCAL_MODULES in build.config.mjs, today the `house` bidder) are copied into the Prebid tree before the build.
//
// Prebid is not a dependency of MudTail: its release is installed once into node_modules/.cache/mudtail-prebid
// (about 400 packages, a few minutes) and its own gulp build produces the file. Needs Node >= 24.

import { existsSync, mkdirSync, writeFileSync, readFileSync, copyFileSync } from 'node:fs';
import { spawnSync } from 'node:child_process';
import path from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const { PREBID_VERSION, CORE_MODULES, BROWSER_BIDDERS, LOCAL_FILES, LOCAL_MODULES } = await import(pathToFileURL(path.join(root, 'src/ads/prebid/build.config.mjs')).href);

const cache = path.join(root, 'node_modules/.cache/mudtail-prebid');
const prebidDir = path.join(cache, 'node_modules/prebid.js');
const npm = process.platform === 'win32' ? 'npm.cmd' : 'npm';
const run = (cmd, args, cwd) => {
  const r = spawnSync(cmd, args, { cwd, stdio: 'inherit', shell: process.platform === 'win32' });
  if (r.status !== 0) throw new Error(`${cmd} ${args.join(' ')} failed (${r.status})`);
};

const installed = () => existsSync(path.join(prebidDir, 'package.json')) && JSON.parse(readFileSync(path.join(prebidDir, 'package.json'), 'utf8')).version === PREBID_VERSION;
if (!installed()) {
  mkdirSync(cache, { recursive: true });
  writeFileSync(path.join(cache, 'package.json'), '{"name":"mudtail-prebid-build","private":true}\n');
  run(npm, ['install', `prebid.js@${PREBID_VERSION}`, '--no-audit', '--no-fund', '--ignore-scripts'], cache);
}
if (!existsSync(path.join(prebidDir, 'node_modules/gulp'))) {
  // Prebid's gulp build needs its devDependencies
  run(npm, ['install', '--no-audit', '--no-fund', '--ignore-scripts', '--no-package-lock'], prebidDir);
}
// Prebid ships no lock file, and its type-check (part of the build) fails on the newest TypeScript: use a 5.8 release
if (!readFileSync(path.join(prebidDir, 'node_modules/typescript/package.json'), 'utf8').includes('"version": "5.8.')) {
  run(npm, ['install', 'typescript@5.8.3', '--no-save', '--no-audit', '--no-fund', '--ignore-scripts', '--no-package-lock'], prebidDir);
}

const extra = (process.env.PREBID_BIDDERS ?? '').split(',').map((s) => s.trim()).filter(Boolean);
const modules = [...new Set([...CORE_MODULES, ...LOCAL_MODULES, ...BROWSER_BIDDERS, ...extra])];
// Our own modules (the `house` bidder) go into Prebid's tree first: gulp finds them like any module of its own
for (const { from, to } of LOCAL_FILES) {
  const target = path.join(prebidDir, to);
  mkdirSync(path.dirname(target), { recursive: true });
  copyFileSync(path.join(root, 'src/ads/prebid', from), target);
}
console.log(`Prebid.js ${PREBID_VERSION}: ${modules.join(', ')}`);
run(process.execPath, [path.join(prebidDir, 'node_modules/gulp/bin/gulp.js'), 'build', `--modules=${modules.join(',')}`], prebidDir);

const built = path.join(prebidDir, 'build/dist/prebid.js');
if (!existsSync(built)) throw new Error(`the Prebid build did not produce ${built}`);
mkdirSync(path.join(root, 'dist'), { recursive: true });
copyFileSync(built, path.join(root, 'dist/mudtail.prebid.js'));
const size = readFileSync(built).length;
console.log(`dist/mudtail.prebid.js: ${(size / 1024).toFixed(0)} kB (${modules.length} modules)`);
