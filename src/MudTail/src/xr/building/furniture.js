// MudTail XR: the furniture catalogue. Every piece is drawn here from boxes and cylinders, so there is nothing to
// download and nothing to license; the same parts make the 2D plan symbol and the 3D model.
//
// A piece sits on the floor around its own middle: x is its width, z its depth with the back at -z (the side that goes
// against a wall), y its height. Plan rotations are in degrees, clockwise seen from above.

import { distance, projectOnSegment } from './geometry.js';

export const MATERIALS = {
  wood: '#a1795a', white: '#f2f0ec', linen: '#e8e2d6', dark: '#3a3f45', metal: '#b8bec4', glass: '#9fd3f5', green: '#5b8c5a',
};

export const CATEGORIES = [['living', 'Living room'], ['bedroom', 'Bedroom'], ['dining', 'Dining and work'], ['kitchen', 'Kitchen'], ['bathroom', 'Bathroom'], ['other', 'Other']];

/** A box whose middle is at (x, z) and whose underside is at y. */
const box = (x, y, z, w, h, d, material = 'main') => ({ shape: 'box', x, y, z, w, h, d, material });
const cylinder = (x, y, z, radius, h, material = 'main') => ({ shape: 'cylinder', x, y, z, w: radius * 2, h, d: radius * 2, material });

/** Four legs just inside the corners. */
function legs(w, d, h, size = 0.05, material = 'wood') {
  const x = w / 2 - size;
  const z = d / 2 - size;
  return [[-x, -z], [x, -z], [x, z], [-x, z]].map(([a, b]) => box(a, 0, b, size, h, size, material));
}

function sofa(w, d, h) {
  const arm = Math.min(0.18, w * 0.15);
  const back = d * 0.25;
  const seats = Math.max(1, Math.round((w - 2 * arm) / 0.65));
  const seat = (w - 2 * arm) / seats;
  return [
    box(0, 0.05, 0, w, h * 0.3, d),
    box(0, 0.05 + h * 0.3, -d / 2 + back / 2, w, h * 0.65 - 0.05, back),
    box(-w / 2 + arm / 2, 0.05 + h * 0.3, back / 2, arm, h * 0.3, d - back),
    box(w / 2 - arm / 2, 0.05 + h * 0.3, back / 2, arm, h * 0.3, d - back),
    ...Array.from({ length: seats }, (_, i) => box(-w / 2 + arm + seat * (i + 0.5), 0.05 + h * 0.3, back / 2, seat - 0.03, h * 0.18, d - back - 0.04)),
  ];
}

function bed(w, d, h) {
  const pillows = w > 1.2 ? 2 : 1;
  const pillow = (w - 0.1) / pillows;
  return [
    box(0, 0, 0, w, h * 0.3, d, 'wood'),
    box(0, h * 0.3, 0.02, w - 0.08, h * 0.22, d - 0.1, 'white'),
    box(0, h * 0.52, d * 0.16, w - 0.06, h * 0.06, d * 0.62),
    box(0, 0, -d / 2 + 0.04, w, h, 0.08, 'wood'),
    ...Array.from({ length: pillows }, (_, i) => box(-w / 2 + 0.05 + pillow * (i + 0.5), h * 0.52, -d / 2 + 0.32, pillow - 0.1, 0.1, 0.36, 'linen')),
  ];
}

const table = (w, d, h) => [box(0, h - 0.04, 0, w, 0.04, d), ...legs(w, d, h - 0.04, 0.06, 'main')];

function chair(w, d, h) {
  const seat = Math.min(0.46, h * 0.52);
  return [box(0, seat - 0.05, 0, w, 0.05, d), box(0, seat, -d / 2 + 0.025, w, h - seat, 0.05), ...legs(w, d, seat - 0.05, 0.04)];
}

/** A cupboard with doors on the front. */
function cabinet(w, d, h, doorWidth = 0.55) {
  const doors = Math.max(1, Math.round(w / doorWidth));
  const door = w / doors;
  return [
    box(0, 0, -0.01, w, h, d - 0.02),
    ...Array.from({ length: doors }, (_, i) => box(-w / 2 + door * (i + 0.5), 0.04, d / 2 - 0.01, door - 0.012, h - 0.06, 0.02)),
    ...Array.from({ length: doors }, (_, i) => box(-w / 2 + door * (i + 0.5) + (i % 2 ? -1 : 1) * (door / 2 - 0.06), h * 0.45, d / 2 + 0.005, 0.015, Math.min(0.16, h * 0.3), 0.01, 'metal')),
  ];
}

function bookshelf(w, d, h) {
  const shelves = Math.max(2, Math.round(h / 0.4));
  const step = h / shelves;
  return [
    box(0, 0, -d / 2 + 0.01, w, h, 0.02),
    box(-w / 2 + 0.015, 0, 0, 0.03, h, d),
    box(w / 2 - 0.015, 0, 0, 0.03, h, d),
    ...Array.from({ length: shelves + 1 }, (_, i) => box(0, Math.min(h - 0.03, i * step), 0, w - 0.06, 0.03, d)),
  ];
}

/** A kitchen base unit with a worktop. */
const counter = (w, d, h) => [
  ...cabinet(w, d - 0.03, h - 0.04).map((p) => ({ ...p, z: p.z - 0.015 })),
  box(0, h - 0.04, 0, w, 0.04, d, 'dark'),
];

const sink = (w, d, h) => [
  ...counter(w, d, h),
  box(0, h, 0.02, Math.min(0.55, w - 0.1), 0.005, d * 0.65, 'metal'),
  box(0, h, -d / 2 + 0.07, 0.04, 0.22, 0.04, 'metal'),
  box(0, h + 0.19, -d / 2 + 0.15, 0.03, 0.03, 0.18, 'metal'),
];

function stove(w, d, h) {
  const r = Math.min(w, d) * 0.15;
  return [
    box(0, 0, 0, w, h - 0.02, d, 'metal'),
    box(0, h - 0.02, 0, w, 0.02, d, 'dark'),
    box(0, h * 0.2, d / 2, w * 0.8, h * 0.45, 0.01, 'dark'),
    ...[[-1, -1], [1, -1], [1, 1], [-1, 1]].map(([x, z]) => cylinder(x * w * 0.23, h, z * d * 0.22, r, 0.008, 'metal')),
  ];
}

const fridge = (w, d, h) => [
  box(0, 0, -0.01, w, h, d - 0.02, 'white'),
  box(0, 0.03, d / 2 - 0.01, w - 0.01, h * 0.62, 0.02, 'white'),
  box(0, h * 0.67, d / 2 - 0.01, w - 0.01, h * 0.32, 0.02, 'white'),
  box(w / 2 - 0.08, h * 0.3, d / 2 + 0.01, 0.025, h * 0.3, 0.02, 'metal'),
  box(w / 2 - 0.08, h * 0.7, d / 2 + 0.01, 0.025, h * 0.18, 0.02, 'metal'),
];

const toilet = (w, d, h) => [
  box(0, h * 0.45, -d / 2 + 0.09, w, h * 0.55, 0.18, 'white'),
  box(0, 0, -0.04, w * 0.55, h * 0.45, d * 0.55, 'white'),
  cylinder(0, h * 0.42, d / 2 - w / 2, w / 2, 0.08, 'white'),
  cylinder(0, h * 0.5, d / 2 - w / 2, w * 0.36, 0.004, 'glass'),
];

const basin = (w, d, h) => [
  ...cabinet(w, d - 0.04, h - 0.14, 0.45).map((p) => ({ ...p, z: p.z - 0.02 })),
  box(0, h - 0.14, 0, w, 0.14, d, 'white'),
  box(0, h, 0.03, w * 0.7, 0.004, d * 0.6, 'glass'),
  box(0, h, -d / 2 + 0.06, 0.035, 0.14, 0.035, 'metal'),
];

function bathtub(w, d, h) {
  const rim = 0.08;
  return [
    box(0, 0, -d / 2 + rim / 2, w, h, rim, 'white'),
    box(0, 0, d / 2 - rim / 2, w, h, rim, 'white'),
    box(-w / 2 + rim / 2, 0, 0, rim, h, d - 2 * rim, 'white'),
    box(w / 2 - rim / 2, 0, 0, rim, h, d - 2 * rim, 'white'),
    box(0, 0, 0, w - 2 * rim, h * 0.55, d - 2 * rim, 'glass'),
    box(-w / 2 + rim + 0.06, h, 0, 0.04, 0.12, 0.04, 'metal'),
  ];
}

const shower = (w, d, h) => [
  box(0, 0, 0, w, 0.06, d, 'white'),
  cylinder(0, 0.06, 0, 0.04, 0.004, 'metal'),
  box(w / 2 - 0.006, 0.06, 0, 0.012, h - 0.06, d, 'glass'),
  box(-w / 2 + 0.05, 0.9, -d / 2 + 0.03, 0.03, h - 0.9, 0.03, 'metal'),
  cylinder(-w / 2 + 0.14, h - 0.05, -d / 2 + 0.12, 0.09, 0.02, 'metal'),
];

const washer = (w, d, h) => [
  box(0, 0, -0.01, w, h, d - 0.02, 'white'),
  box(0, h * 0.8, d / 2 - 0.01, w, h * 0.2, 0.02, 'metal'),
  box(0, h * 0.18, d / 2 - 0.01, w * 0.62, h * 0.52, 0.02, 'dark'),
];

const plant = (w, d, h) => {
  const r = Math.min(w, d) / 2;
  return [
    cylinder(0, 0, 0, r * 0.6, h * 0.28, 'wood'),
    cylinder(0, h * 0.28, 0, r * 0.08, h * 0.3, 'wood'),
    cylinder(0, h * 0.45, 0, r, h * 0.25, 'green'),
    cylinder(0, h * 0.7, 0, r * 0.75, h * 0.18, 'green'),
    cylinder(0, h * 0.88, 0, r * 0.45, h * 0.12, 'green'),
  ];
};

const rug = (w, d, h) => [box(0, 0.012, 0, w, h, d), box(0, 0.012 + h, 0, w - 0.3, 0.001, d - 0.3, 'linen')];

const piece = (id, label, category, size, color, parts) => ({ id, label, category, size, color, parts });

export const CATALOG = [
  piece('sofa', 'Sofa', 'living', [2.1, 0.9, 0.85], '#6f7f94', sofa),
  piece('armchair', 'Armchair', 'living', [0.85, 0.85, 0.85], '#6f7f94', sofa),
  piece('coffee-table', 'Coffee table', 'living', [1.1, 0.6, 0.42], '#8d6748', table),
  piece('tv-unit', 'TV and stand', 'living', [1.6, 0.4, 0.45], '#5d5048', (w, d, h) => [
    ...cabinet(w, d, h, 0.8),
    box(0, h, -d / 2 + 0.1, 0.3, 0.03, 0.18, 'dark'),
    box(0, h + 0.03, -d / 2 + 0.1, 0.05, 0.12, 0.04, 'dark'),
    box(0, h + 0.1, -d / 2 + 0.1, w * 0.75, w * 0.4, 0.04, 'dark'),
  ]),
  piece('bookshelf', 'Bookshelf', 'living', [0.9, 0.32, 1.9], '#8d6748', bookshelf),
  piece('double-bed', 'Double bed', 'bedroom', [1.7, 2.1, 0.95], '#7a9e9f', bed),
  piece('single-bed', 'Single bed', 'bedroom', [1, 2.1, 0.95], '#c98b6b', bed),
  piece('wardrobe', 'Wardrobe', 'bedroom', [1.6, 0.6, 2.1], '#d9cbb6', cabinet),
  piece('nightstand', 'Bedside table', 'bedroom', [0.45, 0.4, 0.5], '#8d6748', cabinet),
  piece('dining-table', 'Dining table', 'dining', [1.6, 0.9, 0.75], '#8d6748', table),
  piece('chair', 'Chair', 'dining', [0.45, 0.48, 0.9], '#8d6748', chair),
  piece('desk', 'Desk', 'dining', [1.3, 0.65, 0.75], '#c9a57b', table),
  piece('counter', 'Kitchen unit', 'kitchen', [1.2, 0.6, 0.9], '#dcd6cc', counter),
  piece('sink', 'Kitchen sink', 'kitchen', [0.8, 0.6, 0.9], '#dcd6cc', sink),
  piece('stove', 'Cooker', 'kitchen', [0.6, 0.6, 0.9], '#b8bec4', stove),
  piece('fridge', 'Fridge', 'kitchen', [0.7, 0.7, 1.8], '#f2f0ec', fridge),
  piece('toilet', 'Toilet', 'bathroom', [0.4, 0.68, 0.8], '#f2f0ec', toilet),
  piece('washbasin', 'Washbasin', 'bathroom', [0.7, 0.48, 0.85], '#d9cbb6', basin),
  piece('bathtub', 'Bathtub', 'bathroom', [1.7, 0.75, 0.56], '#f2f0ec', bathtub),
  piece('shower', 'Shower', 'bathroom', [0.9, 0.9, 2], '#f2f0ec', shower),
  piece('washer', 'Washing machine', 'other', [0.6, 0.6, 0.85], '#f2f0ec', washer),
  piece('plant', 'Plant', 'other', [0.5, 0.5, 1.1], '#5b8c5a', plant),
  piece('rug', 'Rug', 'other', [2, 1.4, 0.008], '#a4554f', rug),
];

const byId = new Map(CATALOG.map((c) => [c.id, c]));
export const catalogItem = (id) => byId.get(id) ?? null;

/** The boxes and cylinders of a placed piece, at its own size. */
export function partsOf(placed) {
  return byId.get(placed.item)?.parts(placed.width, placed.depth, placed.height) ?? [];
}

/** Flat things lie under the rest: they are not grabbed while placing, and nothing is pushed off them. */
export const isFlat = (placed) => placed.height < 0.1;

/** A point of the plan seen from a piece: [across its width, along its depth]. */
function toLocal(placed, [x, z]) {
  const a = (placed.rotation * Math.PI) / 180;
  const dx = x - placed.position[0];
  const dz = z - placed.position[1];
  return [dx * Math.cos(a) + dz * Math.sin(a), dz * Math.cos(a) - dx * Math.sin(a)];
}

export function covers(placed, point, margin = 0) {
  const [x, z] = toLocal(placed, point);
  return Math.abs(x) <= placed.width / 2 + margin && Math.abs(z) <= placed.depth / 2 + margin;
}

/** The topmost piece under a point: the highest, so what lies on a rug is picked before the rug. */
export function furnitureAt(list, point, { flat = true, margin = 0 } = {}) {
  return list.filter((f) => (flat || !isFlat(f)) && covers(f, point, margin)).sort((a, b) => b.height - a.height)[0] ?? null;
}

const round = (v) => Math.round(v * 1000) / 1000;
/** The wall's direction, the unit normal towards `point`, and how far the point is from the wall's middle line. */
function side(wall, point) {
  const length = distance(wall.a, wall.b);
  const along = [(wall.b[0] - wall.a[0]) / length, (wall.b[1] - wall.a[1]) / length];
  let normal = [-along[1], along[0]];
  let offset = (point[0] - wall.a[0]) * normal[0] + (point[1] - wall.a[1]) * normal[1];
  if (offset < 0) { normal = [-normal[0], -normal[1]]; offset = -offset; }
  return { along, normal, offset };
}

/**
 * Where a piece dropped near a wall goes: its back flat against the wall's face, turned to fit; in a corner it is also
 * slid against the second wall. Returns { position, rotation }, with `rotation` unchanged when no wall is near.
 */
export function snapToWall({ position, rotation = 0, width, depth }, walls, reach = 0.25) {
  const first = walls
    .map((wall) => ({ wall, ...projectOnSegment(position, wall.a, wall.b) }))
    .filter((h) => h.distance <= depth / 2 + h.wall.thickness / 2 + reach)
    .sort((a, b) => a.distance - b.distance)[0];
  if (!first) return { position: position.map(round), rotation };
  const { normal, offset } = side(first.wall, position);
  const gap = first.wall.thickness / 2 + depth / 2;
  let next = [position[0] + normal[0] * (gap - offset), position[1] + normal[1] * (gap - offset)];
  const turned = (Math.atan2(-normal[0], normal[1]) * 180) / Math.PI;
  // A second wall more or less square to the first: push the piece's side against it.
  for (const wall of walls) {
    if (wall === first.wall) continue;
    const second = side(wall, next);
    if (Math.abs(second.normal[0] * normal[0] + second.normal[1] * normal[1]) > 0.3) continue;
    const clear = wall.thickness / 2 + width / 2;
    const hit = projectOnSegment(next, wall.a, wall.b);
    if (hit.distance > clear + reach) continue;
    next = [next[0] + second.normal[0] * (clear - second.offset), next[1] + second.normal[1] * (clear - second.offset)];
    break;
  }
  return { position: next.map(round), rotation: round(((turned % 360) + 360) % 360) };
}
