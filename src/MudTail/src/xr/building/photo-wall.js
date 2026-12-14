// MudTail XR: pictures of walls cut out of a 360° photo. A wall of a room traced on the photo is a flat rectangle, so
// each of its points has one place in the photo; unwrapping them gives the wall seen straight on. The picture stands on
// the wall's inside face, open where the wall has doors and windows.

import { distance, placedOpenings, polygonArea } from './geometry.js';
import { project, wallLine } from './panorama.js';

/** How far in front of the wall's face a picture hangs, so the two do not flicker into each other. */
const LIFT = 0.004;
const round = (v) => Math.round(v * 1000) / 1000;

/** The sides of an outline, each from left to right as seen from inside. */
export function faces(outline) {
  const reversed = polygonArea(outline) < 0;
  return outline.map((point, i) => {
    const next = outline[(i + 1) % outline.length];
    return reversed ? [next, point] : [point, next];
  });
}

/**
 * The wall standing on the floor from `a` to `b` (seen from inside, left to right) out of an equirectangular picture
 * { data, width, height } taken `camera` metres up. Returns the same shape, at about `perMetre` pixels a metre.
 */
export function unwrapWall(image, a, b, tall, camera, { perMetre = 120, max = 1024 } = {}) {
  const length = distance(a, b);
  const scale = Math.min(perMetre, max / Math.max(length, tall));
  const width = Math.max(1, Math.round(length * scale));
  const height = Math.max(1, Math.round(tall * scale));
  const data = new Uint8ClampedArray(width * height * 4);
  for (let row = 0; row < height; row++) {
    const y = tall * (1 - (row + 0.5) / height);
    for (let column = 0; column < width; column++) {
      const k = (column + 0.5) / width;
      const [u, v] = project([a[0] + (b[0] - a[0]) * k, a[1] + (b[1] - a[1]) * k], y, camera);
      const x = Math.min(image.width - 1, Math.floor(u * image.width));
      const z = Math.min(image.height - 1, Math.max(0, Math.floor(v * image.height)));
      const from = (z * image.width + x) * 4;
      const to = (row * width + column) * 4;
      data[to] = image.data[from];
      data[to + 1] = image.data[from + 1];
      data[to + 2] = image.data[from + 2];
      data[to + 3] = 255;
    }
  }
  return { data, width, height };
}

/** Where the pictures of a room hang, given its walls' middle lines: [{ a, b }], one a side. */
export function pictureLines(outline, thickness) {
  return faces(wallLine(outline, -thickness)).map(([a, b]) => {
    const length = distance(a, b) || 1;
    const into = [-(b[1] - a[1]) / length, (b[0] - a[0]) / length];
    return { a: [round(a[0] + into[0] * LIFT), round(a[1] + into[1] * LIFT)], b: [round(b[0] + into[0] * LIFT), round(b[1] + into[1] * LIFT)] };
  });
}

/**
 * The parts of a picture to show: rectangles { from, to, y0, y1 } along it, only where a wall still stands behind it,
 * and leaving its doors and windows open.
 */
export function picturePieces(picture, level) {
  const length = distance(picture.a, picture.b);
  if (length < 0.05) return [];
  const d = [(picture.b[0] - picture.a[0]) / length, (picture.b[1] - picture.a[1]) / length];
  const along = (p) => (p[0] - picture.a[0]) * d[0] + (p[1] - picture.a[1]) * d[1];
  const off = (p) => Math.abs((p[1] - picture.a[1]) * d[0] - (p[0] - picture.a[0]) * d[1]);
  const tall = Math.min(picture.height, level.height);
  const spans = [];
  const holes = [];
  for (const wall of level.walls) {
    if (Math.abs(off(wall.a) - off(wall.b)) > 0.03 || off(wall.a) > wall.thickness / 2 + 0.05) continue;
    const [one, two] = [along(wall.a), along(wall.b)];
    const from = Math.max(0, Math.min(one, two) - wall.thickness / 2);
    const to = Math.min(length, Math.max(one, two) + wall.thickness / 2);
    if (to - from < 0.05) continue;
    spans.push([from, to]);
    for (const o of placedOpenings(wall, level.openings, level.height)) {
      const ends = [one + ((two - one) * o.from) / Math.abs(two - one), one + ((two - one) * o.to) / Math.abs(two - one)].sort((x, y) => x - y);
      holes.push({ from: ends[0], to: ends[1], y0: o.sill, y1: o.sill + o.height });
    }
  }
  spans.sort((x, y) => x[0] - y[0]);
  const covered = [];
  for (const [from, to] of spans) {
    const last = covered.at(-1);
    if (last && from <= last[1] + 0.01) last[1] = Math.max(last[1], to);
    else covered.push([from, to]);
  }
  const pieces = [];
  for (const [start, end] of covered) {
    // Cut the stretch at every edge of a hole, then fill each slice below and above its holes.
    const cuts = [start, end, ...holes.flatMap((h) => [h.from, h.to]).filter((x) => x > start && x < end)].sort((x, y) => x - y);
    for (let i = 0; i + 1 < cuts.length; i++) {
      const [from, to] = [cuts[i], cuts[i + 1]];
      if (to - from < 0.005) continue;
      const middle = (from + to) / 2;
      let y = 0;
      for (const h of holes.filter((o) => o.from < middle && o.to > middle).sort((x, z) => x.y0 - z.y0)) {
        if (h.y0 - y > 0.005) pieces.push({ from: round(from), to: round(to), y0: round(y), y1: round(Math.min(h.y0, tall)) });
        y = Math.max(y, h.y1);
      }
      if (tall - y > 0.005) pieces.push({ from: round(from), to: round(to), y0: round(y), y1: round(tall) });
    }
  }
  return pieces;
}
