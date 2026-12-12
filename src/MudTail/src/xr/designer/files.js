// MudTail XR Designer: chosen or dropped files → what to add to the scene. Files become data URLs, so a saved scene
// needs nothing beside it. A .gltf is chosen together with its .bin and textures.

import { extensionOf, inlineGltf, mimeOf, toDataUrl } from '../export.js';

const IMAGES = ['png', 'jpg', 'jpeg', 'webp', 'gif', 'svg'];
const MODELS = ['glb', 'gltf', 'obj', 'stl'];
export const LARGE_FILE = 20 * 1024 * 1024;

export const ACCEPT = {
  model: '.glb,.gltf,.obj,.stl,.bin,image/*',
  image: 'image/*',
  panorama: 'image/*',
  any: '.glb,.gltf,.obj,.stl,.bin,.html,.htm,.json,image/*',
  scene: '.json,application/json',
};

const bytesOf = async (file) => new Uint8Array(await file.arrayBuffer());
const baseName = (path) => path.split(/[\\/]/).pop();

/**
 * Returns { items, problems }: items are { kind: 'model' | 'image' | 'panel' | 'scene', name, src?, format?, html?,
 * text? }. Files a .gltf refers to are consumed by it.
 */
export async function readFiles(files) {
  const list = [...files];
  const byName = new Map(list.map((f) => [f.name, f]));
  const used = new Set();
  const items = [];
  const problems = [];

  for (const file of list.filter((f) => extensionOf(f.name) === 'gltf')) {
    used.add(file.name);
    try {
      const { json, missing } = await inlineGltf(await file.text(), async (uri) => {
        const part = byName.get(baseName(uri));
        if (!part) return null;
        used.add(part.name);
        return bytesOf(part);
      });
      if (missing.length) problems.push({ code: 'gltfMissing', name: file.name, files: missing.join(', ') });
      else items.push({ kind: 'model', format: 'gltf', name: file.name, src: toDataUrl(new TextEncoder().encode(JSON.stringify(json)), mimeOf(file.name)) });
    } catch {
      problems.push({ code: 'unreadable', name: file.name });
    }
  }

  for (const file of list) {
    if (used.has(file.name)) continue;
    const ext = extensionOf(file.name);
    if (file.size > LARGE_FILE) problems.push({ code: 'large', name: file.name });
    if (MODELS.includes(ext)) items.push({ kind: 'model', format: ext, name: file.name, src: toDataUrl(await bytesOf(file), mimeOf(file.name)) });
    else if (IMAGES.includes(ext)) items.push({ kind: 'image', name: file.name, src: toDataUrl(await bytesOf(file), mimeOf(file.name)) });
    else if (ext === 'html' || ext === 'htm') items.push({ kind: 'panel', name: file.name, html: await file.text() });
    else if (ext === 'json') items.push({ kind: 'scene', name: file.name, text: await file.text() });
    else if (ext !== 'bin') problems.push({ code: 'unsupported', name: file.name });
  }
  return { items, problems };
}

export function download(name, text, type) {
  const url = URL.createObjectURL(new Blob([text], { type }));
  const a = document.createElement('a');
  a.href = url;
  a.download = name;
  a.click();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}
