#!/usr/bin/env node
// Applies scan.json to graph.json and reports drift between the code and the map.
//
//   node scripts/dependency-map/update.mjs [--check] [--scan <file>] [--graph <file>]
//
// Written to graph.json (only for modules that were scanned):
//   - each module's Module SDK version (node.sdk), which also drives the platform edges to Module.Sdk;
//   - every build-time edge (origin "scan"), replaced by what the csproj files say today.
// Reported, never written (these edges are curated by hand, because the code alone can't say what they mean):
//   - HTTP, event and picker edges the scan found in code that are not on the map;
//   - HTTP, event and picker edges on the map that the scan no longer finds.
// --check writes nothing and exits with code 1 when graph.json is out of date or any drift is found.

import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const args = process.argv.slice(2);
const opt = (n, d) => { const i = args.indexOf(n); return i >= 0 ? path.resolve(args[i + 1]) : d; };
const check = args.includes('--check');
const scanFile = opt('--scan', path.resolve(here, '../../src/data/dependency-map/scan.json'));
const graphFile = opt('--graph', path.resolve(here, '../../src/data/dependency-map/graph.json'));

if (!fs.existsSync(scanFile)) {
	console.error(`No scan at ${scanFile}. Run scan.mjs first.`);
	process.exit(2);
}
const scan = JSON.parse(fs.readFileSync(scanFile, 'utf8'));
const graph = JSON.parse(fs.readFileSync(graphFile, 'utf8'));
const scanned = new Set(Object.keys(scan.repos));
const title = (id) => graph.nodes[id]?.title ?? id;
const changes = [];

// 1. SDK versions
for (const [id, v] of Object.entries(scan.sdk)) {
	const n = graph.nodes[id];
	if (!n) continue;
	if (n.sdk !== v) { changes.push(`SDK      ${title(id)}: ${n.sdk ?? '(none)'} -> ${v}`); n.sdk = v; }
}

// 2. Build-time edges
const key = (e) => `${e.from}>${e.to}`;
const oldBuild = graph.edges.filter((e) => e.kind === 'build' && scanned.has(e.from));
const newBuild = scan.build.map((b) => ({ from: b.from, to: b.to, kind: 'build', what: b.what, where: b.where, origin: 'scan' }));
for (const n of newBuild) {
	const o = oldBuild.find((x) => key(x) === key(n));
	if (!o) changes.push(`build +   ${title(n.from)} -> ${title(n.to)}: ${n.what}`);
	else if (o.what !== n.what) changes.push(`build ~   ${title(n.from)} -> ${title(n.to)}: ${o.what} => ${n.what}`);
	else if (o.where !== n.where) changes.push(`build ~   ${title(n.from)} -> ${title(n.to)}: read in ${n.where}`);
}
for (const o of oldBuild) if (!newBuild.some((n) => key(n) === key(o))) changes.push(`build -   ${title(o.from)} -> ${title(o.to)}: ${o.what}`);
if (changes.some((c) => c.startsWith('build'))) {
	const firstBuild = graph.edges.findIndex((e) => e.kind === 'build');
	const kept = graph.edges.filter((e) => !(e.kind === 'build' && scanned.has(e.from)));
	const at = Math.max(0, Math.min(firstBuild, kept.length));
	kept.splice(at, 0, ...newBuild);
	graph.edges = kept;
}

// 3. Drift in curated runtime edges
const drift = [];
const onMap = (from, to, kind, pred = () => true) => graph.edges.some((e) => e.from === from && e.to === to && e.kind === kind && pred(e));
const compare = (list, kind, label, pred) => {
	for (const c of list) {
		if (c.to === '*') continue; // wildcard work-item subscriptions: drawn by hand as inferred edges
		if (!onMap(c.from, c.to, kind, pred)) drift.push(`${label} in code, not on map: ${title(c.from)} -> ${title(c.to)}  (${c.items.join(', ')}; ${c.files.slice(0, 3).join(', ')}${c.files.length > 3 ? ', …' : ''})`);
	}
	for (const e of graph.edges.filter((e) => e.kind === kind && !e.inferred && scanned.has(e.from) && pred(e))) {
		if (!list.some((c) => c.from === e.from && c.to === e.to)) drift.push(`${label} on map, not found in code: ${title(e.from)} -> ${title(e.to)}  (${e.what})`);
	}
};
compare(scan.http, 'http', 'HTTP  ', () => true);
compare(scan.event, 'event', 'event ', () => true);
compare(scan.picker, 'ui', 'picker', (e) => /^picker:/.test(e.what));

// Report
console.log(`Map read on ${graph.readOn}; scan from ${scan.scannedOn} (${scanned.size} repos).`);
console.log(changes.length ? `\n${check ? 'Out of date' : 'Updated'} (${changes.length}):\n  ${changes.join('\n  ')}` : '\nSDK versions and build-time edges match the code.');
console.log(drift.length ? `\nDrift to review by hand (${drift.length}):\n  ${drift.join('\n  ')}` : '\nNo drift in HTTP, event or picker edges.');

if (check) process.exit(changes.length || drift.length ? 1 : 0);
if (changes.length) {
	graph.readOn = scan.scannedOn;
	fs.writeFileSync(graphFile, JSON.stringify(graph, null, '\t') + '\n');
	console.log(`\nWrote ${path.relative(process.cwd(), graphFile)}.`);
}
