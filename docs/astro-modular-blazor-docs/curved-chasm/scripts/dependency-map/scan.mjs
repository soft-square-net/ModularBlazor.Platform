#!/usr/bin/env node
// Scans the Platform's module repositories and writes what it finds to src/data/dependency-map/scan.json.
//
//   node scripts/dependency-map/scan.mjs <root> [--repo <id>=<path>]... [--out <file>]
//
// <root> is the folder that holds the module repos side by side, e.g. D:\ASP\Claude\ModularBlazor
// (Module.Content, Module.Seo, ...) or a folder of GitHub clones (modularblazor.module.content, ...).
// --repo adds a repo that does not follow the naming rule, e.g. --repo tasks=./Module.Tasks.
//
// What is read, per module repo (only under src/, never tests, bin or obj):
//   sdk      global.json  msbuild-sdks -> soft.square.net.ModularBlazor.Module.Sdk version
//   build    *.csproj     PackageReference to another module's package, version resolved from MSBuild properties
//   http     *.cs/*.razor string literals that contain api/<module>/ (comments and generated clients skipped)
//   event    *.cs         <Module>Events.X / <Module>EventTypes.X constants and "<prefix>.<name>.v1" literals
//   picker   *.cs/*.razor PickerCapabilities.X constants and "picker:<capability>" literals
// Only "sdk" and "build" are exact. The other three are candidates that update.mjs compares with the map.

import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import {
	moduleIdFromFolder, moduleIdFromPackage, nodeIdFromRoute, moduleIdFromEventPrefix,
	moduleIdFromEventClass, PICKER_OWNER,
} from './modules.mjs';

const here = path.dirname(fileURLToPath(import.meta.url));
const args = process.argv.slice(2);
let root = null;
let out = path.resolve(here, '../../src/data/dependency-map/scan.json');
const extra = {};
for (let i = 0; i < args.length; i++) {
	const a = args[i];
	if (a === '--out') out = path.resolve(args[++i]);
	else if (a === '--repo') { const [id, p] = args[++i].split('='); extra[id.toLowerCase()] = path.resolve(p); }
	else if (a === '-h' || a === '--help') { console.log(fs.readFileSync(fileURLToPath(import.meta.url), 'utf8').split('\n').slice(1, 20).join('\n')); process.exit(0); }
	else root = path.resolve(a);
}
if (!root && !Object.keys(extra).length) {
	console.error('usage: scan.mjs <root> [--repo <id>=<path>]... [--out <file>]');
	process.exit(2);
}

const repos = {};
if (root) {
	for (const d of fs.readdirSync(root, { withFileTypes: true })) {
		if (!d.isDirectory()) continue;
		const id = moduleIdFromFolder(d.name);
		if (id) repos[id] = path.join(root, d.name);
	}
}
Object.assign(repos, extra);

const SKIP_DIRS = new Set(['bin', 'obj', 'node_modules', '.git', 'tests', 'test', 'playground', 'eval', 'samples']);
function walk(dir, exts, acc = []) {
	if (!fs.existsSync(dir)) return acc;
	for (const d of fs.readdirSync(dir, { withFileTypes: true })) {
		if (d.isDirectory()) {
			if (!SKIP_DIRS.has(d.name.toLowerCase()) && !/generated/i.test(d.name)) walk(path.join(dir, d.name), exts, acc);
		} else if (exts.some((e) => d.name.endsWith(e)) && !/\.g\.cs$|\.Designer\.cs$/.test(d.name)) {
			acc.push(path.join(dir, d.name));
		}
	}
	return acc;
}
const rel = (repo, f) => path.relative(path.join(repo, 'src'), f).split(path.sep).join('/');
const read = (f) => fs.readFileSync(f, 'utf8');

/** MSBuild properties from every Directory.Build.props / Directory.Packages.props in the repo. */
function msbuildProps(repo) {
	const props = {};
	const central = {};
	const files = [];
	(function find(dir, depth) {
		if (depth > 4 || !fs.existsSync(dir)) return;
		for (const d of fs.readdirSync(dir, { withFileTypes: true })) {
			if (d.isDirectory() && !SKIP_DIRS.has(d.name.toLowerCase())) find(path.join(dir, d.name), depth + 1);
			else if (/^Directory\.(Build|Packages)\.props$/.test(d.name)) files.push(path.join(dir, d.name));
		}
	})(repo, 0);
	for (const f of files) {
		const x = read(f);
		for (const m of x.matchAll(/<([A-Za-z_][\w.]*Version)(?:\s[^>]*)?>([^<$]+)<\/\1>/g)) props[m[1]] ??= m[2].trim();
		for (const m of x.matchAll(/<PackageVersion\s+Include="([^"]+)"\s+Version="([^"]+)"/g)) central[m[1]] = m[2];
	}
	return { props, central };
}
const resolve = (v, { props }) => v?.replace(/\$\(([\w.]+)\)/g, (_, n) => props[n] ?? `$(${n})`);

function stripComments(src) {
	return src
		.replace(/\/\*[\s\S]*?\*\//g, '')
		.replace(/@\*[\s\S]*?\*@/g, '')
		.split('\n').map((l) => l.replace(/(^|[^:"])\/\/.*$/, '$1')).join('\n');
}

const result = { scannedOn: new Date().toISOString().slice(0, 10), repos: {}, sdk: {}, build: [], http: [], event: [], picker: [] };
const add = (list, key, item, file) => {
	let e = list.find((x) => x.from === item.from && x.to === item.to && (x.what ?? '') === (item.what ?? ''));
	if (!e) list.push((e = { ...item, files: [] }));
	if (file && !e.files.includes(file)) e.files.push(file);
	if (key) (e.items ??= []).includes(key) || e.items.push(key);
};

for (const [id, repo] of Object.entries(repos).sort()) {
	if (!fs.existsSync(path.join(repo, 'src'))) {
		// An empty checkout (e.g. a bundle cloned without a branch) would look like a module with no dependencies.
		console.warn(`  skipped ${id}: no src/ folder in ${repo}`);
		continue;
	}
	result.repos[id] = path.basename(repo);

	// sdk
	const gj = path.join(repo, 'global.json');
	if (fs.existsSync(gj)) {
		const sdks = JSON.parse(read(gj))['msbuild-sdks'] ?? {};
		const v = Object.entries(sdks).find(([k]) => /ModularBlazor\.Module\.Sdk$/.test(k))?.[1];
		if (v) result.sdk[id] = v;
	}

	// build
	const ctx = msbuildProps(repo);
	const pkgs = {};
	for (const f of walk(path.join(repo, 'src'), ['.csproj'])) {
		for (const m of read(f).matchAll(/<PackageReference\s+Include="([^"]+)"(?:\s+Version="([^"]*)")?/g)) {
			const to = moduleIdFromPackage(m[1]);
			if (!to || to === id) continue;
			const version = resolve(m[2], ctx) ?? ctx.central[m[1]] ?? '?';
			const k = `${to}`;
			(pkgs[k] ??= { packages: new Set(), versions: new Set(), files: new Set() });
			pkgs[k].packages.add(m[1].replace(/^soft\.square\.net\./, ''));
			pkgs[k].versions.add(version);
			pkgs[k].files.add(path.basename(f));
		}
	}
	for (const [to, p] of Object.entries(pkgs)) {
		result.build.push({
			from: id, to,
			what: `${[...p.packages].sort().join(' + ')} ${[...p.versions].join(' / ')}`,
			where: [...p.files].sort().join(', '),
		});
	}

	// http, event, picker
	for (const f of walk(path.join(repo, 'src'), ['.cs', '.razor'])) {
		const raw = read(f);
		if (/<auto-generated|NSwag/i.test(raw.slice(0, 2000))) continue;
		const src = stripComments(raw);
		const r = rel(repo, f);
		for (const m of src.matchAll(/"[^"\n]*?\bapi\/([a-z]+)\b[^"\n]*"/gi)) {
			const to = nodeIdFromRoute(m[1]);
			if (to && to !== id) add(result.http, `api/${m[1].toLowerCase()}`, { from: id, to }, r);
		}
		for (const m of src.matchAll(/\b([A-Z][A-Za-z]*?)Event(?:s|Types)\.([A-Z]\w*)/g)) {
			const to = moduleIdFromEventClass(m[1]);
			if (to && to !== id) add(result.event, `${m[1]}Events.${m[2]}`, { from: id, to }, r);
			else if (m[1] === 'WorkItem') add(result.event, `WorkItemEvents.${m[2]}`, { from: id, to: '*' }, r);
		}
		for (const m of src.matchAll(/"([a-z]+)\.([a-z0-9*-]+)\.v\d+"/g)) {
			const to = moduleIdFromEventPrefix(m[1]);
			if (to && to !== id) add(result.event, m[0].slice(1, -1), { from: id, to }, r);
		}
		for (const m of src.matchAll(/"picker:([a-z]+)"|\bPickerCapabilities\.([A-Z]\w*)/g)) {
			const cap = (m[1] ?? m[2]).toLowerCase();
			const to = PICKER_OWNER[cap];
			if (to && to !== id) add(result.picker, `picker:${cap}`, { from: id, to }, r);
		}
	}
}

const sort = (l) => l.sort((a, b) => a.from.localeCompare(b.from) || a.to.localeCompare(b.to));
['build', 'http', 'event', 'picker'].forEach((k) => sort(result[k]));
fs.mkdirSync(path.dirname(out), { recursive: true });
fs.writeFileSync(out, JSON.stringify(result, null, '\t') + '\n');
console.log(`Scanned ${Object.keys(result.repos).length} module repos -> ${path.relative(process.cwd(), out)}`);
console.log(`  sdk ${Object.keys(result.sdk).length}, build ${result.build.length}, http ${result.http.length}, event ${result.event.length}, picker ${result.picker.length}`);
const missing = ['site', 'readers', 'elsa', 'contentdesigner', 'newsroom', 'ai', 'seo', 'content', 'impersonation', 'tasks', 'shifts', 'storage', 'keywords', 'taxonomies', 'dynamicfields', 'organization'].filter((m) => !result.repos[m]);
if (missing.length) console.log(`  not found (their edges stay as they are on the map): ${missing.join(', ')}`);
