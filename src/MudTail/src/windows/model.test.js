import test from 'node:test';
import assert from 'node:assert/strict';
import {
  WindowStack, toPixels, clampSize, clampToDesktop, cascadePosition, mirrorRect, keyboardStep, resizeRect,
  MIN_WIDTH, MIN_HEIGHT, KEEP_VISIBLE, BAR_HEIGHT, KEY_STEP, KEY_STEP_LARGE,
} from './model.js';

const DESKTOP = { width: 1200, height: 800 };

test('the stack brings a window to the front and reports its order', () => {
  const s = new WindowStack().add('a').add('b').add('c');
  assert.deepEqual(s.order, ['a', 'b', 'c']);
  assert.equal(s.bringToFront('a'), true);
  assert.deepEqual(s.order, ['b', 'c', 'a']);
  assert.equal(s.bringToFront('a'), false); // already in front
  assert.equal(s.indexOf('b'), 0);
  s.remove('c');
  assert.deepEqual(s.order, ['b', 'a']);
  assert.equal(s.size, 2);
});

test('front skips windows the filter refuses (minimised ones)', () => {
  const s = new WindowStack().add('a').add('b').add('c');
  assert.equal(s.front(), 'c');
  assert.equal(s.front((id) => id !== 'c'), 'b');
  assert.equal(s.front(() => false), null);
});

test('sendToBack gives the front to the next window', () => {
  const s = new WindowStack().add('a').add('b');
  s.sendToBack('b');
  assert.deepEqual(s.order, ['b', 'a']);
  assert.equal(s.sendToBack('b'), false);
});

test('next cycles from the front backwards and wraps', () => {
  const s = new WindowStack().add('a').add('b').add('c');
  assert.equal(s.next('c'), 'b');
  assert.equal(s.next('b'), 'a');
  assert.equal(s.next('a'), 'c');
  assert.equal(s.next('c', (id) => id !== 'b'), 'a');
  assert.equal(new WindowStack().next('x'), null);
});

test('sizes parse as px, %, vw and vh', () => {
  const vp = { width: 1000, height: 500 };
  assert.equal(toPixels(640, 1000, vp), 640);
  assert.equal(toPixels('640px', 1000, vp), 640);
  assert.equal(toPixels('50%', 1000, vp), 500);
  assert.equal(toPixels('90vw', 500, vp), 900);
  assert.equal(toPixels('80vh', 1000, vp), 400);
  assert.equal(toPixels('auto', 1000, vp, 320), 320);
  assert.equal(toPixels(undefined, 1000, vp, 320), 320);
});

test('a size stays between the minimum and the desktop', () => {
  assert.deepEqual(clampSize(100, 50, DESKTOP), { width: MIN_WIDTH, height: MIN_HEIGHT });
  assert.deepEqual(clampSize(5000, 5000, DESKTOP), { width: 1200, height: 800 });
  // a desktop smaller than the minimum (a phone): the desktop wins
  assert.deepEqual(clampSize(100, 50, { width: 200, height: 100 }), { width: 200, height: 100 });
});

test('a window dragged away keeps its bar on the desktop', () => {
  const r = { x: 0, y: 0, width: 400, height: 300 };
  assert.deepEqual(clampToDesktop({ ...r, x: -1000, y: -50 }, DESKTOP), { ...r, x: KEEP_VISIBLE - 400, y: 0 });
  assert.deepEqual(clampToDesktop({ ...r, x: 5000, y: 5000 }, DESKTOP), { ...r, x: 1200 - KEEP_VISIBLE, y: 800 - BAR_HEIGHT });
  assert.deepEqual(clampToDesktop({ ...r, x: 100, y: 100 }, DESKTOP), { ...r, x: 100, y: 100 });
});

test('new windows cascade from the inline-start corner, mirrored in RTL', () => {
  const size = { width: 400, height: 300 };
  const first = cascadePosition(0, size, DESKTOP);
  const second = cascadePosition(1, size, DESKTOP);
  assert.equal(second.x - first.x, 28);
  assert.equal(second.y - first.y, 28);
  const rtl = cascadePosition(0, size, DESKTOP, true);
  assert.equal(rtl.x, DESKTOP.width - size.width - first.x); // the same distance from the right edge
  assert.equal(rtl.y, first.y);
  // it wraps instead of walking off the desktop
  const far = cascadePosition(1000, size, DESKTOP);
  assert.ok(far.x + size.width <= DESKTOP.width && far.y + size.height <= DESKTOP.height);
});

test('cascade on a desktop smaller than the window starts at the corner', () => {
  const p = cascadePosition(3, { width: 500, height: 500 }, { width: 400, height: 400 });
  assert.deepEqual(p, { x: 0, y: 0 });
});

test('mirroring keeps the distance to the other edge', () => {
  const r = { x: 100, y: 50, width: 400, height: 300 };
  assert.deepEqual(mirrorRect(r, DESKTOP), { ...r, x: 700 });
  assert.deepEqual(mirrorRect(mirrorRect(r, DESKTOP), DESKTOP), r);
});

test('arrow keys move by a step, Ctrl by a large one', () => {
  const r = { x: 100, y: 100, width: 400, height: 300 };
  assert.deepEqual(keyboardStep(r, 'ArrowRight', 'move', DESKTOP), { ...r, x: 100 + KEY_STEP });
  assert.deepEqual(keyboardStep(r, 'ArrowUp', 'move', DESKTOP, { large: true }), { ...r, y: 100 - KEY_STEP_LARGE });
  assert.equal(keyboardStep(r, 'Enter', 'move', DESKTOP), r);
  // the bar never leaves the top
  assert.equal(keyboardStep({ ...r, y: 4 }, 'ArrowUp', 'move', DESKTOP).y, 0);
});

test('Shift+arrows resize from the end corner; in RTL Left grows the window leftwards', () => {
  const r = { x: 100, y: 100, width: 400, height: 300 };
  assert.deepEqual(keyboardStep(r, 'ArrowRight', 'resize', DESKTOP), { ...r, width: 410 });
  assert.deepEqual(keyboardStep(r, 'ArrowDown', 'resize', DESKTOP), { ...r, height: 310 });
  const rtl = keyboardStep(r, 'ArrowLeft', 'resize', DESKTOP, { rtl: true });
  assert.deepEqual(rtl, { ...r, x: 90, width: 410 }); // the right edge stays put
  // never below the minimum
  const small = keyboardStep({ ...r, width: MIN_WIDTH }, 'ArrowLeft', 'resize', DESKTOP);
  assert.equal(small.width, MIN_WIDTH);
});

test('pointer resize from each edge keeps the opposite edge in place', () => {
  const start = { x: 100, y: 100, width: 400, height: 300 };
  assert.deepEqual(resizeRect(start, 'se', 50, 20, DESKTOP), { x: 100, y: 100, width: 450, height: 320 });
  assert.deepEqual(resizeRect(start, 'w', -50, 0, DESKTOP), { x: 50, y: 100, width: 450, height: 300 });
  assert.deepEqual(resizeRect(start, 'n', 0, 40, DESKTOP), { x: 100, y: 140, width: 400, height: 260 });
  // shrinking past the minimum stops at it, the far edge still fixed
  const w = resizeRect(start, 'w', 1000, 0, DESKTOP);
  assert.equal(w.width, MIN_WIDTH);
  assert.equal(w.x + w.width, 500);
  // the top edge stops at the desktop's top
  const n = resizeRect(start, 'n', 0, -500, DESKTOP);
  assert.equal(n.y, 0);
  assert.equal(n.y + n.height, 400);
  assert.equal(MIN_HEIGHT, 160);
});
