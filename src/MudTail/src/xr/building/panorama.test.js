import { test } from 'node:test';
import assert from 'node:assert/strict';
import { ceilingHeight, floorPoint, missingSides, moveTo, project, quarterTurn, snapOutline, straighten, wallLine } from './panorama.js';
import { findFaces, polygonArea } from './geometry.js';
import * as b from './model.js';

const close = (a, e, eps = 0.02) => assert.ok(Math.abs(a - e) <= eps, `${a} != ${e}`);
/** A 4 × 3 m room with the camera 1.5 m up, not in the middle, and turned a little. */
const turn = 0.3;
const corners = [[-1, -1], [3, -1], [3, 2], [-1, 2]].map(([x, z]) => [x * Math.cos(turn) - z * Math.sin(turn), x * Math.sin(turn) + z * Math.cos(turn)]);
const clicks = corners.map((c) => project(c, 0, 1.5));
const extent = (points, axis) => Math.max(...points.map((p) => p[axis])) - Math.min(...points.map((p) => p[axis]));
const walls = (outline) => missingSides(outline, []).map((w, i) => ({ ...w, id: `w${i}`, thickness: 0.2 }));

test('clicks on the floor corners give the room back, and the ceiling its height', () => {
  const floor = clicks.map((c) => floorPoint(c, 1.5));
  floor.forEach((p, i) => { close(p[0], corners[i][0]); close(p[1], corners[i][1]); });
  assert.equal(floorPoint([0.5, 0.4], 1.5), null); // above the horizon
  assert.equal(floorPoint([0.5, 0.502], 1.5), null); // too close to it
  close(ceilingHeight(project(corners[1], 2.7, 1.5), floor, 1.5), 2.7);
  assert.equal(ceilingHeight([0.5, 0.8], floor, 1.5), null);
});

test('the outline is turned to the page and squared', () => {
  const rough = corners.map(([x, z], i) => [x + (i === 1 ? 0.06 : 0), z + (i === 2 ? -0.05 : 0)]);
  const flat = straighten(rough);
  close(extent(flat, 0), 4, 0.06);
  close(extent(flat, 1), 3, 0.06);
  flat.forEach((a, i) => { const c = flat[(i + 1) % 4]; assert.ok(Math.abs(a[0] - c[0]) < 1e-9 || Math.abs(a[1] - c[1]) < 1e-9, 'square'); });
  close(Math.abs(polygonArea(straighten(corners, false))), 12);
  // A wedge is not forced into a box.
  close(Math.abs(polygonArea(straighten([[0, 0], [4, 0], [2, 3]]))), 6);
});

test('walls go around the clicked room, whichever way round it was clicked', () => {
  const inside = [[0, 0], [4, 0], [4, 3], [0, 3]];
  for (const clicked of [inside, [...inside].reverse()]) {
    const [room] = findFaces(walls(wallLine(clicked, 0.2)));
    close(room.netArea, 12);
    close(room.area, 4.2 * 3.2);
  }
});

test('a second room put beside the first shares its wall', () => {
  let building = b.emptyBuilding();
  const level = building.levels[0].id;
  const add = (outline) => {
    const have = building.levels[0].walls;
    building = b.importWalls(building, level, { walls: missingSides(outline, have).map((s) => ({ ...s, thickness: 0.2 })), openings: [] });
  };
  add([[0, 0], [4, 0], [4, 3], [0, 3]]);
  // Dropped roughly to the right of it, a different depth.
  const second = snapOutline(moveTo([[0, 0], [3, 0], [3, 2], [0, 2]], [5.65, 1.08]), building.levels[0].walls);
  close(Math.min(...second.map((p) => p[0])), 4);
  close(Math.min(...second.map((p) => p[1])), 0);
  add(second);
  const rooms = findFaces(building.levels[0].walls);
  assert.deepEqual(rooms.map((r) => Math.round(r.area)).sort((x, y) => x - y), [6, 12]);
  assert.equal(building.levels[0].walls.length, 7);
});

test('turning a quarter keeps the middle', () => {
  assert.deepEqual(quarterTurn([[0, 0], [4, 0], [4, 2], [0, 2]]), [[3, -1], [3, 3], [1, 3], [1, -1]]);
});
