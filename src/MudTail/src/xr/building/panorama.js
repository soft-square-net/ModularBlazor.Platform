// MudTail XR: a room from one 360° photo (equirectangular, 2:1). The camera stands level at a known height, so every
// point clicked on the floor line has one place on the floor: the direction gives the bearing, the angle below the
// horizon gives the distance. Picture points are [u, v] from 0 to 1; plan points are [x, z] in metres around the camera,
// with the middle of the picture looking towards -z (up the page).

import { polygonArea, projectOnSegment } from './geometry.js';

export const CAMERA_HEIGHT = 1.5;
/** Below the horizon by less than this (radians) the distance is too uncertain to use. */
const MIN_DIP = 0.03;

const yawOf = (u) => (u - 0.5) * 2 * Math.PI;
const pitchOf = (v) => (0.5 - v) * Math.PI;
const round = (v) => Math.round(v * 1000) / 1000;

/** The floor point seen at a picture point, or null when it is not clearly below the horizon. */
export function floorPoint([u, v], height) {
  const dip = -pitchOf(v);
  if (dip < MIN_DIP) return null;
  const reach = height / Math.tan(dip);
  return [Math.sin(yawOf(u)) * reach, -Math.cos(yawOf(u)) * reach];
}

/** Where the point above [x, z] at height y shows in the picture. */
export function project([x, z], y, height) {
  const u = Math.atan2(x, -z) / (2 * Math.PI) + 0.5;
  return [u - Math.floor(u), 0.5 - Math.atan2(y - height, Math.hypot(x, z)) / Math.PI];
}

/** The ceiling's height from a click on a ceiling corner, using the floor corner in the nearest direction. */
export function ceilingHeight([u, v], corners, height) {
  const pitch = pitchOf(v);
  if (pitch < MIN_DIP || !corners.length) return null;
  const turn = (p) => Math.abs(Math.atan2(Math.sin(yawOf(u) - Math.atan2(p[0], -p[1])), Math.cos(yawOf(u) - Math.atan2(p[0], -p[1]))));
  const corner = corners.reduce((best, p) => (turn(p) < turn(best) ? p : best));
  return round(height + Math.hypot(...corner) * Math.tan(pitch));
}

const edges = (points) => points.map((a, i) => [a, points[(i + 1) % points.length]]);

/**
 * Turns the outline so its walls run across and down the page and, when `square`, makes every corner a right angle.
 * Walls more than 25° off the two directions mean the room is not square: it is then only turned.
 */
export function straighten(points, square = true) {
  // The average wall direction, taken modulo 90°, long walls counting more.
  let sin = 0;
  let cos = 0;
  for (const [a, b] of edges(points)) {
    const angle = 4 * Math.atan2(b[1] - a[1], b[0] - a[0]);
    const length = Math.hypot(b[0] - a[0], b[1] - a[1]);
    sin += Math.sin(angle) * length;
    cos += Math.cos(angle) * length;
  }
  const by = -Math.atan2(sin, cos) / 4;
  const turned = points.map(([x, z]) => [x * Math.cos(by) - z * Math.sin(by), x * Math.sin(by) + z * Math.cos(by)]);
  if (!square) return turned.map((p) => p.map(round));
  const across = [];
  for (const [a, b] of edges(turned)) {
    const angle = (Math.abs(Math.atan2(b[1] - a[1], b[0] - a[0])) * 180) / Math.PI;
    const off = Math.min(angle, Math.abs(angle - 90), Math.abs(angle - 180));
    if (off > 25) return turned.map((p) => p.map(round));
    across.push(angle < 45 || angle > 135);
  }
  // Corners joined by a wall across the page share their z; by a wall down the page, their x.
  const out = turned.map((p) => [...p]);
  for (const axis of [0, 1]) {
    const group = turned.map((_, i) => i);
    const root = (i) => (group[i] === i ? i : (group[i] = root(group[i])));
    across.forEach((flat, i) => { if (flat === (axis === 1)) group[root(i)] = root((i + 1) % turned.length); });
    for (let i = 0; i < turned.length; i++) {
      const same = turned.filter((_, j) => root(j) === root(i));
      out[i][axis] = same.reduce((sum, p) => sum + p[axis], 0) / same.length;
    }
  }
  return out.map((p) => p.map(round));
}

/** The clicks on the inside of a room → the middle lines of walls `thickness` thick around it. */
export function wallLine(points, thickness) {
  const outward = polygonArea(points) > 0 ? 1 : -1;
  const lines = edges(points).map(([a, b]) => {
    const length = Math.hypot(b[0] - a[0], b[1] - a[1]) || 1;
    const d = [(b[0] - a[0]) / length, (b[1] - a[1]) / length];
    const n = [d[1] * outward, -d[0] * outward];
    return { a: [a[0] + (n[0] * thickness) / 2, a[1] + (n[1] * thickness) / 2], d, n };
  });
  return points.map((point, i) => {
    const one = lines[(i + lines.length - 1) % lines.length];
    const two = lines[i];
    const cross = one.d[0] * two.d[1] - one.d[1] * two.d[0];
    if (Math.abs(cross) < 0.05) return [round(point[0] + (two.n[0] * thickness) / 2), round(point[1] + (two.n[1] * thickness) / 2)];
    const t = ((two.a[0] - one.a[0]) * two.d[1] - (two.a[1] - one.a[1]) * two.d[0]) / cross;
    return [round(one.a[0] + one.d[0] * t), round(one.a[1] + one.d[1] * t)];
  });
}

/** Turns an outline a quarter clockwise around its middle. */
export function quarterTurn(points) {
  const [cx, cz] = middle(points);
  return points.map(([x, z]) => [round(cx - (z - cz)), round(cz + (x - cx))]);
}

export function middle(points) {
  const xs = points.map((p) => p[0]);
  const zs = points.map((p) => p[1]);
  return [(Math.min(...xs) + Math.max(...xs)) / 2, (Math.min(...zs) + Math.max(...zs)) / 2];
}

export const moveTo = (points, at) => {
  const [cx, cz] = middle(points);
  return points.map(([x, z]) => [round(x + at[0] - cx), round(z + at[1] - cz)]);
};

/**
 * Shifts an outline so that it shares the lines of walls already there: its walls that run across or down the page move
 * onto a parallel wall within `reach`, so two rooms side by side get one wall between them.
 */
export function snapOutline(points, walls, reach = 0.3) {
  const shift = [0, 1].map((axis) => {
    const other = 1 - axis;
    let best = null;
    for (const [a, b] of edges(points)) {
      if (Math.abs(a[axis] - b[axis]) > 0.01) continue;
      for (const w of walls) {
        if (Math.abs(w.a[axis] - w.b[axis]) > 0.01) continue;
        const move = w.a[axis] - a[axis];
        const apart = Math.max(Math.min(a[other], b[other]) - Math.max(w.a[other], w.b[other]), Math.min(w.a[other], w.b[other]) - Math.max(a[other], b[other]));
        if (Math.abs(move) <= reach && apart <= reach && (best === null || Math.abs(move) < Math.abs(best))) best = move;
      }
    }
    return best;
  });
  let next = points.map(([x, z]) => [round(x + (shift[0] ?? 0)), round(z + (shift[1] ?? 0))]);
  // Then a corner near an existing one, along whichever direction no wall has decided.
  const corners = walls.flatMap((w) => [w.a, w.b]);
  for (const axis of [0, 1]) {
    if (shift[axis] !== null) continue;
    let best = null;
    for (const p of next) for (const c of corners) {
      if (Math.hypot(c[0] - p[0], c[1] - p[1]) <= reach && (best === null || Math.abs(c[axis] - p[axis]) < Math.abs(best))) best = c[axis] - p[axis];
    }
    if (best !== null) next = next.map((p) => { const q = [...p]; q[axis] = round(q[axis] + best); return q; });
  }
  return next;
}

/** The sides of an outline not already covered by a wall on the same line: [{ a, b }]. */
export function missingSides(points, walls) {
  const out = [];
  for (const [a, b] of edges(points)) {
    const length = Math.hypot(b[0] - a[0], b[1] - a[1]);
    if (length < 0.05) continue;
    let open = [[0, length]];
    const d = [(b[0] - a[0]) / length, (b[1] - a[1]) / length];
    for (const w of walls) {
      const off = (p) => Math.abs((p[1] - a[1]) * d[0] - (p[0] - a[0]) * d[1]);
      if (off(w.a) > 0.05 || off(w.b) > 0.05) continue;
      const [from, to] = [w.a, w.b].map((p) => (p[0] - a[0]) * d[0] + (p[1] - a[1]) * d[1]).sort((x, y) => x - y);
      open = open.flatMap(([x, y]) => (to <= x || from >= y ? [[x, y]] : [[x, from], [to, y]].filter(([p, q]) => q - p > 0.05)));
    }
    for (const [from, to] of open) out.push({ a: [round(a[0] + d[0] * from), round(a[1] + d[1] * from)], b: [round(a[0] + d[0] * to), round(a[1] + d[1] * to)] });
  }
  return out;
}

/** Where a picture point falls on the walls standing on the floor corners: { wall (side index), along (0 to 1), height }. */
export function wallPoint([u, v], corners, height) {
  if (corners.length < 3) return null;
  const d = [Math.sin(yawOf(u)), -Math.cos(yawOf(u))];
  let best = null;
  edges(corners).forEach(([a, b], wall) => {
    const side = [b[0] - a[0], b[1] - a[1]];
    const cross = d[0] * side[1] - d[1] * side[0];
    if (Math.abs(cross) < 1e-9) return;
    const reach = (a[0] * side[1] - a[1] * side[0]) / cross;
    const along = (a[0] * d[1] - a[1] * d[0]) / cross;
    // A click a little past a corner still belongs to the wall.
    if (reach <= 0 || along < -0.02 || along > 1.02 || (best && reach >= best.reach)) return;
    best = { wall, along: Math.min(1, Math.max(0, along)), reach };
  });
  if (!best) return null;
  return { wall: best.wall, along: best.along, height: height + best.reach * Math.tan(pitchOf(v)) };
}

/** A door or window from two opposite corners of it in the picture, or null when they are not on one wall. */
export function openingFrom(type, one, two, corners, height) {
  const a = wallPoint(one, corners, height);
  const b = wallPoint(two, corners, height);
  if (!a || !b || a.wall !== b.wall) return null;
  const [from, to] = [corners[a.wall], corners[(a.wall + 1) % corners.length]];
  const width = Math.abs(a.along - b.along) * Math.hypot(to[0] - from[0], to[1] - from[1]);
  const sill = type === 'door' ? 0 : Math.max(0, Math.min(a.height, b.height));
  const tall = Math.max(a.height, b.height) - sill;
  if (width < 0.2 || tall < 0.2) return null;
  return { type, wall: a.wall, along: (a.along + b.along) / 2, width: round(width), height: round(tall), sill: round(sill) };
}

/** Moves openings from the clicked outline to the walls' middle lines: `along` is then a fraction of that side. */
export function onWallLine(openings, inside, outline) {
  return openings.map((o) => {
    const [a, b] = [inside[o.wall], inside[(o.wall + 1) % inside.length]];
    const at = [a[0] + (b[0] - a[0]) * o.along, a[1] + (b[1] - a[1]) * o.along];
    return { ...o, along: projectOnSegment(at, outline[o.wall], outline[(o.wall + 1) % outline.length]).t };
  });
}

/** The plan points of openings on an outline, wherever it has been moved or turned. */
export const openingPoints = (openings, outline) => openings.map(({ wall, along, ...o }) => {
  const [a, b] = [outline[wall], outline[(wall + 1) % outline.length]];
  return { ...o, at: [round(a[0] + (b[0] - a[0]) * along), round(a[1] + (b[1] - a[1]) * along)] };
});
