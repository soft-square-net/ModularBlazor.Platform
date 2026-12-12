// MudTail XR: putting files inside a scene document (import) and a scene inside one HTML page (export).

import { resolveRef } from './schema.js';
import { isSafeAssetUrl } from './safety.js';

const TYPES = {
  glb: 'model/gltf-binary', gltf: 'model/gltf+json', obj: 'text/plain', stl: 'model/stl', bin: 'application/octet-stream',
  png: 'image/png', jpg: 'image/jpeg', jpeg: 'image/jpeg', webp: 'image/webp', gif: 'image/gif', svg: 'image/svg+xml',
};

export const extensionOf = (name) => /\.([a-z0-9]+)(?:[?#].*)?$/i.exec(name ?? '')?.[1].toLowerCase() ?? '';
export const mimeOf = (name) => TYPES[extensionOf(name)] ?? 'application/octet-stream';

export function toBase64(bytes) {
  let binary = '';
  for (let i = 0; i < bytes.length; i += 0x8000) binary += String.fromCharCode(...bytes.subarray(i, i + 0x8000));
  return btoa(binary);
}

export const toDataUrl = (bytes, mime) => `data:${mime};base64,${toBase64(bytes)}`;

/**
 * Replaces a .gltf's external buffers and textures with data URLs, so it is one file. resolve(uri) returns the bytes
 * (Uint8Array) or null when it cannot; missing ones are listed in the result.
 */
export async function inlineGltf(gltf, resolve) {
  const doc = typeof gltf === 'string' ? JSON.parse(gltf) : structuredClone(gltf);
  const missing = [];
  for (const item of [...(doc.buffers ?? []), ...(doc.images ?? [])]) {
    if (!item.uri || item.uri.startsWith('data:')) continue;
    const bytes = await resolve(decodeURIComponent(item.uri));
    if (bytes) item.uri = toDataUrl(bytes, mimeOf(item.uri));
    else missing.push(item.uri);
  }
  return { json: doc, missing };
}

async function fetchBytes(url, fetchImpl) {
  const res = await fetchImpl(url);
  if (!res.ok) throw new Error(`${res.status} ${url}`);
  return new Uint8Array(await res.arrayBuffer());
}

async function embed(url, format, fetchImpl, baseUrl) {
  if (url.startsWith('data:')) return url;
  const absolute = new URL(url, baseUrl).href;
  const bytes = await fetchBytes(absolute, fetchImpl);
  if (format === 'gltf' || extensionOf(url) === 'gltf') {
    const { json, missing } = await inlineGltf(new TextDecoder().decode(bytes), (uri) => fetchBytes(new URL(uri, absolute).href, fetchImpl).catch(() => null));
    if (missing.length) throw new Error(`Missing files: ${missing.join(', ')}`);
    return toDataUrl(new TextEncoder().encode(JSON.stringify(json)), TYPES.gltf);
  }
  return toDataUrl(bytes, mimeOf(format && format !== 'glb' ? `x.${format}` : url.startsWith('blob:') ? `x.${format ?? ''}` : url));
}

/**
 * A copy of the document whose files are all data URLs. Returns { project, failed } where failed lists the URLs that
 * could not be read (another site without CORS, a missing file); they stay as they were.
 */
export async function inlineAssets(project, { fetchImpl = globalThis.fetch, baseUrl = globalThis.document?.baseURI } = {}) {
  const failed = [];
  const one = async (url, format) => {
    if (!url || !isSafeAssetUrl(url)) return url;
    try { return await embed(url, format, fetchImpl, baseUrl); } catch { failed.push(url); return url; }
  };
  const assets = [];
  for (const asset of project.assets) assets.push({ ...asset, src: await one(asset.src, asset.format) });
  const scenes = structuredClone(project.scenes);
  for (const scene of scenes) {
    const pano = scene.environment.panorama;
    if (pano && !pano.startsWith('asset:')) scene.environment.panorama = await one(pano);
    for (const node of scene.nodes) {
      if (node.src && !node.src.startsWith('asset:') && resolveRef(project, node.src)) node.src = await one(node.src, node.format);
    }
  }
  return { project: { ...project, assets, scenes }, failed };
}

const escapeHtml = (s) => String(s).replace(/[&<>"']/g, (c) => `&#${c.charCodeAt(0)};`);

/**
 * One HTML page with the player script and the scene inside it. script is the text of mudtail.xr.embed.js (a classic
 * script); the page needs no server and no network when the scene's files are data URLs.
 */
export function buildEmbedHtml({ project, script, lang = 'en', dir = 'ltr', numerals } = {}) {
  if (!script) throw new Error('The embed player script is required.');
  const json = JSON.stringify(project).replace(/</g, '\\u003c');
  const options = JSON.stringify({ lang, numerals }).replace(/</g, '\\u003c');
  return `<!doctype html>
<html lang="${escapeHtml(lang)}" dir="${escapeHtml(dir)}">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>${escapeHtml(project.title)}</title>
<style>html,body{margin:0;height:100%;background:#111}#xr-root{height:100%}</style>
</head>
<body>
<div id="xr-root" data-options="${escapeHtml(options)}"></div>
<script type="application/json" id="xr-scene">${json}</script>
<script>${script.replace(/<\/(script)/gi, '<\\/$1').replace(/<!--/g, '<\\!--')}</script>
</body>
</html>
`;
}
