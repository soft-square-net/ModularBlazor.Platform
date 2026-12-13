import { test } from 'node:test';
import assert from 'node:assert/strict';
import { findFaces, placedOpenings, polygonArea, snapPoint, wallJoints, wallPieces } from './geometry.js';
import * as b from './model.js';
import { normalizeProject } from '../schema.js';
import { pruneAssets, withoutUnderlays } from '../model.js';

const close = (a, e, eps = 1e-6) => assert.ok(Math.abs(a - e) < eps, `${a} != ${e}`);
const wall = (id, a, c, thickness = 0.2) => ({ id, a, b: c, thickness });
const box = (x0, z0, x1, z1, p = 'w') => [wall(`${p}1`, [x0, z0], [x1, z0]), wall(`${p}2`, [x1, z0], [x1, z1]), wall(`${p}3`, [x1, z1], [x0, z1]), wall(`${p}4`, [x0, z1], [x0, z0])];

/** Four walls of a 6 × 4 flat, built through the model. */
function flat() {
  let building = b.emptyBuilding();
  const level = building.levels[0].id;
  for (const w of box(0, 0, 6, 4)) building = b.addWall(building, level, w.a, w.b, 0.2);
  return { building, level };
}

test('four walls make one room, with the area between the wall faces', () => {
  const [room, ...rest] = findFaces(box(0, 0, 6, 4));
  assert.equal(rest.length, 0);
  close(room.area, 24);
  close(room.netArea, 5.8 * 3.8);
  close(room.label[0], 3, 0.2);
  close(room.label[1], 2, 0.2);
});

test('a wall meeting others mid-way splits the room; a wall that only sticks in does not', () => {
  assert.deepEqual(findFaces([...box(0, 0, 6, 4), wall('m', [2, 0], [2, 4])]).map((f) => Math.round(f.area)).sort((x, y) => x - y), [8, 16]);
  assert.equal(findFaces([...box(0, 0, 6, 4), wall('s', [2, 0], [2, 2])]).length, 1);
  assert.equal(findFaces([wall('c', [0, 2], [6, 2]), wall('d', [3, 0], [3, 4])]).length, 0);
  assert.equal(findFaces([...box(0, 0, 6, 4), wall('x', [-1, 2], [7, 2])]).length, 2);
});

test('a free-standing group of walls is a hole in the room around it', () => {
  const faces = findFaces([...box(0, 0, 10, 10), ...box(4, 4, 6, 6, 'i')]).sort((x, y) => y.area - x.area);
  assert.equal(faces.length, 2);
  close(faces[0].area, 96);
  assert.equal(faces[0].holes.length, 1);
});

test('walls that share a corner are mitred', () => {
  const joints = wallJoints([wall('a', [0, 0], [4, 0]), wall('b', [4, 0], [4, 3])]);
  const corner = [joints.get('a').b.left, joints.get('a').b.right].map((p) => p.map((v) => Math.round(v * 100) / 100));
  assert.deepEqual(corner.sort(), [[3.9, 0.1], [4.1, -0.1]]);
  const pieces = wallPieces(wall('a', [0, 0], [4, 0]), joints.get('a'), [], 3);
  close(Math.abs(polygonArea(pieces[0].polygon)), 0.2 * 4); // the long side gains what the short side loses
});

test('doors and windows leave openings; ones that overlap are skipped', () => {
  const w = wall('a', [0, 0], [4, 0]);
  const openings = [
    { id: '1', wall: 'a', type: 'window', offset: 2, width: 1, height: 1.2, sill: 0.9 },
    { id: '2', wall: 'a', type: 'door', offset: 2.2, width: 0.9, height: 2.1, sill: 0 },
    { id: '3', wall: 'a', type: 'door', offset: 9, width: 0.9, height: 9, sill: 0 },
  ];
  const placed = placedOpenings(w, openings, 3);
  assert.deepEqual(placed.map((o) => o.id), ['1', '3']);
  close(placed[1].to, 4);
  close(placed[1].height, 3);
  const pieces = wallPieces(w, wallJoints([w]).get('a'), [openings[0]], 3);
  assert.deepEqual(pieces.map((p) => [p.y0, Math.round(p.y1 * 10) / 10]), [[0, 3], [0, 0.9], [2.1, 3], [0, 3]]);
});

test('drawing snaps to corners, wall lines, straight directions and the grid', () => {
  const walls = [wall('a', [0, 0], [4, 0])];
  assert.deepEqual(snapPoint([3.9, 0.1], walls), { point: [4, 0], kind: 'end' });
  assert.equal(snapPoint([2, 0.1], walls).kind, 'wall');
  assert.deepEqual(snapPoint([3.02, 2.98], [], { from: [0, 3] }), { point: [3, 3], kind: 'angle' });
  assert.deepEqual(snapPoint([1.234, 2.001], []), { point: [1.25, 2], kind: 'free' });
  const onto = snapPoint([2.01, 0.12], walls, { from: [2, 3] });
  assert.deepEqual(onto.point, [2, 0]);
});

test('a room keeps its name and apartment when its walls move or it is divided', () => {
  let { building, level } = flat();
  const ap = b.addApartment(building, 'Flat 1');
  building = b.setRoom(ap.building, level, [3, 2], { name: 'Living', apartment: ap.id });
  building = b.moveCorner(building, level, [6, 0], [3, 0]);
  building = b.moveCorner(building, level, [6, 4], [3, 4]);
  let rooms = b.roomsOf(building.levels[0]);
  assert.equal(rooms.length, 1);
  assert.equal(rooms[0].name, 'Living');
  building = b.addWall(building, level, [1.5, 0], [1.5, 4]);
  rooms = b.roomsOf(building.levels[0]);
  assert.equal(rooms.length, 2);
  assert.equal(rooms.filter((r) => r.name === 'Living').length, 1);
  const total = b.apartmentTotals(building).get(ap.id);
  assert.equal(total.rooms, 1);
  assert.ok(total.area > 4);
});

test('openings go on the nearest wall and leave with it; lengths can be typed', () => {
  let { building, level } = flat();
  const added = b.addOpening(building, level, 'door', [3, 0.1]);
  assert.ok(added.id);
  assert.equal(b.addOpening(building, level, 'door', [3, 2]).id, null);
  const top = added.building.levels[0].openings[0].wall;
  building = b.setWallLength(added.building, level, top, 8);
  close(b.roomsOf(building.levels[0])[0].points.reduce((m, p) => Math.max(m, p[0]), 0), 8);
  building = b.removeWall(building, level, top);
  assert.equal(building.levels[0].openings.length, 0);
});

test('a copied floor has its own ids, sits above, and floors can be removed but not the last', () => {
  let { building, level } = flat();
  const copy = b.addLevel(building, 'Level 2', level);
  building = copy.building;
  assert.equal(building.levels[1].walls.length, 4);
  assert.notEqual(building.levels[1].walls[0].id, building.levels[0].walls[0].id);
  close(b.elevations(building).get(copy.id), 3);
  assert.ok(b.overview(building).position[1] > 6);
  building = b.removeLevel(building, copy.id);
  assert.equal(b.removeLevel(building, level).levels.length, 1);
});

test('a scene keeps a safe copy of its building; the traced drawing is not published', () => {
  const project = normalizeProject({
    assets: [{ id: 'plan', kind: 'image', src: 'data:image/jpeg;base64,AA==' }],
    scenes: [{ building: { levels: [{ walls: [{ a: [0, 0], b: [4, 0] }, { a: [0, 0], b: ['x', 0] }], openings: [{ wall: 'nope' }], underlay: { src: 'asset:plan', width: 12 } }] } }],
  });
  const [scene] = project.scenes;
  assert.equal(scene.building.levels[0].walls.length, 1);
  assert.equal(scene.building.levels[0].openings.length, 0);
  assert.equal(pruneAssets(project).assets.length, 1);
  assert.equal(pruneAssets(withoutUnderlays(project)).assets.length, 0);
  assert.equal(normalizeProject({}).scenes[0].building, undefined);
});
