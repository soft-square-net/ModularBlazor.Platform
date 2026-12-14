// MudTail Bootstrapper: the selection step. Takes component ids, adds what they require (transitively), and reports
// the result in the manifest's order. Pure: no files are read or written here.

import { COMPONENTS } from './manifest.mjs';

export class SelectionError extends Error {
  constructor(message, unknown = []) {
    super(message);
    this.name = 'SelectionError';
    this.unknown = unknown;
  }
}

/** id -> component, for the given manifest (default: the shipped one). */
export function indexManifest(components = COMPONENTS) {
  const byId = new Map();
  for (const component of components) {
    if (byId.has(component.id)) throw new SelectionError(`duplicate component id "${component.id}" in the manifest`);
    byId.set(component.id, component);
  }
  return byId;
}

/**
 * Every component a selection needs: the requested ones plus their requires, transitively, in manifest order.
 * Accepts names with surrounding spaces, commas already split, and repeats. Unknown names throw a SelectionError
 * listing them, so a typo never silently drops a part.
 */
export function resolveSelection(names, components = COMPONENTS) {
  const byId = indexManifest(components);
  const requested = [];
  for (const raw of names ?? []) {
    for (const part of String(raw).split(',')) {
      const id = part.trim().toLowerCase();
      if (id && !requested.includes(id)) requested.push(id);
    }
  }

  const unknown = requested.filter((id) => !byId.has(id));
  if (unknown.length) {
    throw new SelectionError(`unknown component${unknown.length > 1 ? 's' : ''}: ${unknown.join(', ')}. Run "list" to see the ids.`, unknown);
  }

  const needed = new Set();
  const visit = (id, path) => {
    if (path.includes(id)) throw new SelectionError(`requires form a cycle: ${[...path, id].join(' -> ')}`);
    if (needed.has(id)) return;
    needed.add(id);
    for (const dep of byId.get(id).requires) {
      if (!byId.has(dep)) throw new SelectionError(`"${id}" requires "${dep}", which is not in the manifest`);
      visit(dep, [...path, id]);
    }
  };
  for (const id of requested) visit(id, []);

  const selected = components.map((c) => c.id).filter((id) => needed.has(id));
  const added = selected.filter((id) => !requested.includes(id));
  return {
    requested,
    selected,
    added,
    // The stylesheet and script entries, in manifest order, with the core first.
    cssEntries: selected.flatMap((id) => byId.get(id).css),
    jsEntries: selected.flatMap((id) => byId.get(id).js),
    markers: {
      css: selected.flatMap((id) => byId.get(id).markers.css),
      js: selected.flatMap((id) => byId.get(id).markers.js),
    },
  };
}

/** The components a selection leaves out (the ids), in manifest order. */
export function unselected(selection, components = COMPONENTS) {
  return components.map((c) => c.id).filter((id) => !selection.selected.includes(id));
}
