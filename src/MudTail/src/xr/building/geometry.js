// MudTail XR: floor-plan geometry as plain numbers (no DOM, no Three.js). Plan points are [x, z] in metres, seen from
// above with -Z up the page. Rooms are not drawn: they are the closed spaces the walls leave.

const EPS = 1e-9;
/** Points closer than this (metres) are the same point. */
export const JOIN = 0.02;

export const distance = (a, b) => Math.hypot(b[0] - a[0], b[1] - a[1]);
export const samePoint = (a, b, eps = JOIN) => distance(a, b) <= eps;

/** The closest point of segment a–b to p: { point, t (0…1), distance }. */
export function projectOnSegment(p, a, b) {
  const dx = b[0] - a[0];
  const dz = b[1] - a[1];
  const len = dx * dx + dz * dz;
  const t = len < EPS ? 0 : Math.max(0, Math.min(1, ((p[0] - a[0]) * dx + (p[1] - a[1]) * dz) / len));
  const point = [a[0] + dx * t, a[1] + dz * t];
  return { point, t, distance: distance(p, point) };
}

/** Signed area: positive for the rooms findFaces() returns. */
export function polygonArea(points) {
  let sum = 0;
  for (let i = 0; i < points.length; i++) {
    const [x1, z1] = points[i];
    const [x2, z2] = points[(i + 1) % points.length];
    sum += x1 * z2 - x2 * z1;
  }
  return sum / 2;
}

export function pointInPolygon(p, points) {
  let inside = false;
  for (let i = 0, j = points.length - 1; i < points.length; j = i++) {
    const [xi, zi] = points[i];
    const [xj, zj] = points[j];
    if (zi > p[1] !== zj > p[1] && p[0] < ((xj - xi) * (p[1] - zi)) / (zj - zi) + xi) inside = !inside;
  }
  return inside;
}

export const inFace = (p, face) => pointInPolygon(p, face.points) && !face.holes.some((h) => pointInPolygon(p, h));

/** A point well inside a room (for its label): the sample farthest from every edge. */
export function innerPoint(points, holes = []) {
  const xs = points.map((p) => p[0]);
  const zs = points.map((p) => p[1]);
  const [x0, x1, z0, z1] = [Math.min(...xs), Math.max(...xs), Math.min(...zs), Math.max(...zs)];
  const rings = [points, ...holes];
  let best = null;
  let bestDistance = -1;
  const steps = 24;
  for (let i = 1; i < steps; i++) {
    for (let j = 1; j < steps; j++) {
      const p = [x0 + ((x1 - x0) * i) / steps, z0 + ((z1 - z0) * j) / steps];
      if (!inFace(p, { points, holes })) continue;
      let nearest = Infinity;
      for (const ring of rings) for (let k = 0; k < ring.length; k++) nearest = Math.min(nearest, projectOnSegment(p, ring[k], ring[(k + 1) % ring.length]).distance);
      // Ties go to the sample nearest the middle, so a plain rectangle is labelled in its centre.
      const score = nearest - distance(p, [(x0 + x1) / 2, (z0 + z1) / 2]) * 1e-3;
      if (score > bestDistance) { best = p; bestDistance = score; }
    }
  }
  return best ?? points[0];
}

function crossing(a, b, c, d) {
  const rx = b[0] - a[0];
  const rz = b[1] - a[1];
  const sx = d[0] - c[0];
  const sz = d[1] - c[1];
  const den = rx * sz - rz * sx;
  if (Math.abs(den) < EPS) return null;
  const t = ((c[0] - a[0]) * sz - (c[1] - a[1]) * sx) / den;
  const u = ((c[0] - a[0]) * rz - (c[1] - a[1]) * rx) / den;
  return t >= 0 && t <= 1 && u >= 0 && u <= 1 ? [a[0] + rx * t, a[1] + rz * t] : null;
}

/** Walls cut where they meet: { points: [[x, z]], edges: [{ a, b, thickness }] } with a, b as point indexes. */
export function planarGraph(walls) {
  const points = [];
  const indexOf = (p) => {
    const found = points.findIndex((q) => samePoint(p, q));
    return found >= 0 ? found : points.push([p[0], p[1]]) - 1;
  };
  for (const w of walls) { indexOf(w.a); indexOf(w.b); }
  for (let i = 0; i < walls.length; i++) {
    for (let j = i + 1; j < walls.length; j++) {
      const at = crossing(walls[i].a, walls[i].b, walls[j].a, walls[j].b);
      if (at) indexOf(at);
    }
  }
  const edges = new Map();
  for (const w of walls) {
    const on = points.map((p, i) => ({ i, ...projectOnSegment(p, w.a, w.b) })).filter((h) => h.distance <= JOIN).sort((m, n) => m.t - n.t);
    for (let k = 1; k < on.length; k++) {
      const [a, b] = [on[k - 1].i, on[k].i];
      if (a !== b) edges.set(a < b ? `${a}-${b}` : `${b}-${a}`, { a, b, thickness: w.thickness });
    }
  }
  return { points, edges: [...edges.values()] };
}

/** The floor of a room between the wall faces: each edge moved in by half its wall. */
function inset(points, halves) {
  const lines = points.map((p, i) => {
    const q = points[(i + 1) % points.length];
    const len = distance(p, q) || 1;
    const d = [(q[0] - p[0]) / len, (q[1] - p[1]) / len];
    const n = [-d[1], d[0]]; // into the room
    return { p: [p[0] + n[0] * halves[i], p[1] + n[1] * halves[i]], d, q: [q[0] + n[0] * halves[i], q[1] + n[1] * halves[i]] };
  });
  return lines.map((line, i) => {
    const before = lines[(i + lines.length - 1) % lines.length];
    const den = before.d[0] * line.d[1] - before.d[1] * line.d[0];
    if (Math.abs(den) < 1e-3) return line.p;
    const t = ((line.p[0] - before.p[0]) * line.d[1] - (line.p[1] - before.p[1]) * line.d[0]) / den;
    return [before.p[0] + before.d[0] * t, before.p[1] + before.d[1] * t];
  });
}

/**
 * The closed spaces between walls: [{ points, holes, area (to wall centres), netArea (between wall faces), label }].
 * A wall that only sticks into a room (or stands alone) is not part of its outline.
 */
export function findFaces(walls, { minArea = 0.2 } = {}) {
  const { points, edges } = planarGraph(walls);
  const links = points.map(() => new Map());
  for (const e of edges) { links[e.a].set(e.b, e.thickness); links[e.b].set(e.a, e.thickness); }
  // Dead ends cannot bound a room.
  const queue = links.map((_, i) => i).filter((i) => links[i].size === 1);
  while (queue.length) {
    const i = queue.pop();
    for (const j of links[i].keys()) { links[j].delete(i); if (links[j].size === 1) queue.push(j); }
    links[i].clear();
  }
  const component = [];
  links.forEach((_, start) => {
    if (component[start] !== undefined) return;
    const stack = [start];
    component[start] = start;
    while (stack.length) for (const j of links[stack.pop()].keys()) if (component[j] === undefined) { component[j] = start; stack.push(j); }
  });
  const angle = (from, to) => Math.atan2(points[to][1] - points[from][1], points[to][0] - points[from][0]);
  const around = links.map((l, i) => [...l.keys()].sort((a, b) => angle(i, a) - angle(i, b)));

  const done = new Set();
  const inner = [];
  const outer = [];
  for (let from = 0; from < points.length; from++) {
    for (const first of around[from]) {
      if (done.has(`${from}>${first}`)) continue;
      const ring = [];
      const halves = [];
      let u = from;
      let v = first;
      while (!done.has(`${u}>${v}`)) {
        done.add(`${u}>${v}`);
        ring.push(points[u]);
        halves.push(links[u].get(v) / 2);
        const next = around[v];
        const w = next[(next.indexOf(u) + next.length - 1) % next.length];
        u = v;
        v = w;
      }
      const area = polygonArea(ring);
      (area > 0 ? inner : outer).push({ points: ring, halves, area, component: component[from], holes: [], holeArea: 0 });
    }
  }
  // A group of walls standing inside a room is a hole in it.
  for (const ring of outer) {
    const host = inner.filter((f) => f.component !== ring.component && pointInPolygon(ring.points[0], f.points)).sort((a, b) => a.area - b.area)[0];
    if (host) { host.holes.push(ring.points); host.holeArea -= ring.area; }
  }
  return inner.filter((f) => f.area - f.holeArea >= minArea).map((f) => {
    const area = f.area - f.holeArea;
    const clear = polygonArea(inset(f.points, f.halves));
    return {
      points: f.points, holes: f.holes, area,
      netArea: clear > 0 && clear - f.holeArea > 0 && clear <= f.area ? clear - f.holeArea : area,
      label: innerPoint(f.points, f.holes),
    };
  });
}

function meet(p, d, q, e) {
  const den = d[0] * e[1] - d[1] * e[0];
  if (Math.abs(den) < 1e-3) return null;
  const t = ((q[0] - p[0]) * e[1] - (q[1] - p[1]) * e[0]) / den;
  return [p[0] + d[0] * t, p[1] + d[1] * t];
}

/**
 * The mitred ends of every wall where walls share an end: Map wallId → { a: { left, right, node }, b: { … } }. left and
 * right are as seen walking from a to b; node is set where three or more walls meet, to close the middle.
 */
export function wallJoints(walls) {
  const nodes = [];
  for (const wall of walls) {
    for (const end of ['a', 'b']) {
      const p = wall[end];
      const q = wall[end === 'a' ? 'b' : 'a'];
      const len = distance(p, q) || 1;
      const d = [(q[0] - p[0]) / len, (q[1] - p[1]) / len];
      let node = nodes.find((n) => samePoint(n.point, p));
      if (!node) nodes.push(node = { point: p, ends: [] });
      node.ends.push({ wall, end, d, n: [-d[1], d[0]], half: wall.thickness / 2, angle: Math.atan2(d[1], d[0]) });
    }
  }
  const out = new Map(walls.map((w) => [w.id, {}]));
  for (const node of nodes) {
    const p = node.point;
    const ends = node.ends.sort((a, b) => a.angle - b.angle);
    // Each end's two sides, as seen looking out from the joint.
    for (const e of ends) {
      e.plus = [p[0] + e.n[0] * e.half, p[1] + e.n[1] * e.half];
      e.minus = [p[0] - e.n[0] * e.half, p[1] - e.n[1] * e.half];
    }
    if (ends.length > 1) {
      ends.forEach((e, i) => {
        const next = ends[(i + 1) % ends.length];
        const corner = meet(e.plus, e.d, [p[0] - next.n[0] * next.half, p[1] - next.n[1] * next.half], next.d);
        // Very sharp corners would spike far out; they stay square.
        if (corner && distance(corner, p) <= 4 * Math.max(e.half, next.half) * 2) { e.plus = corner; next.minus = corner; }
      });
    }
    for (const e of ends) {
      out.get(e.wall.id)[e.end] = e.end === 'a'
        ? { left: e.plus, right: e.minus, node: ends.length > 2 ? p : null }
        : { left: e.minus, right: e.plus, node: ends.length > 2 ? p : null };
    }
  }
  return out;
}

/** The openings of a wall that fit on it, in order, without overlaps: [{ ...opening, from, to }] in metres from a. */
export function placedOpenings(wall, openings, height) {
  const length = distance(wall.a, wall.b);
  let last = 0;
  return openings.filter((o) => o.wall === wall.id)
    .map((o) => {
      const width = Math.min(o.width, length);
      const from = Math.max(0, Math.min(length - width, o.offset - width / 2));
      const sill = Math.min(o.type === 'door' ? 0 : o.sill, height - 0.05);
      return { ...o, from, to: from + width, sill, height: Math.max(0.05, Math.min(o.height, height - sill)) };
    })
    .sort((m, n) => m.from - n.from)
    .filter((o) => (o.from >= last - 1e-6 ? ((last = o.to), true) : false));
}

/** A wall as solid prisms around its openings: [{ polygon: [[x, z]], y0, y1 }]. */
export function wallPieces(wall, joint, openings, height) {
  const length = distance(wall.a, wall.b);
  if (length < JOIN) return [];
  const d = [(wall.b[0] - wall.a[0]) / length, (wall.b[1] - wall.a[1]) / length];
  const n = [-d[1], d[0]];
  const half = wall.thickness / 2;
  const at = (s, side) => [wall.a[0] + d[0] * s + n[0] * half * side, wall.a[1] + d[1] * s + n[1] * half * side];
  const polygon = (from, to) => {
    const start = from <= 1e-6;
    const end = to >= length - 1e-6;
    const points = [start ? joint.a.left : at(from, 1), end ? joint.b.left : at(to, 1)];
    if (end && joint.b.node) points.push(joint.b.node);
    points.push(end ? joint.b.right : at(to, -1), start ? joint.a.right : at(from, -1));
    if (start && joint.a.node) points.push(joint.a.node);
    return points;
  };
  const pieces = [];
  const add = (from, to, y0, y1) => { if (to - from > 1e-4 && y1 - y0 > 1e-4) pieces.push({ polygon: polygon(from, to), y0, y1 }); };
  let cursor = 0;
  for (const o of placedOpenings(wall, openings, height)) {
    add(cursor, o.from, 0, height);
    add(o.from, o.to, 0, o.sill);
    add(o.from, o.to, o.sill + o.height, height);
    cursor = o.to;
  }
  add(cursor, length, 0, height);
  return pieces;
}

/**
 * Where a point being drawn lands: a wall end, else a wall line, else (from a previous point) a straight 45° direction,
 * else the grid. Returns { point, kind: 'end' | 'wall' | 'angle' | 'free' }.
 */
export function snapPoint(p, walls, { from = null, reach = 0.2, grid = 0.05, angles = true } = {}) {
  let best = null;
  for (const wall of walls) for (const end of [wall.a, wall.b]) {
    const d = distance(p, end);
    if (d <= reach && (!best || d < best.d)) best = { d, point: [...end], kind: 'end' };
  }
  if (best) return { point: best.point, kind: best.kind };
  const round = (v) => Math.round(Math.round(v / grid) * grid * 1000) / 1000;
  let point = [round(p[0]), round(p[1])];
  let kind = 'free';
  if (from && angles) {
    const length = distance(from, p);
    const raw = Math.atan2(p[1] - from[1], p[0] - from[0]);
    const snapped = Math.round(raw / (Math.PI / 4)) * (Math.PI / 4);
    if (Math.abs(raw - snapped) < (6 * Math.PI) / 180) {
      const along = Math.round(length / grid) * grid;
      point = [from[0] + Math.cos(snapped) * along, from[1] + Math.sin(snapped) * along].map((v) => Math.round(v * 1000) / 1000);
      kind = 'angle';
    }
  }
  for (const wall of walls) {
    const hit = projectOnSegment(p, wall.a, wall.b);
    if (hit.distance <= reach && (!best || hit.distance < best.d)) best = { d: hit.distance, wall };
  }
  if (!best) return { point, kind };
  // Onto the wall line: along the drawn direction when there is one, so a straight wall stays straight.
  const { a, b } = best.wall;
  if (kind === 'angle') {
    const crossed = meet(from, [point[0] - from[0], point[1] - from[1]], a, [b[0] - a[0], b[1] - a[1]]);
    if (crossed && distance(crossed, p) <= reach * 1.5) return { point: crossed, kind: 'wall' };
  }
  return { point: projectOnSegment(point, a, b).point, kind: 'wall' };
}
