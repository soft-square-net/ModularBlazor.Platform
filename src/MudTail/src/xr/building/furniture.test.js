import { test } from 'node:test';
import assert from 'node:assert/strict';
import { CATALOG, CATEGORIES, MATERIALS, covers, furnitureAt, partsOf, snapToWall } from './furniture.js';
import * as b from './model.js';
import { XR_AR as ar } from '../messages.ar.js';

const close = (a, e, eps = 1e-3) => assert.ok(Math.abs(a - e) < eps, `${a} != ${e}`);
const wall = (a, c, thickness = 0.2) => ({ a, b: c, thickness });
const piece = (item, position, extra = {}) => {
  const [width, depth, height] = CATALOG.find((c) => c.id === item).size;
  return { item, position, rotation: 0, width, depth, height, ...extra };
};

test('every piece stays within its own size and uses known materials', () => {
  for (const item of CATALOG) {
    const [w, d, h] = item.size;
    const parts = partsOf(piece(item.id, [0, 0]));
    assert.ok(parts.length, item.id);
    assert.ok(CATEGORIES.some(([c]) => c === item.category), item.id);
    for (const p of parts) {
      assert.ok(p.material === 'main' || MATERIALS[p.material], `${item.id}: ${p.material}`);
      assert.ok(p.w > 0 && p.h > 0 && p.d > 0, `${item.id} has an empty part`);
      // Handles, taps and the screen on a stand may stand a little proud.
      assert.ok(Math.abs(p.x) + p.w / 2 <= w / 2 + 0.03, `${item.id} too wide`);
      assert.ok(Math.abs(p.z) + p.d / 2 <= d / 2 + 0.03, `${item.id} too deep`);
      assert.ok(p.y >= 0 && p.y + p.h <= h + 0.75, `${item.id} too tall`);
    }
  }
});

test('the catalogue has Arabic names', () => {
  for (const c of CATALOG) assert.ok(ar[`xr.furniture.${c.id}`], c.id);
  for (const [c] of CATEGORIES) assert.ok(ar[`xr.furniture.category.${c}`], c);
});

test('a piece dropped near a wall turns its back to it and sits flush', () => {
  const sofa = { width: 2, depth: 0.9, rotation: 45 };
  const walls = [wall([0, 0], [6, 0]), wall([6, 0], [6, 4]), wall([6, 4], [0, 4]), wall([0, 4], [0, 0])];
  const cases = [[[3, 0.6], [3, 0.55], 0], [[5.4, 2], [5.45, 2], 90], [[3, 3.4], [3, 3.45], 180], [[0.6, 2], [0.55, 2], 270]];
  for (const [at, expected, rotation] of cases) {
    const next = snapToWall({ ...sofa, position: at }, walls);
    close(next.position[0], expected[0]);
    close(next.position[1], expected[1]);
    close(next.rotation, rotation);
  }
  assert.deepEqual(snapToWall({ ...sofa, position: [3, 2] }, walls), { position: [3, 2], rotation: 45 });
});

test('in a corner the side is pushed against the second wall', () => {
  const walls = [wall([0, 0], [6, 0]), wall([0, 4], [0, 0])];
  const next = snapToWall({ position: [0.9, 0.6], width: 2, depth: 0.9 }, walls);
  close(next.position[0], 1.1);
  close(next.position[1], 0.55);
});

test('picking follows the rotation and takes what stands on a rug', () => {
  const sofa = piece('sofa', [2, 2], { rotation: 90, id: 's' });
  assert.ok(covers(sofa, [2, 2.9]));
  assert.ok(!covers(sofa, [2.9, 2]));
  const rug = piece('rug', [2, 2], { id: 'r' });
  assert.equal(furnitureAt([sofa, rug], [2, 2]).id, 's');
  assert.equal(furnitureAt([rug], [2, 2]).id, 'r');
  assert.equal(furnitureAt([rug], [2, 2], { flat: false }), null);
});

test('furniture is added, changed, copied with its floor and removed', () => {
  let building = b.emptyBuilding();
  const level = building.levels[0].id;
  assert.equal(b.addFurniture(building, level, { item: 'throne', position: [0, 0] }).id, null);
  const added = b.addFurniture(building, level, { item: 'sofa', position: [1, 1] });
  assert.equal(building.levels[0].furniture, undefined);
  building = b.updateFurniture(added.building, level, added.id, { rotation: 450, width: 3, color: 'red' });
  const [sofa] = building.levels[0].furniture;
  assert.deepEqual([sofa.rotation, sofa.width, sofa.depth, sofa.color], [90, 3, 0.9, undefined]);
  const copy = b.addLevel(building, 'Up', level);
  const [other] = copy.building.levels[1].furniture;
  assert.notEqual(other.id, sofa.id);
  assert.deepEqual(other.position, [1, 1]);
  assert.equal(b.removeFurniture(building, level, added.id).levels[0].furniture, undefined);
});
