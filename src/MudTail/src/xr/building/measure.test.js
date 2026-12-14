import { test } from 'node:test';
import assert from 'node:assert/strict';
import { arSupported, createMeasurement, requestArSession } from './measure.js';
import { startMeasure } from '../engine/ar-measure.js';

/** A column-major pose at p, its y axis (a surface's normal) or its forward direction as given. */
const surface = ([x, y, z], up = 1) => [1, 0, 0, 0, 0, up, 0, 0, 0, 0, 1, 0, x, y, z, 1];
const looking = ([x, y, z], [fx, fy, fz]) => [1, 0, 0, 0, 0, 1, 0, 0, -fx, -fy, -fz, 0, x, y, z, 1];
const unit = (v) => v.map((c) => c / Math.hypot(...v));

test('corners are taken from the floor only, once each, and can be removed', () => {
  const m = createMeasurement();
  assert.equal(m.addCorner([0, 0.02, 0]), 'added');
  assert.equal(m.addCorner([0.05, 0, 0.05]), 'near');
  assert.equal(m.addCorner([2, 0.75, 0]), 'raised');
  assert.equal(m.addCorner([4, 0, 0]), 'added');
  assert.equal(m.addCorner([4, 0, 3]), 'added');
  assert.deepEqual(m.corners, [[0, 0], [4, 0], [4, 3]]);
  const eye = [2, 1.4, 1.5];
  assert.equal(m.aimCeiling(eye, unit([1, -0.5, -0.7])), false);
  assert.equal(m.aimCeiling(eye, unit([4 - 2, 2.7 - 1.4, -1.5])), true);
  assert.equal(m.ceiling, 2.68); // measured from the first corner, 2 cm up
  m.undo();
  assert.equal(m.ceiling, null);
  m.undo();
  assert.equal(m.corners.length, 2);
});

test('AR support and the session asked for', async () => {
  assert.equal(await arSupported(undefined), false);
  assert.equal(await arSupported({ isSessionSupported: async (mode) => mode === 'immersive-ar' }), true);
  const asked = await requestArSession('overlay', { requestSession: async (mode, init) => ({ mode, init }) });
  assert.equal(asked.mode, 'immersive-ar');
  assert.deepEqual(asked.init.domOverlay, { root: 'overlay' });
});

function fake() {
  const session = Object.assign(new EventTarget(), {
    requestReferenceSpace: async () => 'viewer',
    requestHitTestSource: async () => ({ cancel() {} }),
    async end() { this.dispatchEvent(new Event('end')); },
  });
  const renderer = { loop: null, render() {}, dispose() {}, setAnimationLoop(fn) { this.loop = fn; }, xr: { setSession: async () => {}, getReferenceSpace: () => 'floor' } };
  const frame = (hit, view) => renderer.loop(0, {
    getHitTestResults: () => (hit ? [{ getPose: () => ({ transform: { matrix: hit } }) }] : []),
    getViewerPose: () => ({ transform: { matrix: view } }),
  });
  const tap = (hit, view = looking([2, 1.4, 1.5], unit([0, -1, -1]))) => { frame(hit, view); session.dispatchEvent(new Event('select')); };
  return { session, renderer, tap };
}

test('tapping in the session gives the room, its corners and ceiling', async () => {
  const { session, renderer, tap } = fake();
  const states = [];
  let result;
  const control = await startMeasure({ session, createRenderer: () => renderer, onState: (s) => states.push(s), onEnd: (r) => { result = r; } });
  for (const p of [[0, 0, 0], [4, 0, 0], [4, 0, 3], [0, 0, 3]]) tap(surface(p));
  tap(surface([1, 1, 1], 0)); // a wall: nothing
  tap(null, looking([2, 1.4, 1.5], unit([2, 1.3, -1.5])));
  assert.equal(states.at(-1).count, 4);
  assert.equal(states.at(-1).ceiling, 2.7);
  await control.done();
  assert.deepEqual(result, { corners: [[0, 0], [4, 0], [4, 3], [0, 3]], ceiling: 2.7 });
  assert.equal(renderer.loop, null);
});

test('cancelling, or too few corners, gives nothing', async () => {
  for (const [count, act] of [[4, 'cancel'], [2, 'done']]) {
    const { session, renderer, tap } = fake();
    let result;
    const control = await startMeasure({ session, createRenderer: () => renderer, onEnd: (r) => { result = r; } });
    for (const p of [[0, 0, 0], [4, 0, 0], [4, 0, 3], [0, 0, 3]].slice(0, count)) tap(surface(p));
    await control[act]();
    assert.equal(result, null);
  }
});
