import { test } from 'node:test';
import assert from 'node:assert/strict';
import { decodeDxf, parseDxf } from './dxf.js';
import { drawingImage, layersOf, toPlan, unitOf, wallsFrom } from './cad.js';
import { findFaces } from './geometry.js';
import * as b from './model.js';

const close = (a, e, eps = 0.02) => assert.ok(Math.abs(a - e) <= eps, `${a} != ${e}`);
const dxf = (...pairs) => pairs.join('\n');
const section = (name, ...body) => dxf(0, 'SECTION', 2, name, ...body, 0, 'ENDSEC');
const line = (layer, x1, y1, x2, y2) => dxf(0, 'LINE', 8, layer, 10, x1, 20, y1, 11, x2, 21, y2);
const poly = (layer, closed, ...points) => dxf(0, 'LWPOLYLINE', 8, layer, 90, points.length, 70, closed ? 1 : 0, ...points.flatMap(([x, y, bulge]) => [10, x, 20, y, ...(bulge ? [42, bulge] : [])]));
const millimetres = section('HEADER', 9, '$INSUNITS', 70, 4);

/**
 * A 6 × 4 m flat in millimetres, 200 mm outside walls and a 100 mm partition at x = 3 m, drawn as faces: the inner face
 * of the top wall breaks where the partition meets it, a door (a block) breaks the partition, and a window breaks the
 * bottom wall.
 */
const flat = () => dxf(millimetres,
  section('BLOCKS', 0, 'BLOCK', 2, 'DOOR90', 10, 0, 20, 0, line('0', 0, 0, 0, 900), dxf(0, 'ARC', 8, '0', 10, 0, 20, 0, 40, 900, 50, 0, 51, 90), 0, 'ENDBLK'),
  section('ENTITIES',
    // outer faces
    poly('A-WALL', true, [0, 0], [6000, 0], [6000, 4000], [0, 4000]),
    // top inner face, broken by the partition
    line('A-WALL', 200, 3800, 2950, 3800), line('A-WALL', 3050, 3800, 5800, 3800),
    // sides and the bottom inner face, broken by the window at x 1000…2200
    line('A-WALL', 200, 200, 200, 3800), line('A-WALL', 5800, 200, 5800, 3800),
    line('A-WALL', 200, 200, 1000, 200), line('A-WALL', 2200, 200, 5800, 200),
    // the partition, with a doorway at y 1000…1900
    line('A-WALL', 2950, 200, 2950, 1000), line('A-WALL', 3050, 200, 3050, 1000), line('A-WALL', 2950, 1900, 2950, 3800), line('A-WALL', 3050, 1900, 3050, 3800),
    dxf(0, 'INSERT', 8, 'A-DOOR', 2, 'DOOR90', 10, 3000, 20, 1000),
    line('A-GLAZ', 1000, 100, 2200, 100),
    line('TEXT-ETC', 0, -500, 500, -500)));

test('lines, bulged polylines, blocks and units are read', () => {
  const parsed = parseDxf(dxf(millimetres,
    section('BLOCKS', 0, 'BLOCK', 2, 'B', 10, 1, 20, 1, line('0', 1, 1, 2, 1), 0, 'ENDBLK'),
    section('ENTITIES', poly('p', false, [0, 0, 1], [2, 0]), dxf(0, 'INSERT', 8, 'ins', 2, 'B', 10, 10, 20, 10, 41, 2, 50, 90), dxf(0, 'LINE', 8, 'x', 67, 1, 10, 0, 20, 0, 11, 1, 21, 1))));
  assert.equal(parsed.metresPerUnit, 0.001);
  assert.equal(parsed.shapes.length, 2); // the paper-space line is left out
  const [arc, inside] = parsed.shapes;
  close(arc.points.at(-1)[0], 2);
  close(Math.min(...arc.points.map((p) => p[1])), -1); // a half circle below the chord
  assert.equal(inside.layer, 'ins');
  assert.equal(inside.part.name, 'B');
  close(inside.points[1][0], 10);
  close(inside.points[1][1], 12);
});

test('other file kinds are told apart', () => {
  const bytes = (s) => new TextEncoder().encode(s).buffer;
  assert.throws(() => decodeDxf(bytes('AC1032....')), { code: 'dwg' });
  assert.throws(() => decodeDxf(bytes('AutoCAD Binary DXF\r\n')), { code: 'binary' });
  assert.throws(() => parseDxf('hello\nworld'), { code: 'not-dxf' });
  assert.equal(parseDxf(decodeDxf(bytes(section('ENTITIES', line('\\U+062C\\U+062F\\U+0627\\U+0631', 0, 0, 1, 0))))).shapes[0].layer, 'جدار');
});

test('layers are recognised by name and the unit is guessed when the file is silent', () => {
  const roles = Object.fromEntries(layersOf([{ layer: 'A-WALL' }, { layer: 'ابواب' }, { layer: 'Fenetres' }, { layer: 'DIM' }]).map((l) => [l.name, l.role]));
  assert.deepEqual(roles, { 'A-WALL': 'wall', ابواب: 'door', Fenetres: 'window', DIM: 'other' });
  assert.equal(layersOf([{ layer: '0' }])[0].role, 'wall');
  const sized = (n) => ({ metresPerUnit: 0, shapes: [{ layer: '0', points: [[0, 0], [n, n / 2]] }] });
  assert.deepEqual([unitOf(sized(12000)), unitOf(sized(1200)), unitOf(sized(12))], ['mm', 'cm', 'm']);
});

test('facing lines become walls, with their door and window, and the rooms close', () => {
  const parsed = parseDxf(flat());
  const layers = layersOf(parsed.shapes);
  const plan = toPlan(parsed.shapes.filter((s) => s.layer !== 'TEXT-ETC'), unitOf(parsed));
  close(plan.width, 6);
  close(plan.depth, 4);
  const found = wallsFrom(plan.shapes, layers);
  assert.equal(found.walls.length, 5);
  assert.deepEqual(found.walls.map((w) => w.thickness).sort(), [0.1, 0.2, 0.2, 0.2, 0.2]);
  assert.deepEqual(found.openings.map((o) => o.type).sort(), ['door', 'window']);
  const door = found.openings.find((o) => o.type === 'door');
  close(door.width, 0.9);
  close(found.walls[door.wall].a[0], 3);
  close(found.openings.find((o) => o.type === 'window').width, 1.2);
  const rooms = findFaces(found.walls.map((w, i) => ({ ...w, id: `w${i}` })));
  assert.equal(rooms.length, 2);
  for (const room of rooms) close(room.netArea, 2.75 * 3.6, 0.05);

  let building = b.emptyBuilding();
  building = b.importWalls(building, building.levels[0].id, found);
  const [level] = building.levels;
  assert.deepEqual([level.walls.length, level.openings.length], [5, 2]);
  assert.ok(level.openings.every((o) => level.walls.some((w) => w.id === o.wall)));
});

test('a drawing with single lines gives one wall per line', () => {
  const found = wallsFrom([{ layer: '0', points: [[0, 0], [5, 0], [5, 4], [0, 4], [0, 0]], part: null }], [{ name: '0', role: 'wall' }]);
  assert.equal(found.walls.length, 4);
  assert.ok(found.walls.every((w) => w.thickness === 0.15));
  assert.equal(findFaces(found.walls.map((w, i) => ({ ...w, id: `w${i}` }))).length, 1);
});

test('the drawing is kept as a picture to check against', () => {
  const image = drawingImage({ shapes: [{ points: [[0, 0], [4, 2]] }], width: 4, depth: 2 });
  assert.equal(image.aspect, 0.5);
  assert.match(decodeURIComponent(image.src), /^data:image\/svg\+xml;charset=utf-8,<svg [^>]*viewBox="0 0 4 2"/);
});
