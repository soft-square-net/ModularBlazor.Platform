#!/usr/bin/env node
// MudTail Bootstrapper: the command line.
//
//   node scripts/bootstrap/cli.mjs list                          the components, with what each requires
//   node scripts/bootstrap/cli.mjs resolve tabs datatable        what a selection pulls in, and what it leaves out
//   node scripts/bootstrap/cli.mjs build my-site tabs datatable  writes dist/bootstrap/my-site/my-site.{css,js}
//   node scripts/bootstrap/cli.mjs samples                       builds every bundle in samples.json
//
// Options: --out <dir> (default dist/bootstrap). Run "npm run bootstrap -- <command>" for the same thing.

import { readFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { DEFAULT_OUT, buildBundle } from './build.mjs';
import { COMPONENTS } from './manifest.mjs';
import { SelectionError, resolveSelection, unselected } from './resolve.mjs';

const here = path.dirname(fileURLToPath(import.meta.url));
const kb = (bytes) => `${(bytes / 1024).toFixed(1)} KB`;

function parse(argv) {
  const out = { _: [] };
  for (let i = 0; i < argv.length; i++) {
    if (argv[i] === '--out') out.out = argv[++i];
    else out._.push(argv[i]);
  }
  return out;
}

function printList() {
  const width = Math.max(...COMPONENTS.map((c) => c.id.length));
  for (const c of COMPONENTS) {
    const needs = c.requires.length ? `  requires ${c.requires.join(', ')}` : '';
    console.log(`${c.id.padEnd(width)}  ${c.title}${needs}`);
  }
}

function printSelection(selection) {
  console.log(`requested: ${selection.requested.join(', ') || '(none: core only)'}`);
  if (selection.added.length) console.log(`added by requires: ${selection.added.join(', ')}`);
  console.log(`selected:  ${selection.selected.join(', ') || '(none: core only)'}`);
  console.log(`left out:  ${unselected(selection).join(', ') || '(none)'}`);
}

function printBundle(result) {
  printSelection(result.selection);
  console.log(`css  ${kb(result.sizes.css.bytes)} (gzip ${kb(result.sizes.css.gzip)})  ${result.cssFile}`);
  console.log(`js   ${kb(result.sizes.js.bytes)} (gzip ${kb(result.sizes.js.gzip)})  ${result.jsFile}`);
}

async function main() {
  const { _: [command, ...rest], out } = parse(process.argv.slice(2));
  const outDir = out ? path.resolve(out) : DEFAULT_OUT;
  try {
    if (!command || command === 'help') {
      console.log('usage: cli.mjs list | resolve <ids…> | build <name> <ids…> | samples   (options: --out <dir>)');
    } else if (command === 'list') {
      printList();
    } else if (command === 'resolve') {
      printSelection(resolveSelection(rest));
    } else if (command === 'build') {
      const [name, ...ids] = rest;
      if (!name) throw new SelectionError('build needs a bundle name, e.g. build my-site tabs datatable');
      printBundle(await buildBundle({ name, components: ids, out: outDir }));
    } else if (command === 'samples') {
      const samples = JSON.parse(readFileSync(path.join(here, 'samples.json'), 'utf8'));
      for (const [name, ids] of Object.entries(samples)) {
        console.log(`\n== ${name}`);
        printBundle(await buildBundle({ name, components: ids, out: outDir }));
      }
    } else {
      throw new SelectionError(`unknown command "${command}"`);
    }
  } catch (error) {
    console.error(error instanceof SelectionError || error.name === 'SelectionError' ? `error: ${error.message}` : error);
    process.exitCode = 1;
  }
}

await main();
