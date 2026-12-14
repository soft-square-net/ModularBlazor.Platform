// MudTail XR: rooms scanned with Apple's RoomPlan (a CapturedRoom saved as JSON). Apple does not document the file's
// layout, so this reads the variants Swift's encoder is likely to write, and has not been tried on a real export.
// RoomPlan measures surfaces, not walls: the lines it gives are the walls' inside faces, and the thickness is ours.

import { wallLine } from './panorama.js';

const round = (v) => Math.round(v * 1000) / 1000;
const items = (v) => (Array.isArray(v) ? v : []);

/** 16 numbers, column by column, from a flat list or four columns. */
function matrix(value) {
  const flat = Array.isArray(value) ? value.flatMap((v) => (typeof v === 'number' ? [v] : Object.values(v ?? {}))) : Object.values(value?.columns ?? {}).flatMap((v) => Object.values(v));
  return flat.length === 16 && flat.every(Number.isFinite) ? flat : null;
}

function size(value) {
  const list = Array.isArray(value) ? value : [value?.x, value?.y, value?.z];
  return list.length === 3 && list.every(Number.isFinite) ? list : null;
}

/** "chair", { chair: {} } → "chair". */
const kind = (category) => (typeof category === 'string' ? category : Object.keys(category ?? {})[0] ?? '');

function read(entry) {
  const m = matrix(entry?.transform);
  const d = size(entry?.dimensions);
  if (!m || !d) return null;
  const turn = Math.atan2(m[2], m[0]); // the local x axis, seen from above
  return { x: m[12], y: m[13], z: m[14], turn, width: d[0], height: d[1], depth: d[2], category: kind(entry.category) };
}

const ends = (s) => {
  const half = [(Math.cos(s.turn) * s.width) / 2, (Math.sin(s.turn) * s.width) / 2];
  return [[s.x - half[0], s.z - half[1]], [s.x + half[0], s.z + half[1]]];
};

/** The wall lines joined into one closed outline, or null when they do not close. */
function loop(lines, reach = 0.35) {
  const rest = lines.slice(1);
  const points = [...lines[0]];
  while (rest.length) {
    const last = points.at(-1);
    let best = null;
    rest.forEach((line, i) => line.forEach((p, end) => {
      const gap = Math.hypot(p[0] - last[0], p[1] - last[1]);
      if (gap <= reach && (!best || gap < best.gap)) best = { i, end, gap };
    }));
    if (!best) return null;
    const [line] = rest.splice(best.i, 1);
    const [near, far] = best.end ? [line[1], line[0]] : line;
    points[points.length - 1] = [(last[0] + near[0]) / 2, (last[1] + near[1]) / 2];
    points.push(far);
  }
  const first = points[0];
  const last = points.pop();
  if (points.length < 3 || Math.hypot(first[0] - last[0], first[1] - last[1]) > reach) return null;
  points[0] = [(first[0] + last[0]) / 2, (first[1] + last[1]) / 2];
  return points;
}

/** Which catalogue piece a scanned object becomes, or null to leave it out. */
function piece(o) {
  const long = Math.max(o.width, o.depth);
  return {
    bed: Math.min(o.width, o.depth) > 1.25 ? 'double-bed' : 'single-bed',
    sofa: long < 1.2 ? 'armchair' : 'sofa',
    chair: 'chair',
    table: o.height < 0.6 ? 'coffee-table' : 'dining-table',
    storage: o.height > 1.4 ? 'wardrobe' : 'nightstand',
    refrigerator: 'fridge', stove: 'stove', oven: 'stove', sink: 'sink', toilet: 'toilet', bathtub: 'bathtub',
    washerDryer: 'washer', dishwasher: 'counter',
  }[o.category] ?? null;
}

/**
 * A CapturedRoom → { walls: [{ a, b }], openings: [{ type, at, width, height, sill }], furniture, height, skipped },
 * turned so the walls run across and down the page, with its top left near [0, 0]. Null when it holds no walls.
 */
export function parseRoomPlan(json, thickness = 0.15) {
  const walls = items(json?.walls).map(read).filter((w) => w && w.width > 0.05);
  if (!walls.length) return null;
  const floor = Math.min(...walls.map((w) => w.y - w.height / 2));

  // The average wall direction modulo 90°, long walls counting more.
  const by = -Math.atan2(walls.reduce((s, w) => s + Math.sin(4 * w.turn) * w.width, 0), walls.reduce((s, w) => s + Math.cos(4 * w.turn) * w.width, 0)) / 4;
  const spin = ([x, z]) => [x * Math.cos(by) - z * Math.sin(by), x * Math.sin(by) + z * Math.cos(by)];
  const lines = walls.map((w) => ends(w).map(spin));
  const min = [0, 1].map((axis) => Math.min(...lines.flat().map((p) => p[axis])));
  const place = (p) => [round(p[0] - min[0]), round(p[1] - min[1])];

  const outline = loop(lines);
  const middles = outline ? wallLine(outline.map(place), thickness) : null;
  const out = middles ? middles.map((a, i) => ({ a, b: middles[(i + 1) % middles.length] })) : lines.map(([a, b]) => ({ a: place(a), b: place(b) }));

  const openings = [['doors', 'door'], ['windows', 'window'], ['openings', 'door']].flatMap(([key, type]) => items(json[key]).map(read).filter(Boolean).map((o) => ({
    type, at: place(spin([o.x, o.z])), width: round(o.width), height: round(o.height),
    sill: type === 'door' ? 0 : round(Math.max(0, o.y - o.height / 2 - floor)),
  })));

  let skipped = 0;
  const furniture = [];
  for (const o of items(json.objects).map(read).filter(Boolean)) {
    const item = piece(o);
    if (!item) { skipped += 1; continue; }
    // A bed's length is its depth here (the head is its back); turn one that was measured the other way.
    const sideways = o.category === 'bed' && o.width > o.depth * 1.15;
    const degrees = ((o.turn + by) * 180) / Math.PI + (sideways ? 90 : 0);
    furniture.push({
      item, position: place(spin([o.x, o.z])), rotation: round(((degrees % 360) + 360) % 360),
      width: round(sideways ? o.depth : o.width), depth: round(sideways ? o.width : o.depth), height: round(o.height),
    });
  }
  return { walls: out, openings, furniture, height: round(Math.max(...walls.map((w) => w.height))), skipped };
}
