// Draws the XR demo's own sample files (no third-party art): node demo/xr/make-assets.mjs
// The model and the pictures are original to MudTail and released under CC0.
import { writeFileSync } from 'node:fs';
import path from 'node:path';

const out = (name, data) => writeFileSync(path.join(import.meta.dirname, 'assets', name), data);
const TAU = Math.PI * 2;

// ───────── rocket.glb: a low-poly rocket made of turned profiles and three fins ─────────

/** Flat-shaded triangles of a surface of revolution through [radius, height] points. */
function turned(profile, sides = 16) {
  const tris = [];
  const at = ([r, y], a) => [Math.cos(a) * r, y, -Math.sin(a) * r];
  for (let i = 0; i < profile.length - 1; i++) {
    for (let s = 0; s < sides; s++) {
      const a = (s / sides) * TAU;
      const b = ((s + 1) / sides) * TAU;
      const [p, q] = [profile[i], profile[i + 1]];
      if (p[0] > 0) tris.push([at(p, a), at(p, b), at(q, a)]);
      if (q[0] > 0) tris.push([at(q, a), at(p, b), at(q, b)]);
    }
  }
  return tris;
}

function fin(angle) {
  const spin = ([x, y, z]) => [x * Math.cos(angle) + z * Math.sin(angle), y, -x * Math.sin(angle) + z * Math.cos(angle)];
  const outline = [[0.3, 0.95], [0.72, 0.4], [0.72, 0], [0.34, 0.3]];
  const tris = [];
  for (const side of [0.03, -0.03]) {
    const p = outline.map(([x, y]) => spin([x, y, side]));
    tris.push(...(side > 0 ? [[p[0], p[3], p[2]], [p[0], p[2], p[1]]] : [[p[0], p[2], p[3]], [p[0], p[1], p[2]]]));
  }
  for (let i = 0; i < 4; i++) {
    const [a, b] = [outline[i], outline[(i + 1) % 4]];
    const q = [spin([a[0], a[1], 0.03]), spin([b[0], b[1], 0.03]), spin([b[0], b[1], -0.03]), spin([a[0], a[1], -0.03])];
    tris.push([q[0], q[1], q[2]], [q[0], q[2], q[3]]);
  }
  return tris;
}

const parts = [
  { color: [0.9, 0.92, 0.95, 1], tris: turned([[0.3, 0.3], [0.4, 0.75], [0.4, 1.55], [0.32, 2]]) },
  { color: [0.83, 0.16, 0.18, 1], tris: [...turned([[0.32, 2], [0.18, 2.4], [0, 2.7]]), ...fin(0), ...fin(TAU / 3), ...fin((TAU * 2) / 3)] },
  { color: [0.2, 0.24, 0.3, 1], tris: turned([[0, 0.3], [0.2, 0.12], [0.3, 0.3]]) },
  { color: [0.25, 0.65, 0.95, 1], tris: turned([[0.401, 1.25], [0.401, 1.45]]) },
];

const sub = (a, b) => [a[0] - b[0], a[1] - b[1], a[2] - b[2]];
const cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
const unit = (v) => { const l = Math.hypot(...v) || 1; return v.map((x) => x / l); };

const buffers = [];
const accessors = [];
const bufferViews = [];
let offset = 0;
function accessor(values, withBounds) {
  const data = Buffer.from(new Float32Array(values.flat()).buffer);
  bufferViews.push({ buffer: 0, byteOffset: offset, byteLength: data.length, target: 34962 });
  const bounds = withBounds ? { min: [0, 1, 2].map((i) => Math.min(...values.map((v) => v[i]))), max: [0, 1, 2].map((i) => Math.max(...values.map((v) => v[i]))) } : {};
  accessors.push({ bufferView: bufferViews.length - 1, componentType: 5126, count: values.length, type: 'VEC3', ...bounds });
  buffers.push(data);
  offset += data.length;
  return accessors.length - 1;
}

const primitives = parts.map((part, material) => {
  const positions = part.tris.flat();
  const normals = part.tris.flatMap(([a, b, c]) => { const n = unit(cross(sub(b, a), sub(c, a))); return [n, n, n]; });
  return { attributes: { POSITION: accessor(positions, true), NORMAL: accessor(normals) }, material };
});

const gltf = {
  asset: { version: '2.0', generator: 'MudTail demo (CC0)' },
  scene: 0, scenes: [{ nodes: [0] }], nodes: [{ mesh: 0, name: 'Rocket' }], meshes: [{ primitives }],
  materials: parts.map((p) => ({ pbrMetallicRoughness: { baseColorFactor: p.color, metallicFactor: 0.15, roughnessFactor: 0.55 } })),
  accessors, bufferViews, buffers: [{ byteLength: offset }],
};
const pad = (b, byte) => Buffer.concat([b, Buffer.alloc((4 - (b.length % 4)) % 4, byte)]);
const chunk = (type, data) => { const head = Buffer.alloc(8); head.writeUInt32LE(data.length, 0); head.writeUInt32LE(type, 4); return Buffer.concat([head, data]); };
const body = Buffer.concat([chunk(0x4e4f534a, pad(Buffer.from(JSON.stringify(gltf)), 0x20)), chunk(0x004e4942, pad(Buffer.concat(buffers), 0))]);
const header = Buffer.alloc(12);
header.writeUInt32LE(0x46546c67, 0);
header.writeUInt32LE(2, 4);
header.writeUInt32LE(12 + body.length, 8);
out('rocket.glb', Buffer.concat([header, body]));

// ───────── valley.svg: a 2:1 equirectangular panorama whose left and right edges meet ─────────

const W = 2048;
const H = 1024;
/** A ridge line that repeats exactly once around: only whole numbers of waves. */
function ridge(base, waves, fill) {
  let d = `M0 ${H}`;
  for (let x = 0; x <= W; x += 16) {
    const a = (x / W) * TAU;
    const y = base - waves.reduce((sum, [n, size, phase]) => sum + Math.sin(a * n + phase) * size, 0);
    d += ` L${x} ${y.toFixed(1)}`;
  }
  return `<path d="${d} L${W} ${H}Z" fill="${fill}"/>`;
}
const stars = Array.from({ length: 90 }, (_, i) => `<circle cx="${(i * 733) % W}" cy="${40 + ((i * 271) % 300)}" r="${1 + (i % 3) * 0.5}" fill="#fff" opacity="${0.25 + (i % 5) * 0.12}"/>`).join('');
out('valley.svg', `<svg xmlns="http://www.w3.org/2000/svg" width="${W}" height="${H}" viewBox="0 0 ${W} ${H}">
<defs><linearGradient id="sky" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#0b1b3a"/><stop offset=".34" stop-color="#3f5f9e"/><stop offset=".5" stop-color="#f4a259"/></linearGradient>
<linearGradient id="ground" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#3a5a40"/><stop offset="1" stop-color="#132a1c"/></linearGradient></defs>
<rect width="${W}" height="${H}" fill="url(#sky)"/>${stars}
<circle cx="${W / 2}" cy="452" r="38" fill="#ffe8b0"/>
${ridge(470, [[3, 38, 0], [7, 16, 1], [13, 7, 2]], '#6d597a')}
${ridge(505, [[4, 26, 2], [9, 12, 0.5], [17, 5, 1]], '#355070')}
${ridge(535, [[2, 14, 1], [6, 9, 3]], 'url(#ground)')}
</svg>`);

// ───────── poster.svg: a flat picture ─────────

out('poster.svg', `<svg xmlns="http://www.w3.org/2000/svg" width="800" height="600" viewBox="0 0 800 600">
<defs><linearGradient id="bg" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#312e81"/><stop offset="1" stop-color="#0f766e"/></linearGradient></defs>
<rect width="800" height="600" fill="url(#bg)"/>
<circle cx="560" cy="200" r="110" fill="#fbbf24"/><circle cx="600" cy="170" r="96" fill="#1e3a8a" opacity=".55"/>
<path d="M0 470 200 300l130 120 120-90 180 150 170-110v230H0z" fill="#022c22"/>
<path d="M200 300l45 42-52-8-40 22z" fill="#e2e8f0"/>
<text x="40" y="80" font-family="system-ui,sans-serif" font-size="56" font-weight="700" fill="#fff">MudTail XR</text>
<text x="42" y="124" font-family="system-ui,sans-serif" font-size="26" fill="#cbd5e1">مشهد تجريبي · sample scene</text>
</svg>`);
