// MudTail XR: the scene document (mudtail-xr-scene, version 1). Pure data and rules, no DOM and no Three.js, so tools and
// servers can read, check and write scenes. docs/xr-scene-format.md describes the format.

import { normalizeBuilding } from './building/model.js';

export const XR_SCENE_TYPE = 'mudtail-xr-scene';
export const XR_SCENE_VERSION = 1;

export const NODE_TYPES = ['model', 'image', 'box', 'sphere', 'plane', 'cylinder', 'text', 'panel', 'hotspot', 'group'];
export const CAMERA_MODES = ['orbit', 'walk', 'fly', 'look'];
export const ACTION_TYPES = ['none', 'scene', 'info', 'url', 'teleport'];
export const MODEL_FORMATS = ['glb', 'gltf', 'obj', 'stl'];
export const ASSET_KINDS = ['model', 'image', 'panorama'];

const MATERIAL = { color: '#90caf9', metalness: 0.1, roughness: 0.6, opacity: 1 };

/** Each node type's own properties and their defaults (on top of id, name, type, parent, transform, visible, action). */
export const NODE_DEFAULTS = {
  model: { src: '', format: 'glb', fit: 2 },
  image: { src: '', width: 2, doubleSided: true },
  box: { ...MATERIAL },
  sphere: { ...MATERIAL },
  plane: { ...MATERIAL },
  cylinder: { ...MATERIAL },
  text: { text: 'Text', color: '#ffffff', background: '', size: 0.3, billboard: false },
  panel: { html: '<h3>Panel</h3><p>HTML content</p>', width: 2, height: 1.25, background: '#ffffff', color: '#1f2937', billboard: false },
  hotspot: { label: 'Hotspot', color: '#ffb300', size: 0.25 },
  group: {},
};

export function newId(prefix = 'n') {
  const bytes = new Uint8Array(6);
  globalThis.crypto.getRandomValues(bytes);
  return `${prefix}-${Array.from(bytes, (b) => b.toString(16).padStart(2, '0')).join('')}`;
}

const num = (v, fallback, min = -1e6, max = 1e6) => (Number.isFinite(Number(v)) && v !== '' && v !== null ? Math.min(max, Math.max(min, Number(v))) : fallback);
const str = (v, fallback = '') => (typeof v === 'string' ? v : fallback);
const bool = (v, fallback) => (typeof v === 'boolean' ? v : fallback);
const vec = (v, fallback) => (Array.isArray(v) && v.length === 3 ? v.map((x, i) => num(x, fallback[i])) : [...fallback]);
const color = (v, fallback) => (/^#[0-9a-f]{6}$/i.test(v ?? '') ? v : fallback);
const oneOf = (v, list, fallback) => (list.includes(v) ? v : fallback);
const ID = /^[\w.-]{1,64}$/;

export function normalizeAction(action) {
  const type = oneOf(action?.type, ACTION_TYPES, 'none');
  if (type === 'none') return null;
  if (type === 'scene') return { type, target: str(action.target) };
  if (type === 'info') return { type, title: str(action.title), text: str(action.text) };
  if (type === 'url') return { type, url: str(action.url) };
  return { type, position: vec(action.position, [0, 0, 0]) };
}

export function normalizeNode(input = {}) {
  const type = oneOf(input.type, NODE_TYPES, 'group');
  const node = {
    id: ID.test(input.id ?? '') ? input.id : newId(),
    name: str(input.name) || type,
    type,
    parent: str(input.parent) || null,
    position: vec(input.position, [0, 0, 0]),
    rotation: vec(input.rotation, [0, 0, 0]),
    scale: vec(input.scale, [1, 1, 1]),
    visible: bool(input.visible, true),
    action: normalizeAction(input.action),
  };
  for (const [key, fallback] of Object.entries(NODE_DEFAULTS[type])) {
    const value = input[key];
    if (key === 'color') node[key] = color(value, fallback);
    else if (key === 'background') node[key] = value === '' ? '' : color(value, fallback);
    else if (key === 'format') node[key] = oneOf(value, MODEL_FORMATS, fallback);
    else if (typeof fallback === 'number') node[key] = num(value, fallback, key === 'fit' ? 0 : 0.0001, 1e4);
    else if (typeof fallback === 'boolean') node[key] = bool(value, fallback);
    else node[key] = str(value, fallback);
  }
  for (const key of ['metalness', 'roughness', 'opacity']) if (key in node) node[key] = num(input[key], MATERIAL[key], 0, 1);
  return node;
}

export function normalizeEnvironment(env = {}) {
  const ground = env.ground ?? {};
  const sun = env.sun ?? {};
  const ambient = env.ambient ?? {};
  return {
    background: color(env.background, '#1e2a38'),
    panorama: str(env.panorama),
    panoramaRotation: num(env.panoramaRotation, 0, -360, 360),
    exposure: num(env.exposure, 1, 0, 8),
    ground: { visible: bool(ground.visible, true), size: num(ground.size, 30, 1, 1000), color: color(ground.color, '#37474f'), grid: bool(ground.grid, true) },
    ambient: { color: color(ambient.color, '#ffffff'), intensity: num(ambient.intensity, 1, 0, 20) },
    sun: {
      color: color(sun.color, '#fff4e0'), intensity: num(sun.intensity, 2, 0, 20),
      azimuth: num(sun.azimuth, 45, -360, 360), elevation: num(sun.elevation, 45, -90, 90), shadows: bool(sun.shadows, true),
    },
  };
}

export function normalizeCamera(camera = {}) {
  return {
    mode: oneOf(camera.mode, CAMERA_MODES, 'orbit'),
    position: vec(camera.position, [4, 2.5, 6]),
    target: vec(camera.target, [0, 1, 0]),
    eyeHeight: num(camera.eyeHeight, 1.6, 0.1, 100),
    speed: num(camera.speed, 3, 0.1, 100),
  };
}

export function normalizeScene(scene = {}, index = 0) {
  const seen = new Set();
  const nodes = (Array.isArray(scene.nodes) ? scene.nodes : []).map((n) => {
    const node = normalizeNode(n);
    if (seen.has(node.id)) node.id = newId();
    seen.add(node.id);
    return node;
  });
  // A parent that is missing, or that would make a loop, is dropped.
  const byId = new Map(nodes.map((n) => [n.id, n]));
  for (const node of nodes) {
    const chain = new Set([node.id]);
    for (let p = node.parent; p; p = byId.get(p).parent) {
      if (!byId.has(p) || chain.has(p)) { node.parent = null; break; }
      chain.add(p);
    }
  }
  const building = normalizeBuilding(scene.building);
  return {
    id: ID.test(scene.id ?? '') ? scene.id : newId('s'),
    title: str(scene.title) || `Scene ${index + 1}`,
    environment: normalizeEnvironment(scene.environment),
    camera: normalizeCamera(scene.camera),
    nodes,
    ...(building ? { building } : {}),
  };
}

/** A complete, safe copy of a scene document (an object or JSON text). Throws when it is not one. */
export function normalizeProject(input) {
  const doc = typeof input === 'string' ? JSON.parse(input) : input;
  if (!doc || typeof doc !== 'object') throw new Error('Not an XR scene document.');
  if (doc.type !== undefined && doc.type !== XR_SCENE_TYPE) throw new Error(`Not an XR scene document (type "${doc.type}").`);
  if (doc.version !== undefined && Number(doc.version) > XR_SCENE_VERSION) throw new Error(`This scene needs a newer player (version ${doc.version}).`);
  const assets = (Array.isArray(doc.assets) ? doc.assets : [])
    .filter((a) => a && ID.test(a.id ?? '') && typeof a.src === 'string')
    .map((a) => ({
      id: a.id, name: str(a.name) || a.id, kind: oneOf(a.kind, ASSET_KINDS, 'image'), src: a.src,
      ...(a.kind === 'model' ? { format: oneOf(a.format, MODEL_FORMATS, 'glb') } : {}),
    }));
  let scenes = (Array.isArray(doc.scenes) ? doc.scenes : []).map(normalizeScene);
  if (!scenes.length) scenes = [normalizeScene({})];
  const ids = new Set();
  for (const scene of scenes) { if (ids.has(scene.id)) scene.id = newId('s'); ids.add(scene.id); }
  return {
    type: XR_SCENE_TYPE,
    version: XR_SCENE_VERSION,
    title: str(doc.title) || 'Untitled',
    start: ids.has(doc.start) ? doc.start : scenes[0].id,
    assets,
    scenes,
  };
}

export function emptyProject(title = 'Untitled') {
  return normalizeProject({ type: XR_SCENE_TYPE, version: XR_SCENE_VERSION, title, scenes: [{ title: 'Scene 1' }] });
}

/** The URL a reference stands for: "asset:<id>" looks the asset up, anything else is already a URL. */
export function resolveRef(project, ref) {
  if (!ref) return '';
  if (!ref.startsWith('asset:')) return ref;
  return project.assets.find((a) => a.id === ref.slice(6))?.src ?? '';
}

/** Problems a person should fix: [{ level: 'error' | 'warning', sceneId, nodeId?, message }]. */
export function validateProject(project) {
  const problems = [];
  const sceneIds = new Set(project.scenes.map((s) => s.id));
  for (const scene of project.scenes) {
    const add = (level, message, nodeId) => problems.push({ level, sceneId: scene.id, ...(nodeId ? { nodeId } : {}), message });
    const pano = scene.environment.panorama;
    if (pano && !resolveRef(project, pano)) add('error', `Scene "${scene.title}": the panorama asset is missing.`);
    for (const n of scene.nodes) {
      if ((n.type === 'model' || n.type === 'image') && !resolveRef(project, n.src)) add('error', `"${n.name}" has no ${n.type} file.`, n.id);
      if (n.type === 'hotspot' && !n.action) add('warning', `Hotspot "${n.name}" does nothing when activated.`, n.id);
      if (n.action?.type === 'scene' && !sceneIds.has(n.action.target)) add('error', `"${n.name}" links to a scene that does not exist.`, n.id);
      if (n.action?.type === 'url' && !n.action.url) add('warning', `"${n.name}" has a link with no address.`, n.id);
    }
  }
  return problems;
}
