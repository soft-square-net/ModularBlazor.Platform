// Ad reporting and consent (ads/tracking.js): what leaves the page, and how.
import { test, beforeEach, afterEach } from 'node:test';
import assert from 'node:assert/strict';
import { createTracker, isOwnAd } from './ads/tracking.js';

const OURS = { id: 'video:12', tracking: { impression: ['https://beacon.example/i'] } };
const GOOGLE = { id: 'google' };
const BREAK = { id: 'pre', position: 'pre' };
const saved = {};
let beacons, posts;

beforeEach(() => {
  beacons = []; posts = [];
  for (const name of ['navigator', 'fetch']) saved[name] = Object.getOwnPropertyDescriptor(globalThis, name);
  Object.defineProperty(globalThis, 'navigator', { configurable: true, value: { sendBeacon: (url, body) => { beacons.push({ url, body }); return true; } } });
  Object.defineProperty(globalThis, 'fetch', { configurable: true, value: async (url, init) => { posts.push({ url, ...init }); return {}; } });
});
afterEach(() => { for (const [name, d] of Object.entries(saved)) Object.defineProperty(globalThis, name, d); });

const run = (options, body) => { const t = createTracker({ reportUrl: '/_ads/video-events', video: 'v1', ...options }); try { return body(t); } finally { t.dispose(); } };
const events = async (call) => JSON.parse(await call.body.text()).events;

test('our own ads are the ones the Ads Server named', () => {
  for (const id of ['video:12', 'video-overlay:3']) assert.ok(isOwnAd(id), id);
  for (const id of ['google', 'pre1-ad1', 'video:', 'video:0', 'video:x', ':12', 'a:b:1', '', null, undefined, 12]) assert.ok(!isOwnAd(id), String(id));
});

test('without consent only our own impressions and clicks are reported, with nothing else in them and no cookies', async () => {
  run({}, (t) => {
    for (const event of ['impression', 'start', 'midpoint', 'click', 'complete']) t.track(event, { ad: OURS, brk: BREAK, time: 3 });
    t.track('impression', { ad: GOOGLE, brk: BREAK });
    t.track('impression', { ad: { id: 'pre1-ad1' }, brk: BREAK });
    t.track('breakStart', { brk: BREAK });
  });
  assert.equal(beacons.length, 0); // neither the ad's own beacon nor a report with cookies
  assert.equal(posts.length, 1);
  assert.equal(posts[0].url, '/_ads/video-events');
  assert.equal(posts[0].credentials, 'omit');
  assert.equal(posts[0].referrerPolicy, 'no-referrer');
  assert.ok(posts[0].keepalive);
  assert.deepEqual(await events(posts[0]), [{ event: 'impression', adId: 'video:12' }, { event: 'click', adId: 'video:12' }]);
});

test('nothing to count sends nothing', () => {
  run({}, (t) => { t.track('impression', { ad: GOOGLE, brk: BREAK }); t.track('start', { ad: OURS, brk: BREAK }); });
  assert.deepEqual([beacons.length, posts.length], [0, 0]);
});

test('with consent every event is reported in full, and the ad’s beacons fire', async () => {
  run({ consent: { ads: true } }, (t) => { t.track('impression', { ad: OURS, brk: BREAK, time: 1.26 }); t.track('start', { ad: GOOGLE, brk: BREAK }); });
  assert.deepEqual(beacons.map((b) => b.url), ['https://beacon.example/i', '/_ads/video-events']);
  const [first, second] = await events(beacons[1]);
  assert.equal(typeof first.at, 'number');
  delete first.at;
  assert.deepEqual(first, { event: 'impression', adId: 'video:12', breakId: 'pre', position: 'pre', video: 'v1', time: 1.3 });
  assert.equal(second.adId, 'google');
  assert.equal(posts.length, 0);
});

test('withdrawing consent keeps the waiting counts, stripped, and drops the rest', async () => {
  run({ consent: { ads: true } }, (t) => {
    t.track('impression', { ad: OURS, brk: BREAK, time: 1 });
    t.track('midpoint', { ad: OURS, brk: BREAK, time: 5 });
    t.track('impression', { ad: GOOGLE, brk: BREAK });
    beacons.length = 0;
    t.setConsent({ ads: false });
  });
  assert.equal(beacons.length, 0);
  assert.deepEqual(await events(posts[0]), [{ event: 'impression', adId: 'video:12' }]);
});

test('consent given later adds the rest from then on, never what came before it', async () => {
  run({}, (t) => {
    t.track('impression', { ad: OURS, brk: BREAK });
    t.track('start', { ad: OURS, brk: BREAK });
    t.setConsent({ ads: true });
    t.track('complete', { ad: OURS, brk: BREAK });
  });
  const sent = await events(beacons[0]);
  assert.deepEqual(sent.map((e) => e.event), ['impression', 'complete']);
  assert.deepEqual(sent[0], { event: 'impression', adId: 'video:12' });
});

test('a preview and a player without a report address send nothing', () => {
  run({ enabled: false, consent: { ads: true } }, (t) => t.track('impression', { ad: OURS, brk: BREAK }));
  run({ reportUrl: null }, (t) => t.track('impression', { ad: OURS, brk: BREAK }));
  assert.deepEqual([beacons.length, posts.length], [0, 0]);
});
