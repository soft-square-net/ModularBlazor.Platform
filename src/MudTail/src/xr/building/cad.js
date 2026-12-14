// MudTail XR: from the lines of a CAD drawing to walls, doors and windows. A wall is usually drawn as its two faces; each
// pair of facing lines becomes one wall on the middle line between them. This is a starting point to check against the
// drawing, not a finished model.

import { projectOnSegment } from './geometry.js';

export const UNIT_SIZES = { mm: 0.001, cm: 0.01, m: 1, in: 0.0254, ft: 0.3048 };
const ROLE_NAMES = [
  ['door', /door|porte|puerta|t(ü|ue)r\b|باب|ابواب|أبواب/i],
  ['window', /window|glaz|fen(ê|e)tre|ventana|fenster|شباك|شبابيك|نافذ|نوافذ/i],
  ['wall', /wall|\bmurs?\b|muro|\bwand|حائط|حوائط|حيطان|جدار|جدران/i],
];
const MIN_THICKNESS = 0.05;
const MAX_THICKNESS = 0.6;
const DEFAULT_THICKNESS = 0.15;
/** A break this short in a wall's middle line is where another wall joins it, not a way through. */
const JOINT_GAP = 0.45;

const roleOf = (name) => ROLE_NAMES.find(([, pattern]) => pattern.test(name))?.[0] ?? null;

/** What each layer of a drawing is taken to be: [{ name, count, role: 'wall' | 'door' | 'window' | 'other' }]. */
export function layersOf(shapes) {
  const layers = new Map();
  for (const shape of shapes) layers.set(shape.layer, (layers.get(shape.layer) ?? 0) + 1);
  const list = [...layers].map(([name, count]) => ({ name, count, role: roleOf(name) ?? 'other' }));
  if (list.length === 1) list[0].role = 'wall';
  return list.sort((a, b) => a.name.localeCompare(b.name));
}

/** The drawing's unit: what the file says, else a guess from how big its numbers are. */
export function unitOf({ metresPerUnit, shapes }) {
  const named = Object.keys(UNIT_SIZES).find((u) => UNIT_SIZES[u] === metresPerUnit);
  if (named) return named;
  const box = boundsOf(shapes);
  const size = box ? Math.max(box.max[0] - box.min[0], box.max[1] - box.min[1]) : 0;
  return size > 2000 ? 'mm' : size > 200 ? 'cm' : 'm';
}

function boundsOf(shapes) {
  let min = [Infinity, Infinity];
  let max = [-Infinity, -Infinity];
  for (const shape of shapes) for (const [x, y] of shape.points) {
    min = [Math.min(min[0], x), Math.min(min[1], y)];
    max = [Math.max(max[0], x), Math.max(max[1], y)];
  }
  return min[0] <= max[0] ? { min, max } : null;
}

/** The shapes as plan points in metres, the drawing's top left corner at [0, 0]: { shapes, width, depth }. */
export function toPlan(shapes, unit) {
  const box = boundsOf(shapes);
  if (!box) return { shapes: [], width: 0, depth: 0 };
  const k = typeof unit === 'number' ? unit : UNIT_SIZES[unit]; // a number: metres for one drawing unit
  const round = (v) => Math.round(v * 1000) / 1000;
  return {
    shapes: shapes.map((s) => ({ ...s, points: s.points.map(([x, y]) => [round((x - box.min[0]) * k), round((box.max[1] - y) * k)]) })),
    width: (box.max[0] - box.min[0]) * k,
    depth: (box.max[1] - box.min[1]) * k,
  };
}

// ───────── lines ─────────

/** A segment seen as a stretch of an endless line: direction d, sideways offset, and from…to along d. */
function lineOf(a, b) {
  const length = Math.hypot(b[0] - a[0], b[1] - a[1]);
  if (length < 0.03) return null;
  let d = [(b[0] - a[0]) / length, (b[1] - a[1]) / length];
  if (d[0] < -1e-6 || (Math.abs(d[0]) <= 1e-6 && d[1] < 0)) d = [-d[0], -d[1]];
  const s = [a, b].map((p) => p[0] * d[0] + p[1] * d[1]);
  return { d, offset: a[1] * d[0] - a[0] * d[1], from: Math.min(...s), to: Math.max(...s) };
}

const parallel = (a, b) => Math.abs(a.d[0] * b.d[1] - a.d[1] * b.d[0]) < 0.015; // under one degree
/** b's sideways distance from a (signed), measured at the middle of b. */
function sideways(a, b) {
  const s = (b.from + b.to) / 2;
  const x = b.d[0] * s - b.d[1] * b.offset;
  const y = b.d[1] * s + b.d[0] * b.offset;
  return y * a.d[0] - x * a.d[1] - a.offset;
}
/** b's stretch in a's along-coordinate. */
function alongOf(a, b) {
  const at = (s) => (b.d[0] * s - b.d[1] * b.offset) * a.d[0] + (b.d[1] * s + b.d[0] * b.offset) * a.d[1];
  const ends = [at(b.from), at(b.to)];
  return [Math.min(...ends), Math.max(...ends)];
}
const pointOn = (line, s, offset = line.offset) => [line.d[0] * s - line.d[1] * offset, line.d[1] * s + line.d[0] * offset];

/** Joins stretches of the same line that touch, overlap or are `gap` apart at most. */
function joinLines(lines, gap, same = () => true) {
  const out = [];
  for (const line of [...lines].sort((a, b) => (b.to - b.from) - (a.to - a.from))) out.push({ ...line });
  for (let i = 0; i < out.length; i++) {
    for (let j = i + 1; j < out.length; j++) {
      const a = out[i];
      const b = out[j];
      if (!parallel(a, b) || Math.abs(sideways(a, b)) > 0.02 || !same(a, b)) continue;
      const [from, to] = alongOf(a, b);
      if (from > a.to + gap || to < a.from - gap) continue;
      a.from = Math.min(a.from, from);
      a.to = Math.max(a.to, to);
      out.splice(j, 1);
      j = i; // the longer stretch may now reach others
    }
  }
  return out;
}

/** The parts of from…to not in `taken`. */
function free(from, to, taken) {
  let parts = [[from, to]];
  for (const [a, b] of taken) parts = parts.flatMap(([x, y]) => (b <= x || a >= y ? [[x, y]] : [[x, a], [b, y]].filter(([p, q]) => q - p > 1e-6)));
  return parts;
}

/** Pairs facing lines into walls. A drawing with single lines only gives one wall per line. */
function pair(faces) {
  const candidates = [];
  faces.forEach((a, i) => faces.forEach((b, j) => {
    if (j <= i || !parallel(a, b)) return;
    const gap = sideways(a, b);
    if (Math.abs(gap) < MIN_THICKNESS || Math.abs(gap) > MAX_THICKNESS) return;
    const [from, to] = alongOf(a, b);
    const overlap = Math.min(a.to, to) - Math.max(a.from, from);
    if (overlap >= 0.1) candidates.push({ i, j, gap, from: Math.max(a.from, from), to: Math.min(a.to, to) });
  }));
  // The closest faces belong together first; a part of a face is used once.
  candidates.sort((x, y) => Math.abs(x.gap) - Math.abs(y.gap));
  const taken = faces.map(() => []);
  const walls = [];
  let paired = 0;
  for (const c of candidates) {
    const a = faces[c.i];
    const b = faces[c.j];
    const inB = (s) => { const p = pointOn(a, s); return p[0] * b.d[0] + p[1] * b.d[1]; };
    const usedInA = taken[c.j].map(([x, y]) => alongOf(a, { ...b, from: x, to: y }));
    for (const [from, to] of free(c.from, c.to, [...taken[c.i], ...usedInA])) {
      if (to - from < 0.1) continue;
      walls.push({ d: a.d, offset: a.offset + c.gap / 2, from, to, thickness: Math.abs(c.gap) });
      taken[c.i].push([from, to]);
      taken[c.j].push([inB(from), inB(to)].sort((x, y) => x - y));
      paired += 2 * (to - from);
    }
  }
  const total = faces.reduce((sum, f) => sum + f.to - f.from, 0);
  if (paired > total * 0.4) return walls; // what is left over are end caps and details
  return faces.map((f) => ({ ...f, thickness: DEFAULT_THICKNESS }));
}

/** Door and window drawings as boxes: one per inserted block, loose lines grouped when they touch. */
function objectsOf(shapes, type) {
  const boxes = new Map();
  const grow = (box, other) => ({
    min: [Math.min(box.min[0], other.min[0]), Math.min(box.min[1], other.min[1])],
    max: [Math.max(box.max[0], other.max[0]), Math.max(box.max[1], other.max[1])],
  });
  let loose = 0;
  for (const shape of shapes) {
    const key = shape.part ? `p${shape.part.id}` : `l${++loose}`;
    const box = boundsOf([shape]);
    boxes.set(key, boxes.has(key) ? grow(boxes.get(key), box) : box);
  }
  const out = [...boxes.values()];
  const touch = (a, b) => a.min[0] <= b.max[0] + 0.03 && b.min[0] <= a.max[0] + 0.03 && a.min[1] <= b.max[1] + 0.03 && b.min[1] <= a.max[1] + 0.03;
  for (let i = 0; i < out.length; i++) {
    for (let j = i + 1; j < out.length; j++) {
      if (!touch(out[i], out[j])) continue;
      out[i] = grow(out[i], out[j]);
      out.splice(j, 1);
      j = i;
    }
  }
  return out.map((box) => ({ type, ...box }));
}

const corners = (o) => [[o.min[0], o.min[1]], [o.max[0], o.min[1]], [o.max[0], o.max[1]], [o.min[0], o.max[1]]];

/** Where a box lies against a wall line: its stretch along it and the range of its sideways distances. */
function against(line, object) {
  const along = corners(object).map((p) => p[0] * line.d[0] + p[1] * line.d[1]);
  const off = corners(object).map((p) => p[1] * line.d[0] - p[0] * line.d[1] - line.offset);
  return { from: Math.min(...along), to: Math.max(...along), near: Math.min(...off), far: Math.max(...off) };
}

const touchesWall = (hit, wall) => hit.near <= wall.thickness / 2 + 0.1 && hit.far >= -wall.thickness / 2 - 0.1;

/** Doors and windows: a gap between two stretches of one wall that a door or window fills, or one drawn over a wall. */
function openingsIn(walls, objects) {
  const openings = [];
  const unused = new Set(objects);
  for (let i = 0; i < walls.length; i++) {
    for (let j = i + 1; j < walls.length; j++) {
      const a = walls[i];
      const b = walls[j];
      if (!parallel(a, b) || Math.abs(sideways(a, b)) > 0.06 || Math.abs(a.thickness - b.thickness) > 0.08) continue;
      const [from, to] = alongOf(a, b);
      const [start, end] = from >= a.to ? [a.to, from] : [to, a.from];
      if (end - start < JOINT_GAP || end - start > 4) continue;
      const fill = [...unused].find((o) => {
        const hit = against(a, o);
        return touchesWall(hit, a) && Math.min(hit.to, end) - Math.max(hit.from, start) > (end - start) * 0.4;
      });
      if (!fill) continue;
      unused.delete(fill);
      a.from = Math.min(a.from, from);
      a.to = Math.max(a.to, to);
      walls.splice(j, 1);
      for (const o of openings) if (o.wall === b) o.wall = a;
      openings.push({ wall: a, type: fill.type, at: (start + end) / 2, width: end - start });
      j = i;
    }
  }
  for (const object of unused) {
    const found = walls.map((wall) => ({ wall, hit: against(wall, object) }))
      .filter(({ wall, hit }) => touchesWall(hit, wall) && Math.min(hit.to, wall.to) - Math.max(hit.from, wall.from) >= 0.4)
      .sort((x, y) => Math.abs(x.hit.near + x.hit.far) - Math.abs(y.hit.near + y.hit.far))[0];
    if (!found) continue;
    const { wall, hit } = found;
    const from = Math.max(hit.from, wall.from);
    const to = Math.min(hit.to, wall.to);
    const taken = openings.some((o) => o.wall === wall && from < o.at + o.width / 2 && to > o.at - o.width / 2);
    if (!taken && to - from <= 4) openings.push({ wall, type: object.type, at: (from + to) / 2, width: to - from });
  }
  return openings;
}

/** Walls that stop at another wall's face are carried on to its middle line, so that rooms close. */
function meet(walls) {
  const segments = walls.map((w) => ({ a: pointOn(w, w.from), b: pointOn(w, w.to), d: w.d, offset: w.offset, thickness: w.thickness }));
  return segments.map((wall) => {
    const end = (point) => {
      let best = point;
      let reach = Infinity;
      for (const other of segments) {
        const cross = wall.d[0] * other.d[1] - wall.d[1] * other.d[0];
        if (Math.abs(cross) < 0.2) continue;
        const t = ((other.a[0] - point[0]) * other.d[1] - (other.a[1] - point[1]) * other.d[0]) / cross;
        const x = [point[0] + wall.d[0] * t, point[1] + wall.d[1] * t];
        const move = Math.abs(t);
        if (move >= reach || move > other.thickness / 2 + 0.12) continue;
        if (projectOnSegment(x, other.a, other.b).distance > wall.thickness / 2 + 0.12) continue;
        best = x;
        reach = move;
      }
      return best.map((v) => Math.round(v * 1000) / 1000);
    };
    return { a: end(wall.a), b: end(wall.b), thickness: Math.round(wall.thickness * 1000) / 1000 };
  });
}

/**
 * Plan shapes and the layers' roles → { walls: [{ a, b, thickness }], openings: [{ wall (index), type, offset, width }] }.
 */
export function wallsFrom(shapes, layers) {
  const roles = new Map(layers.map((l) => [l.name, l.role]));
  const of = (role) => shapes.filter((s) => roles.get(s.layer) === role);
  const lines = of('wall').flatMap((s) => s.points.slice(1).map((p, i) => lineOf(s.points[i], p))).filter(Boolean);
  if (lines.length > 8000) throw Object.assign(new Error('too-big'), { code: 'too-big' });
  let walls = pair(joinLines(lines, 0.01));
  walls = joinLines(walls, JOINT_GAP, (a, b) => Math.abs(a.thickness - b.thickness) < 0.03);
  const openings = openingsIn(walls, [...objectsOf(of('door'), 'door'), ...objectsOf(of('window'), 'window')]);
  const kept = walls.filter((w) => w.to - w.from >= Math.max(0.2, w.thickness));
  const segments = meet(kept);
  return {
    walls: segments,
    openings: openings.filter((o) => kept.includes(o.wall)).map((o) => {
      const index = kept.indexOf(o.wall);
      const { a } = segments[index];
      const centre = pointOn(o.wall, o.at);
      return { wall: index, type: o.type, offset: Math.round(Math.hypot(centre[0] - a[0], centre[1] - a[1]) * 1000) / 1000, width: Math.round(o.width * 1000) / 1000 };
    }),
  };
}

const escapeXml = (s) => String(s).replace(/[&<>"]/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));

/** The drawing itself as a picture to check the walls against: an SVG data URL, and its shape (height / width). */
export function drawingImage({ shapes, width, depth }) {
  const w = Math.max(width, 0.001);
  const h = Math.max(depth, 0.001);
  const pixels = 3000 / Math.max(w, h);
  const paths = shapes.map((s) => `M${s.points.map((p) => p.join(' ')).join('L')}`).join('');
  const svg = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${escapeXml(w)} ${escapeXml(h)}" width="${Math.round(w * pixels)}" height="${Math.round(h * pixels)}" preserveAspectRatio="none"><path d="${paths}" fill="none" stroke="#1565c0" stroke-width="${1.5 / pixels}"/></svg>`;
  return { src: `data:image/svg+xml;charset=utf-8,${encodeURIComponent(svg)}`, aspect: h / w };
}
