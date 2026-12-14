import { test } from 'node:test';
import assert from 'node:assert/strict';
import { faces, picturePieces, pictureLines, unwrapWall } from './photo-wall.js';
import { parseRoomPlan } from './roomplan.js';
import { project, wallLine } from './panorama.js';
import * as b from './model.js';
import { addAsset, pruneAssets } from '../model.js';
import { emptyProject } from '../schema.js';
import { buildBuilding } from '../engine/building.js';
import { startPlace } from '../engine/ar-place.js';

const close = (a, e, eps = 0.02) => assert.ok(Math.abs(a - e) <= eps, `${a} != ${e}`);
const room = [[-1, -1], [3, -1], [3, 2], [-1, 2]];

test('a wall is cut out of the photo the right way round', () => {
  // A photo that is red where the camera looks at the left half of the far wall and blue elsewhere.
  const image = { width: 720, height: 360, data: new Uint8ClampedArray(720 * 360 * 4) };
  const middle = project([1, -1], 1.3, 1.5)[0];
  const left = project([-1, -1], 1.3, 1.5)[0];
  for (let y = 0; y < 360; y++) for (let x = 0; x < 720; x++) {
    const red = (x + 0.5) / 720 > left - 0.01 && (x + 0.5) / 720 < middle;
    image.data.set(red ? [255, 0, 0, 255] : [0, 0, 255, 255], (y * 720 + x) * 4);
  }
  const [a, c] = faces(room)[0];
  assert.deepEqual([a, c], [[-1, -1], [3, -1]]);
  assert.deepEqual(faces([...room].reverse())[2], [[-1, -1], [3, -1]]); // clicked the other way round
  const cut = unwrapWall(image, a, c, 2.7, 1.5, { perMetre: 50 });
  assert.equal(cut.width, 200);
  assert.equal(cut.height, 135);
  const colour = (x, y) => cut.data[(y * cut.width + x) * 4];
  assert.equal(colour(20, 60), 255);
  assert.equal(colour(180, 60), 0);
});

test('pictures hang inside the walls, open at doors and windows, and go with their wall', () => {
  const inside = [[0, 0], [4, 0], [4, 3], [0, 3]];
  const outline = wallLine(inside, 0.2);
  const [north] = pictureLines(outline, 0.2);
  close(north.a[0], 0, 0.001);
  close(north.a[1], 0.004, 0.001);
  close(north.b[0], 4, 0.001);
  let building = b.emptyBuilding();
  const id = building.levels[0].id;
  building = b.importWalls(building, id, { walls: outline.map((a, i) => ({ a, b: outline[(i + 1) % 4], thickness: 0.2 })), openings: [] });
  building = b.addOpenings(building, id, [{ type: 'window', at: [2, -0.1], width: 1.2, height: 1.2, sill: 0.9 }]);
  building = b.addPhotos(building, id, [{ ...north, height: 2.7, src: 'asset:x' }]);
  const pieces = picturePieces(building.levels[0].photos[0], building.levels[0]);
  const area = pieces.reduce((sum, p) => sum + (p.to - p.from) * (p.y1 - p.y0), 0);
  close(area, 4 * 2.7 - 1.2 * 1.2, 0.01);
  const group = buildBuilding(building);
  assert.ok(group.children.length);
  const gone = b.removeWall(building, id, building.levels[0].walls[0].id);
  assert.equal(picturePieces(gone.levels[0].photos[0], gone.levels[0]).length, 0);
  assert.equal(b.removePhotos(building, id).levels[0].photos, undefined);
  assert.equal(b.addLevel(building, 'Two', id).building.levels[1].photos, undefined);
});

test('wall pictures are kept when unused files are dropped', () => {
  let file = emptyProject();
  const added = addAsset(file, { kind: 'image', name: 'w.jpg', src: 'data:image/jpeg;base64,AA==' });
  file = added.project;
  file.scenes[0].building = b.addPhotos(b.emptyBuilding(), 'none', [{ a: [0, 0], b: [1, 0], height: 2.5, src: added.ref }]);
  assert.equal(pruneAssets(file).assets.length, 1);
});

/** A RoomPlan surface: its middle, the direction of its width and its size. */
function surface([x, y, z], turn, width, height, category) {
  const [c, s] = [Math.cos(turn), Math.sin(turn)];
  return { category: { [category]: {} }, dimensions: [width, height, 0], transform: [c, 0, s, 0, 0, 1, 0, 0, -s, 0, c, 0, x, y, z, 1] };
}

test('a RoomPlan scan becomes walls, openings and furniture', () => {
  const turn = 0.4;
  const at = (x, y, z) => [x * Math.cos(turn) - z * Math.sin(turn), y - 1, x * Math.sin(turn) + z * Math.cos(turn)];
  const scan = {
    walls: [surface(at(2, 1.3, 0), turn, 4, 2.6, 'wall'), surface(at(2, 1.3, 3), turn, 4, 2.6, 'wall'),
      surface(at(4, 1.3, 1.5), turn + Math.PI / 2, 3, 2.6, 'wall'), surface(at(0, 1.3, 1.5), turn + Math.PI / 2, 3, 2.6, 'wall')],
    doors: [surface(at(1, 1.05, 3), turn, 0.9, 2.1, 'door')],
    windows: [surface(at(2, 1.5, 0), turn, 1.2, 1.2, 'window')],
    objects: [surface(at(2, 0.4, 1.5), turn, 2, 0.8, 'sofa'), surface(at(1, 1, 1), turn, 0.5, 2, 'stairs')],
  };
  scan.objects[0].dimensions = [2, 0.8, 0.9];
  const found = parseRoomPlan(scan, 0.15);
  assert.equal(found.walls.length, 4);
  close(found.height, 2.6);
  assert.equal(found.skipped, 1);
  assert.equal(found.furniture[0].item, 'sofa');
  assert.equal(found.openings.length, 2);
  close(found.openings.find((o) => o.type === 'window').sill, 0.9);

  let building = b.emptyBuilding();
  const id = building.levels[0].id;
  building = b.importWalls(building, id, { walls: found.walls.map((w) => ({ ...w, thickness: 0.15 })), openings: [] });
  building = b.addOpenings(building, id, found.openings, 0.2);
  assert.equal(building.levels[0].openings.length, 2);
  const [only] = b.roomsOf(building.levels[0]);
  close(only.netArea, 12, 0.05);
  assert.equal(parseRoomPlan({ walls: [] }), null);
  assert.equal(parseRoomPlan({ anything: 1 }), null);
});

test('a piece is put on the floor in AR and turned', async () => {
  const session = Object.assign(new EventTarget(), { requestReferenceSpace: async () => 'viewer', requestHitTestSource: async () => ({ cancel() {} }), async end() { this.dispatchEvent(new Event('end')); } });
  const renderer = { render() {}, dispose() {}, setAnimationLoop(fn) { this.loop = fn; }, xr: { setSession: async () => {}, getReferenceSpace: () => 'floor' } };
  let ended = false;
  const states = [];
  const control = await startPlace({ session, piece: { item: 'sofa', width: 2.1, depth: 0.9, height: 0.85 }, createRenderer: () => renderer, onState: (s) => states.push(s), onEnd: () => { ended = true; } });
  session.dispatchEvent(new Event('select')); // nothing aimed at yet
  assert.equal(control.model.visible, false);
  renderer.loop(0, {
    getHitTestResults: () => [{ getPose: () => ({ transform: { matrix: [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 1, 0, -2, 1] } }) }],
    getViewerPose: () => ({ transform: { matrix: [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 1, 1.4, 0, 1] } }),
  });
  session.dispatchEvent(new Event('select'));
  assert.deepEqual([control.model.visible, ...control.model.position.toArray()], [true, 1, 0, -2]);
  close(control.model.rotation.y, 0);
  control.turn();
  close(control.model.rotation.y, Math.PI / 4);
  assert.equal(states.at(-1).placed, true);
  await control.done();
  assert.equal(ended, true);
});
