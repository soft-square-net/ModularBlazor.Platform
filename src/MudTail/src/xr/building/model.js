// MudTail XR: the building of a scene (levels, walls, doors and windows, rooms, apartments) as plain data. Every edit
// returns a new building and leaves the one passed in alone, so the Designer's undo history can keep it.
// Lengths are metres; plan points are [x, z].

import { catalogItem } from './furniture.js';
import { JOIN, distance, findFaces, inFace, projectOnSegment, samePoint } from './geometry.js';

export const OPENING_DEFAULTS = {
  door: { width: 0.9, height: 2.1, sill: 0 },
  window: { width: 1.2, height: 1.2, sill: 0.9 },
};
export const WALL_THICKNESS = 0.15;
export const LEVEL_HEIGHT = 2.8;
/** The slab between one level's ceiling and the next level's floor. */
export const SLAB = 0.2;
export const APARTMENT_COLORS = ['#5c9ded', '#66bb6a', '#ffa726', '#ab47bc', '#ef5350', '#26c6da', '#d4a017', '#8d6e63'];

const ID = /^[\w.-]{1,64}$/;
const num = (v, fallback, min, max) => (v !== '' && v !== null && Number.isFinite(Number(v)) ? Math.min(max, Math.max(min, Number(v))) : fallback);
const str = (v, fallback = '') => (typeof v === 'string' ? v.slice(0, 200) : fallback);
const list = (v) => (Array.isArray(v) ? v.filter((x) => x && typeof x === 'object') : []);
const point = (v) => (Array.isArray(v) && v.length === 2 && v.every((x) => Number.isFinite(Number(x))) ? v.map((x) => Math.round(Math.min(1e4, Math.max(-1e4, Number(x))) * 1000) / 1000) : null);

export function newId(prefix) {
  const bytes = new Uint8Array(6);
  globalThis.crypto.getRandomValues(bytes);
  return `${prefix}-${Array.from(bytes, (b) => b.toString(16).padStart(2, '0')).join('')}`;
}

function idFor(input, prefix, seen) {
  let id = ID.test(input ?? '') ? input : newId(prefix);
  if (seen.has(id)) id = newId(prefix);
  seen.add(id);
  return id;
}

function normalizeUnderlay(u) {
  if (!u || typeof u.src !== 'string' || !u.src) return null;
  return {
    src: u.src, position: point(u.position) ?? [0, 0],
    width: num(u.width, 20, 0.1, 1e4), aspect: num(u.aspect, 0.7, 0.01, 100),
    opacity: num(u.opacity, 0.5, 0.05, 1), visible: u.visible !== false,
  };
}

function normalizeLevel(input, index, seen, apartments) {
  const walls = list(input.walls).map((w) => ({ a: point(w.a), b: point(w.b), id: w.id, thickness: num(w.thickness, WALL_THICKNESS, 0.04, 1.5) }))
    .filter((w) => w.a && w.b && distance(w.a, w.b) > JOIN)
    .map((w) => ({ id: idFor(w.id, 'w', seen), a: w.a, b: w.b, thickness: w.thickness }));
  const wallIds = new Set(walls.map((w) => w.id));
  const openings = list(input.openings).filter((o) => wallIds.has(o.wall)).map((o) => {
    const type = o.type === 'window' ? 'window' : 'door';
    const d = OPENING_DEFAULTS[type];
    return {
      id: idFor(o.id, 'o', seen), wall: o.wall, type, offset: num(o.offset, 0, 0, 1e4),
      width: num(o.width, d.width, 0.2, 20), height: num(o.height, d.height, 0.2, 10), sill: type === 'door' ? 0 : num(o.sill, d.sill, 0, 5),
    };
  });
  const rooms = list(input.rooms).filter((r) => point(r.anchor)).map((r) => ({
    id: idFor(r.id, 'r', seen), name: str(r.name), apartment: apartments.has(r.apartment) ? r.apartment : null, anchor: point(r.anchor),
  })).filter((r) => r.name || r.apartment);
  const furniture = list(input.furniture).slice(0, 2000).filter((f) => catalogItem(f.item) && point(f.position)).map((f) => {
    const [width, depth, height] = catalogItem(f.item).size;
    return {
      id: idFor(f.id, 'f', seen), item: f.item, position: point(f.position), rotation: ((num(f.rotation, 0, -3600, 3600) % 360) + 360) % 360,
      width: num(f.width, width, 0.1, 20), depth: num(f.depth, depth, 0.1, 20), height: num(f.height, height, 0.005, 10),
      ...(/^#[0-9a-f]{6}$/i.test(f.color ?? '') ? { color: f.color } : {}),
    };
  });
  const underlay = normalizeUnderlay(input.underlay);
  // Pictures of walls, hung on their inside faces.
  const photos = list(input.photos).slice(0, 200).filter((p) => point(p.a) && point(p.b) && typeof p.src === 'string' && p.src)
    .map((p) => ({ id: idFor(p.id, 'ph', seen), a: point(p.a), b: point(p.b), height: num(p.height, LEVEL_HEIGHT, 0.5, 20), src: p.src }));
  return {
    id: idFor(input.id, 'l', seen), name: str(input.name) || `Level ${index + 1}`,
    height: num(input.height, LEVEL_HEIGHT, 1.5, 20), walls, openings, rooms, ...(furniture.length ? { furniture } : {}), ...(underlay ? { underlay } : {}), ...(photos.length ? { photos } : {}),
  };
}

/** A complete, safe copy of a building, or null when there is none. */
export function normalizeBuilding(input) {
  if (!input || typeof input !== 'object') return null;
  const seen = new Set();
  const apartments = list(input.apartments).map((a, i) => ({
    id: idFor(a.id, 'ap', seen), name: str(a.name) || `Apartment ${i + 1}`,
    color: /^#[0-9a-f]{6}$/i.test(a.color ?? '') ? a.color : APARTMENT_COLORS[i % APARTMENT_COLORS.length],
  }));
  const ids = new Set(apartments.map((a) => a.id));
  const levels = list(input.levels).slice(0, 200).map((l, i) => normalizeLevel(l, i, seen, ids));
  if (!levels.length) levels.push(normalizeLevel({}, 0, seen, ids));
  return { levels, apartments };
}

export const emptyBuilding = () => normalizeBuilding({});

export const levelOf = (building, levelId) => building.levels.find((l) => l.id === levelId) ?? building.levels[0];

/** How high each level's floor is: Map levelId → metres. */
export function elevations(building) {
  let y = 0;
  return new Map(building.levels.map((l) => { const at = y; y += l.height + SLAB; return [l.id, at]; }));
}

/** The rooms of a level: each closed space with the name and apartment recorded for it, if any. */
export function roomsOf(level) {
  const taken = new Set();
  return findFaces(level.walls).map((face) => {
    const record = level.rooms.find((r) => !taken.has(r.id) && inFace(r.anchor, face));
    if (record) taken.add(record.id);
    return { ...face, id: record?.id ?? null, name: record?.name ?? '', apartment: record?.apartment ?? null };
  });
}

/** Net floor area of each apartment over all levels: Map apartmentId → { area, rooms }. */
export function apartmentTotals(building) {
  const totals = new Map(building.apartments.map((a) => [a.id, { area: 0, rooms: 0 }]));
  for (const level of building.levels) for (const room of roomsOf(level)) {
    const total = totals.get(room.apartment);
    if (total) { total.area += room.netArea; total.rooms += 1; }
  }
  return totals;
}

function edit(building, change) {
  const next = structuredClone(building);
  change(next);
  return normalizeBuilding(next);
}

const editLevel = (building, levelId, change) => edit(building, (b) => change(levelOf(b, levelId), b));

/** Keeps each named room's anchor inside the room it named before the walls changed. */
function reanchor(level, before) {
  const faces = findFaces(level.walls);
  for (const record of level.rooms) {
    const old = before.find((r) => r.id === record.id);
    if (!old || faces.some((f) => inFace(record.anchor, f))) continue;
    // The anchor fell outside: take the new room that holds the middle of the old one, or shares most of its corners.
    const shared = (f) => f.points.filter((p) => old.points.some((q) => samePoint(p, q))).length;
    const next = faces.find((f) => inFace(old.label, f)) ?? [...faces].sort((a, b) => shared(b) - shared(a)).find((f) => shared(f) > 0);
    if (next) record.anchor = next.label;
  }
}

const changeWalls = (building, levelId, change) => editLevel(building, levelId, (level) => {
  const before = roomsOf(level);
  change(level);
  reanchor(level, before);
});

export function addWall(building, levelId, a, b, thickness = WALL_THICKNESS) {
  if (distance(a, b) <= JOIN) return building;
  return changeWalls(building, levelId, (level) => level.walls.push({ id: newId('w'), a, b, thickness }));
}

export function updateWall(building, levelId, wallId, patch) {
  return changeWalls(building, levelId, (level) => Object.assign(level.walls.find((w) => w.id === wallId) ?? {}, patch));
}

export function removeWall(building, levelId, wallId) {
  return changeWalls(building, levelId, (level) => {
    level.walls = level.walls.filter((w) => w.id !== wallId);
    level.openings = level.openings.filter((o) => o.wall !== wallId);
  });
}

/** Moves a corner: every wall end at `from` goes to `to`. Returns the same building when a wall would vanish. */
export function moveCorner(building, levelId, from, to) {
  const walls = levelOf(building, levelId).walls;
  if (walls.some((w) => (samePoint(w.a, from) && samePoint(w.b, to)) || (samePoint(w.b, from) && samePoint(w.a, to)))) return building;
  return changeWalls(building, levelId, (level) => {
    for (const w of level.walls) {
      if (samePoint(w.a, from)) w.a = [...to];
      if (samePoint(w.b, from)) w.b = [...to];
    }
  });
}

/** Makes a wall the given length by moving its second corner (and the walls joined there) along it. */
export function setWallLength(building, levelId, wallId, length) {
  const wall = levelOf(building, levelId).walls.find((w) => w.id === wallId);
  if (!wall || !(length > JOIN)) return building;
  const now = distance(wall.a, wall.b);
  return moveCorner(building, levelId, wall.b, [wall.a[0] + ((wall.b[0] - wall.a[0]) / now) * length, wall.a[1] + ((wall.b[1] - wall.a[1]) / now) * length]);
}

/** A door or window on the wall nearest to `at` (within reach). Returns { building, id } (id null when none). */
export function addOpening(building, levelId, type, at, reach = 0.4) {
  const level = levelOf(building, levelId);
  const hit = level.walls.map((w) => ({ w, ...projectOnSegment(at, w.a, w.b) })).filter((h) => h.distance <= reach).sort((a, b) => a.distance - b.distance)[0];
  if (!hit) return { building, id: null };
  const length = distance(hit.w.a, hit.w.b);
  const id = newId('o');
  const width = Math.min(OPENING_DEFAULTS[type].width, length);
  const offset = Math.min(length - width / 2, Math.max(width / 2, hit.t * length));
  return { building: editLevel(building, levelId, (l) => l.openings.push({ id, wall: hit.w.id, type, ...OPENING_DEFAULTS[type], width, offset })), id };
}

/** Adds walls with their doors and windows in one step: { walls: [{ a, b, thickness }], openings: [{ wall (index), … }] }. */
export function importWalls(building, levelId, { walls, openings }) {
  return changeWalls(building, levelId, (level) => {
    const ids = walls.map(() => newId('w'));
    walls.forEach((w, i) => level.walls.push({ ...w, id: ids[i] }));
    for (const o of openings) level.openings.push({ ...OPENING_DEFAULTS[o.type], ...o, id: newId('o'), wall: ids[o.wall] });
  });
}

/** Adds doors and windows at plan points, on the walls there: [{ type, at, width, height, sill }]. One already there stays. */
export function addOpenings(building, levelId, openings, reach = 0.1) {
  return openings.reduce((next, { at, ...o }) => {
    const level = levelOf(next, levelId);
    const hit = level.walls.map((w) => ({ w, ...projectOnSegment(at, w.a, w.b) })).filter((h) => h.distance <= reach).sort((a, b) => a.distance - b.distance)[0];
    if (!hit) return next;
    const length = distance(hit.w.a, hit.w.b);
    const width = Math.min(o.width, length);
    const offset = Math.min(length - width / 2, Math.max(width / 2, hit.t * length));
    if (level.openings.some((other) => other.wall === hit.w.id && Math.abs(other.offset - offset) < (other.width + width) / 2)) return next;
    return editLevel(next, levelId, (l) => l.openings.push({ ...o, id: newId('o'), wall: hit.w.id, offset: Math.round(offset * 1000) / 1000, width }));
  }, building);
}

export function addPhotos(building, levelId, photos) {
  return photos.length ? editLevel(building, levelId, (level) => (level.photos ??= []).push(...photos.map((p) => ({ ...p, id: newId('ph') })))) : building;
}

export function removePhotos(building, levelId) {
  return editLevel(building, levelId, (level) => { delete level.photos; });
}

export function updateOpening(building, levelId, openingId, patch) {
  return editLevel(building, levelId, (level) => Object.assign(level.openings.find((o) => o.id === openingId) ?? {}, patch));
}

export function removeOpening(building, levelId, openingId) {
  return editLevel(building, levelId, (level) => { level.openings = level.openings.filter((o) => o.id !== openingId); });
}

/** Names the room that holds `at`, or puts it in an apartment. patch: { name?, apartment? }. */
export function setRoom(building, levelId, at, patch) {
  const room = roomsOf(levelOf(building, levelId)).find((r) => inFace(at, r));
  if (!room) return building;
  return editLevel(building, levelId, (level) => {
    const record = level.rooms.find((r) => r.id === room.id);
    if (record) Object.assign(record, patch);
    else level.rooms.push({ id: newId('r'), name: '', apartment: null, anchor: room.label, ...patch });
  });
}

export function addApartment(building, name) {
  const id = newId('ap');
  return { building: edit(building, (b) => b.apartments.push({ id, name, color: APARTMENT_COLORS[b.apartments.length % APARTMENT_COLORS.length] })), id };
}

export function updateApartment(building, apartmentId, patch) {
  return edit(building, (b) => Object.assign(b.apartments.find((a) => a.id === apartmentId) ?? {}, patch));
}

export function removeApartment(building, apartmentId) {
  return edit(building, (b) => { b.apartments = b.apartments.filter((a) => a.id !== apartmentId); });
}

export function updateLevel(building, levelId, patch) {
  return editLevel(building, levelId, (level) => Object.assign(level, patch));
}

/** A piece of furniture from the catalogue. Returns { building, id } (id null for an unknown piece). */
export function addFurniture(building, levelId, piece) {
  if (!catalogItem(piece.item)) return { building, id: null };
  const id = newId('f');
  return { building: editLevel(building, levelId, (level) => (level.furniture ??= []).push({ ...piece, id })), id };
}

export function updateFurniture(building, levelId, furnitureId, patch) {
  return editLevel(building, levelId, (level) => Object.assign(level.furniture?.find((f) => f.id === furnitureId) ?? {}, patch));
}

export function removeFurniture(building, levelId, furnitureId) {
  return editLevel(building, levelId, (level) => { level.furniture = level.furniture?.filter((f) => f.id !== furnitureId); });
}

/** A new level on top: empty, or a copy of another's walls, openings, room names and furniture. */
export function addLevel(building, name, copyOf = null) {
  const id = newId('l');
  return {
    id,
    building: edit(building, (b) => {
      const source = copyOf && b.levels.find((l) => l.id === copyOf);
      const copy = source ? structuredClone(source) : { walls: [], openings: [], rooms: [] };
      const ids = new Map((copy.walls ?? []).map((w) => [w.id, newId('w')]));
      b.levels.push({
        ...copy, id, name, underlay: undefined, photos: undefined,
        walls: copy.walls.map((w) => ({ ...w, id: ids.get(w.id) })),
        openings: copy.openings.map((o) => ({ ...o, id: newId('o'), wall: ids.get(o.wall) })),
        rooms: copy.rooms.map((r) => ({ ...r, id: newId('r') })),
        furniture: copy.furniture?.map((f) => ({ ...f, id: newId('f') })),
      });
    }),
  };
}

export function removeLevel(building, levelId) {
  if (building.levels.length < 2) return building;
  return edit(building, (b) => { b.levels = b.levels.filter((l) => l.id !== levelId); });
}

/** The plan's extent over all levels: { min: [x, z], max: [x, z], height }, or null when nothing is drawn. */
export function buildingBounds(building) {
  const points = building.levels.flatMap((l) => l.walls.flatMap((w) => [w.a, w.b]));
  if (!points.length) return null;
  const xs = points.map((p) => p[0]);
  const zs = points.map((p) => p[1]);
  return {
    min: [Math.min(...xs), Math.min(...zs)], max: [Math.max(...xs), Math.max(...zs)],
    height: building.levels.reduce((sum, l) => sum + l.height + SLAB, 0),
  };
}

/** A view from outside and above that shows the whole building: { position, target }. */
export function overview(building) {
  const box = buildingBounds(building);
  if (!box) return null;
  const centre = [(box.min[0] + box.max[0]) / 2, (box.min[1] + box.max[1]) / 2];
  const size = Math.max(box.max[0] - box.min[0], box.max[1] - box.min[1], box.height, 4);
  const round = (v) => v.map((n) => Math.round(n * 100) / 100);
  return { position: round([centre[0], size * 1.15, centre[1] + size * 0.95]), target: round([centre[0], 0, centre[1]]) };
}
