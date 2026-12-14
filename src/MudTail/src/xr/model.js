// MudTail XR: the Designer's edits, as pure functions over a normalized scene document. Each returns a new document; the
// one passed in is not changed, so it can stay in the undo history. Assets are shared between versions (never edited in
// place), so a large embedded file is held once, however long the history is.

import { newId, normalizeNode, normalizeScene } from './schema.js';

/** A copy to edit: scenes are deep copies, asset objects are shared. */
export function copyProject(project) {
  return { ...project, assets: project.assets.slice(), scenes: structuredClone(project.scenes) };
}

function edit(project, change) {
  const next = copyProject(project);
  change(next);
  return next;
}

export const sceneOf = (project, sceneId) => project.scenes.find((s) => s.id === sceneId) ?? project.scenes[0];
export const nodeOf = (project, sceneId, nodeId) => sceneOf(project, sceneId).nodes.find((n) => n.id === nodeId) ?? null;

/** A node and everything under it, parents before children. */
export function subtree(nodes, id) {
  const out = nodes.filter((n) => n.id === id);
  for (let i = 0; i < out.length; i++) out.push(...nodes.filter((n) => n.parent === out[i].id));
  return out;
}

export function addNode(project, sceneId, input) {
  const node = normalizeNode({ id: newId(), ...input });
  return { project: edit(project, (p) => sceneOf(p, sceneId).nodes.push(node)), id: node.id };
}

export function updateNode(project, sceneId, nodeId, patch) {
  return edit(project, (p) => {
    const scene = sceneOf(p, sceneId);
    const i = scene.nodes.findIndex((n) => n.id === nodeId);
    if (i >= 0) scene.nodes[i] = normalizeNode({ ...scene.nodes[i], ...patch, id: nodeId, type: scene.nodes[i].type });
  });
}

export function removeNode(project, sceneId, nodeId) {
  return edit(project, (p) => {
    const scene = sceneOf(p, sceneId);
    const gone = new Set(subtree(scene.nodes, nodeId).map((n) => n.id));
    scene.nodes = scene.nodes.filter((n) => !gone.has(n.id));
  });
}

export function duplicateNode(project, sceneId, nodeId) {
  const branch = subtree(sceneOf(project, sceneId).nodes, nodeId);
  if (!branch.length) return { project, id: null };
  const ids = new Map(branch.map((n) => [n.id, newId()]));
  const copies = branch.map((n) => ({ ...structuredClone(n), id: ids.get(n.id), parent: ids.get(n.parent) ?? n.parent }));
  copies[0].name = `${copies[0].name} copy`;
  copies[0].position = [copies[0].position[0] + 0.5, copies[0].position[1], copies[0].position[2] + 0.5];
  return { project: edit(project, (p) => sceneOf(p, sceneId).nodes.push(...copies)), id: copies[0].id };
}

/** Moves a node under another (null = the scene's root). A move that would make a loop is ignored. */
export function reparentNode(project, sceneId, nodeId, parentId) {
  const nodes = sceneOf(project, sceneId).nodes;
  if (parentId && subtree(nodes, nodeId).some((n) => n.id === parentId)) return project;
  return updateNode(project, sceneId, nodeId, { parent: parentId });
}

export function addAsset(project, asset) {
  const found = project.assets.find((a) => a.src === asset.src && a.kind === asset.kind);
  if (found) return { project, ref: `asset:${found.id}` };
  const id = asset.id ?? newId('a');
  return { project: { ...project, assets: [...project.assets, { ...asset, id }] }, ref: `asset:${id}` };
}

/** Drops assets no scene uses (run before saving). */
export function pruneAssets(project) {
  const used = new Set();
  for (const scene of project.scenes) {
    if (scene.environment.panorama) used.add(scene.environment.panorama);
    for (const n of scene.nodes) if (n.src) used.add(n.src);
    for (const level of scene.building?.levels ?? []) {
      if (level.underlay) used.add(level.underlay.src);
      for (const photo of level.photos ?? []) used.add(photo.src);
    }
  }
  return { ...project, assets: project.assets.filter((a) => used.has(`asset:${a.id}`)) };
}

export function updateScene(project, sceneId, patch) {
  return edit(project, (p) => {
    const i = p.scenes.findIndex((s) => s.id === sceneId);
    if (i < 0) return;
    const scene = p.scenes[i];
    const environment = patch.environment ? {
      ...scene.environment, ...patch.environment,
      ground: { ...scene.environment.ground, ...patch.environment.ground },
      sun: { ...scene.environment.sun, ...patch.environment.sun },
      ambient: { ...scene.environment.ambient, ...patch.environment.ambient },
    } : scene.environment;
    p.scenes[i] = normalizeScene({ ...scene, ...patch, environment, camera: { ...scene.camera, ...patch.camera }, id: sceneId }, i);
  });
}

export function addScene(project, input = {}) {
  const scene = normalizeScene({ ...input, id: newId('s') }, project.scenes.length);
  return { project: edit(project, (p) => p.scenes.push(scene)), id: scene.id };
}

export function duplicateScene(project, sceneId) {
  const source = sceneOf(project, sceneId);
  const ids = new Map(source.nodes.map((n) => [n.id, newId()]));
  const nodes = source.nodes.map((n) => ({ ...structuredClone(n), id: ids.get(n.id), parent: ids.get(n.parent) ?? null }));
  return addScene(project, { ...structuredClone(source), title: `${source.title} copy`, nodes });
}

/** Removes a scene (not the last one). Links to it stay and are reported by validateProject. */
export function removeScene(project, sceneId) {
  if (project.scenes.length < 2) return project;
  return edit(project, (p) => {
    p.scenes = p.scenes.filter((s) => s.id !== sceneId);
    if (p.start === sceneId) p.start = p.scenes[0].id;
  });
}

/** The document without the traced drawings, for publishing: players never show them. */
export function withoutUnderlays(project) {
  return edit(project, (p) => {
    for (const scene of p.scenes) for (const level of scene.building?.levels ?? []) delete level.underlay;
  });
}

// ───────── undo / redo ─────────

/** History of documents. push() with a coalesce key merges quick repeats (dragging a slider) into one step. */
export function createHistory(initial, { limit = 100, now = () => Date.now() } = {}) {
  let past = [];
  let future = [];
  let present = initial;
  let lastKey = null;
  let lastAt = 0;
  return {
    get present() { return present; },
    get canUndo() { return past.length > 0; },
    get canRedo() { return future.length > 0; },
    push(next, key = null) {
      if (next === present) return present;
      const merge = key !== null && key === lastKey && now() - lastAt < 800 && past.length > 0;
      if (!merge) {
        past.push(present);
        if (past.length > limit) past.shift();
      }
      present = next;
      future = [];
      lastKey = key;
      lastAt = now();
      return present;
    },
    undo() {
      if (!past.length) return present;
      future.push(present);
      present = past.pop();
      lastKey = null;
      return present;
    },
    redo() {
      if (!future.length) return present;
      past.push(present);
      present = future.pop();
      lastKey = null;
      return present;
    },
    reset(doc) { past = []; future = []; present = doc; lastKey = null; },
  };
}
