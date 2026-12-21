// G3d: the refresh controller (fake clock, fake visibility) and the config's `refresh` block.
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createRefreshController, createVisibility } from './refresh.js';
import { parseAdsConfig, parseRefresh } from './core/config.js';
import { FakeNode, FakeIntersectionObserver } from './fake-dom.js';

function fakeClock() {
  let t = 0; let id = 1;
  const timers = new Map();
  return {
    setTimeout: (fn, ms) => { const k = id++; timers.set(k, { fn, at: t + ms }); return k; },
    clearTimeout: (k) => { timers.delete(k); },
    now: () => t,
    advance(ms) { // fires due timers in order
      const end = t + ms;
      for (;;) {
        const next = [...timers.entries()].filter(([, v]) => v.at <= end).sort((a, b) => a[1].at - b[1].at)[0];
        if (!next) break;
        t = next[1].at; timers.delete(next[0]); next[1].fn();
      }
      t = end;
    },
    pending: () => timers.size,
  };
}

function setup({ seconds = 30, max = 3, allowed = true, fail = false } = {}) {
  const clock = fakeClock();
  const state = { eligible: true, allowed, fail };
  const subs = new Set();
  const log = { refreshed: 0, counts: [], stops: [] };
  const visibility = { eligible: () => state.eligible, subscribe: (fn) => { subs.add(fn); return () => subs.delete(fn); } };
  const c = createRefreshController({
    seconds, max, clock, visibility,
    consentAllowed: async () => state.allowed,
    refresh: async () => { if (state.fail) throw new Error('boom'); log.refreshed++; },
    onRefresh: (n) => log.counts.push(n),
    onStop: (r) => log.stops.push(r),
  });
  const set = (patch) => { Object.assign(state, patch); for (const fn of [...subs]) fn(); };
  const settle = async () => { for (let i = 0; i < 5; i++) await Promise.resolve(); };
  return { c, clock, state, set, log, subs, settle };
}

test('waits `seconds` of eligible time, then refreshes once the ad was viewable', async () => {
  const s = setup();
  s.c.start(); s.c.viewable();
  s.clock.advance(29999); await s.settle();
  assert.equal(s.log.refreshed, 0);
  s.clock.advance(1); await s.settle();
  assert.equal(s.log.refreshed, 1);
  assert.deepEqual(s.log.counts, [1]);
});

test('an ad that was not viewable never refreshes, and refreshes at once when it becomes viewable', async () => {
  const s = setup();
  s.c.start();
  s.clock.advance(120000); await s.settle();
  assert.equal(s.log.refreshed, 0);
  s.c.viewable(); await s.settle();
  assert.equal(s.log.refreshed, 1);
});

test('the timer pauses when not eligible and resumes with the time left (no restart)', async () => {
  const s = setup();
  s.c.start(); s.c.viewable();
  s.clock.advance(20000);
  s.set({ eligible: false });
  assert.equal(s.clock.pending(), 0, 'no timer while paused');
  s.clock.advance(500000); await s.settle();
  assert.equal(s.log.refreshed, 0);
  s.set({ eligible: true });
  s.clock.advance(9999); await s.settle();
  assert.equal(s.log.refreshed, 0);
  s.clock.advance(1); await s.settle();
  assert.equal(s.log.refreshed, 1);
});

test('the next wait starts when the new ad has rendered, and a new load clears the viewable flag', async () => {
  const s = setup();
  s.c.start(); s.c.viewable();
  s.clock.advance(30000); await s.settle();
  assert.equal(s.clock.pending(), 0, 'nothing runs until the new ad renders');
  s.c.loading();
  s.c.rendered(false);
  s.clock.advance(60000); await s.settle();
  assert.equal(s.log.refreshed, 1, 'the new ad was not viewable yet');
  s.c.viewable(); await s.settle();
  assert.equal(s.log.refreshed, 2);
});

test('stops after `max` refreshes', async () => {
  const s = setup({ max: 2 });
  s.c.start(); s.c.viewable();
  for (let i = 0; i < 4; i++) {
    s.clock.advance(30000); await s.settle();
    s.c.loading(); s.c.rendered(false); s.c.viewable(); await s.settle();
  }
  assert.equal(s.log.refreshed, 2);
  assert.deepEqual(s.log.stops, ['max']);
  assert.equal(s.clock.pending(), 0);
  assert.equal(s.subs.size, 0, 'listeners released');
});

test('a consent decision that no longer allows an auction stops the slot for good', async () => {
  const s = setup();
  s.c.start(); s.c.viewable();
  s.state.allowed = false;
  s.clock.advance(30000); await s.settle();
  assert.equal(s.log.refreshed, 0);
  assert.deepEqual(s.log.stops, ['consent']);
  s.state.allowed = true;
  s.c.rendered(false); s.c.viewable(); s.clock.advance(300000); await s.settle();
  assert.equal(s.log.refreshed, 0, 'stays stopped');
});

test('an empty ad stops the slot', async () => {
  const s = setup();
  s.c.start(); s.c.viewable();
  s.clock.advance(30000); await s.settle();
  s.c.rendered(true);
  assert.deepEqual(s.log.stops, ['empty']);
  s.clock.advance(300000); await s.settle();
  assert.equal(s.log.refreshed, 1);
});

test('a failing refresh stops that slot', async () => {
  const s = setup({ fail: true });
  s.c.start(); s.c.viewable();
  s.clock.advance(30000); await s.settle();
  assert.deepEqual(s.log.stops, ['error']);
  assert.deepEqual(s.log.counts, []);
});

test('dispose clears the timer and the listener', async () => {
  const s = setup();
  s.c.start(); s.c.viewable();
  assert.equal(s.clock.pending(), 1);
  s.c.dispose();
  assert.equal(s.clock.pending(), 0);
  assert.equal(s.subs.size, 0);
  assert.deepEqual(s.log.stops, ['disposed']);
  s.clock.advance(300000); await s.settle();
  assert.equal(s.log.refreshed, 0);
});

test('not eligible at the start: nothing runs until it is', async () => {
  const s = setup();
  s.set({ eligible: false });
  s.c.start(); s.c.viewable();
  assert.equal(s.clock.pending(), 0);
  s.set({ eligible: true });
  assert.equal(s.clock.pending(), 1);
});

test('createVisibility: half in view, tab visible and window focused', () => {
  FakeIntersectionObserver.instances.length = 0;
  const wl = new Map(); const dl = new Map();
  const win = { IntersectionObserver: FakeIntersectionObserver, addEventListener: (n, f) => wl.set(n, f), removeEventListener: (n) => wl.delete(n) };
  const doc = { visibilityState: 'visible', focused: true, hasFocus() { return this.focused; }, addEventListener: (n, f) => dl.set(n, f), removeEventListener: (n) => dl.delete(n) };
  const v = createVisibility({ win, doc, element: new FakeNode('div', doc) });
  let calls = 0;
  const off = v.subscribe(() => calls++);
  const io = FakeIntersectionObserver.instances[0];
  assert.equal(v.eligible(), false, 'not in view yet');
  io.fire(0.4); assert.equal(v.eligible(), false);
  io.fire(0.5); assert.equal(v.eligible(), true);
  doc.visibilityState = 'hidden'; dl.get('visibilitychange')(); assert.equal(v.eligible(), false);
  doc.visibilityState = 'visible'; doc.focused = false; wl.get('blur')(); assert.equal(v.eligible(), false);
  doc.focused = true; wl.get('focus')(); assert.equal(v.eligible(), true);
  assert.ok(calls >= 5);
  off();
  assert.equal(io.disconnected, true);
  assert.equal(wl.size + dl.size, 0);
});

test('createVisibility without IntersectionObserver is never eligible', () => {
  const v = createVisibility({ win: {}, doc: { visibilityState: 'visible' }, element: {} });
  v.subscribe(() => {});
  assert.equal(v.eligible(), false);
});

test('config: a valid refresh block is parsed; missing, invalid or out of range means off', () => {
  const slot = { id: 'top', type: 'top-banner', adUnit: '/1/top', sizes: [{ minWidth: 0, sizes: [[728, 90]] }] };
  const parse = (refresh) => parseAdsConfig({ enabled: true, slots: [slot], ...(refresh === undefined ? {} : { refresh }) });
  assert.deepEqual(parse({ seconds: 60, max: 3 }).config.refresh, { seconds: 60, max: 3 });
  assert.equal(parse(undefined).config.refresh, null);
  assert.equal(parse(undefined).errors.length, 0, 'missing is silent');
  for (const bad of [{ seconds: 29, max: 3 }, { seconds: 301, max: 3 }, { seconds: 60, max: 0 },
    { seconds: 60, max: 6 }, { seconds: '60', max: 3 }, { seconds: 60.5, max: 3 },
    { seconds: 60 }, 'yes', 5]) {
    const r = parse(bad);
    assert.equal(r.config.refresh, null, JSON.stringify(bad));
    assert.ok(r.errors.some((e) => e.startsWith('refresh')));
  }
  assert.deepEqual(parseRefresh({ seconds: 30, max: 5, types: ['x'] }), { seconds: 30, max: 5 });
  const slotRefresh = (v) => parseAdsConfig({ enabled: true, slots: [{ ...slot, ...(v === undefined ? {} : { refresh: v }) }] }).config.slots.get('top').refresh;
  assert.equal(slotRefresh(true), true);
  assert.equal(slotRefresh(undefined), false);
  assert.equal(slotRefresh('yes'), false);
});
