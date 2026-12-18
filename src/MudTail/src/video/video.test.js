import { test } from 'node:test';
import assert from 'node:assert/strict';
import full from './plugin.js';
import player from './player-plugin.js';
import { VIDEO_CSS, VIDEO_PLAYER_CSS } from './styles.js';
import { planPod, skipOffset } from './ads/runner.js';
import { expandMacros, isSafeUrl } from './ads/tracking.js';
import { sourceKind, pickSource } from './sources.js';
import { formatClock } from './player.js';
import { emptyPlan, addBreak, updateBreak, removeBreak, addAd, updateAd, moveAd, validatePlan, createHistory, slotOf } from './editor/model.js';
import { resolvePlan, DEFAULT_POLICY } from './ad-schedule.js';
import { VIDEO_PLAYER_AR } from './messages.ar.js';
import { playerOptions, removeFallback } from './options.js';

test('the two editions are one plugin; the player edition has no editor', () => {
  assert.equal(player.name, 'video');
  assert.equal(full.name, player.name);
  assert.equal(full.version, player.version);
  assert.deepEqual(Object.keys(player.components), ['video-player']);
  assert.deepEqual(Object.keys(full.components).sort(), ['video-ad-editor', 'video-player']);
  assert.deepEqual(Object.keys(player.behaviors), Object.keys(full.behaviors));
  assert.ok(VIDEO_CSS.startsWith(VIDEO_PLAYER_CSS));
  assert.ok(!player.styles.includes('.mud-vedit'));
  assert.ok(Object.keys(player.messages.ar).every((k) => !k.startsWith('video.editor.')));
});

test('the Arabic player texts are all video.* keys', () => {
  for (const key of Object.keys(VIDEO_PLAYER_AR)) assert.match(key, /^video\./);
});

test('skip offset: the ad wins over the policy, null means not skippable', () => {
  assert.equal(skipOffset({}, DEFAULT_POLICY), 5);
  assert.equal(skipOffset({ skipAfter: 8 }, DEFAULT_POLICY), 8);
  assert.equal(skipOffset({ skipAfter: null }, DEFAULT_POLICY), null);
  assert.equal(skipOffset({}, { ...DEFAULT_POLICY, skipAfter: null }), null);
});

test('planPod applies flights, the non-skippable limit and the pod length', () => {
  const now = Date.parse('2026-12-10T12:00:00Z');
  const ads = [
    { id: 'a', duration: 30 },
    { id: 'old', duration: 10, endAt: '2026-12-01' },
    { id: 'future', duration: 10, startAt: '2027-01-01' },
    { id: 'long', duration: 45, skipAfter: null },
    { id: 'b', duration: 40 },
    { id: 'c', duration: 30 },
  ];
  const { play, dropped } = planPod(ads, DEFAULT_POLICY, { now });
  assert.deepEqual(play.map((p) => p.ad.id), ['a', 'b']);
  assert.deepEqual(dropped.map((d) => `${d.ad.id}:${d.reason}`), ['old:flight', 'future:flight', 'long:nonSkippableTooLong', 'c:podLength']);
});

test('planPod rotates alternatives in a slot by weight', () => {
  const ads = [{ id: 'x', slot: 's', weight: 1 }, { id: 'y', slot: 's', weight: 3 }, { id: 'z' }];
  assert.deepEqual(planPod(ads, DEFAULT_POLICY, { random: () => 0.1 }).play.map((p) => p.ad.id), ['x', 'z']);
  assert.deepEqual(planPod(ads, DEFAULT_POLICY, { random: () => 0.9 }).play.map((p) => p.ad.id), ['y', 'z']);
});

test('beacon macros and URL safety', () => {
  const url = expandMacros('https://t.example/i?ts=[TIMESTAMP]&cb=[CACHEBUSTING]&ph=[ADPLAYHEAD]&e=[ERRORCODE]', { time: 75.5, errorCode: 402 }, Date.parse('2026-12-10T00:00:00Z'), () => 0.5);
  assert.equal(url, 'https://t.example/i?ts=2026-12-10T00%3A00%3A00.000Z&cb=50000000&ph=00%3A01%3A15.500&e=402');
  assert.ok(isSafeUrl('https://a.example/'));
  assert.ok(!isSafeUrl('javascript:alert(1)'));
  assert.ok(!isSafeUrl('data:text/html,x'));
});

test('source kinds and picking', () => {
  assert.equal(sourceKind('https://x/a.m3u8?t=1'), 'hls');
  assert.equal(sourceKind('https://x/a.mpd'), 'dash');
  assert.equal(sourceKind('https://x/a.mp4'), 'mp4');
  assert.equal(sourceKind('https://x/stream', 'application/x-mpegURL'), 'hls');
  assert.deepEqual(pickSource([{ src: 'a.webm', type: 'video/webm' }, { src: 'a.mp4', type: 'video/mp4' }], (t) => t === 'video/mp4'), { src: 'a.mp4', type: 'video/mp4' });
  assert.deepEqual(pickSource('a.mp4'), { src: 'a.mp4' });
});

test('clock text', () => {
  assert.equal(formatClock(0), '0:00');
  assert.equal(formatClock(65.9), '1:05');
  assert.equal(formatClock(3723), '1:02:03');
  assert.equal(formatClock(Infinity), '');
});

test('editor model: add, edit, move, remove; the result resolves', () => {
  let p = emptyPlan();
  let r = addBreak(p, 'pre'); p = r.plan; const pre = r.id;
  r = addBreak(p, 'mid', 95.04); p = r.plan; const mid = r.id;
  r = addBreak(p, 'overlay', 30); p = r.plan; const ovl = r.id;
  assert.deepEqual([pre, mid, ovl], ['pre1', 'mid1', 'ovl1']);
  assert.equal(p.breaks[1].offset, 95);
  assert.deepEqual(p.breaks.map(slotOf), ['pre', 'mid', 'overlay']);
  p = addAd(p, pre, { type: 'image', src: 'a.png', alt: 'A', duration: 5 });
  p = addAd(p, pre, { type: 'image', src: 'b.png', alt: 'B', duration: 5 });
  assert.deepEqual(p.breaks[0].ads.map((a) => a.id), ['ad1', 'ad2']);
  p = moveAd(p, pre, 1, 0);
  assert.deepEqual(p.breaks[0].ads.map((a) => a.id), ['ad2', 'ad1']);
  p = updateAd(p, pre, 0, { skipAfter: null });
  assert.equal(p.breaks[0].ads[0].skipAfter, null);
  p = updateAd(p, pre, 0, { skipAfter: undefined });
  assert.ok(!('skipAfter' in p.breaks[0].ads[0]));
  assert.throws(() => updateBreak(p, mid, { id: pre }), /already used/);
  p = removeBreak(p, ovl);
  p = addAd(p, mid, { type: 'video', sources: [{ src: 'ad.mp4' }] });
  const { breaks, errors } = resolvePlan(p, 600);
  assert.deepEqual(errors, []);
  assert.deepEqual(breaks.map((b) => b.position), ['pre', 'mid']);
});

test('editor validation blocks what the player would refuse', () => {
  let p = emptyPlan();
  p = addBreak(p, 'pre').plan;
  p = addBreak(p, 'overlay', 30).plan;
  p = addBreak(p, 'mid', 700).plan;
  p = addAd(p, 'pre1', { type: 'image', src: 'a.png', alt: '', duration: 40, skipAfter: null, clickUrl: 'javascript:x' });
  p = addAd(p, 'ovl1', { type: 'video', sources: [{ src: 'v.mp4' }] });
  const msgs = validatePlan(p, 600).map((x) => x.message).join('\n');
  assert.match(msgs, /alt text is required/);
  assert.match(msgs, /non-skippable ad can be at most 30 s/);
  assert.match(msgs, /click URL must be http or https/);
  assert.match(msgs, /overlays show images, GIFs or HTML/);
  assert.match(msgs, /break "mid1": add at least one ad/);
  const ok = addAd(addBreak(emptyPlan(), 'pre').plan, 'pre1', { type: 'image', src: 'a.png', alt: 'Sponsor', duration: 5 });
  assert.deepEqual(validatePlan(ok, 600), []);
});

test('history: undo, redo and the dirty flag', () => {
  const a = emptyPlan();
  const h = createHistory(a);
  const b = addBreak(a, 'pre').plan;
  h.set(b);
  assert.ok(h.dirty && h.canUndo && !h.canRedo);
  assert.equal(h.undo(), a);
  assert.ok(!h.dirty && h.canRedo);
  assert.equal(h.redo(), b);
  h.markSaved();
  assert.ok(!h.dirty);
});

test('player options: data attributes, with the inline JSON over them', () => {
  const inline = { textContent: '{"adPlan":{"type":"mudtail-ad-plan","version":1,"breaks":[]},"title":"From JSON"}' };
  const el = { dataset: { src: '/v.mp4', title: 'From data' }, querySelector: () => inline };
  const options = playerOptions(el);
  assert.equal(options.src, '/v.mp4');
  assert.equal(options.title, 'From JSON');
  assert.equal(options.autoplay, 'none');
  assert.equal(options.consent.ads, false);
  assert.equal(options.adPlan.type, 'mudtail-ad-plan');
  assert.equal(playerOptions({ dataset: { src: '/v.mp4' }, querySelector: () => null }).adPlan, undefined);
});

test('the server-written fallback video is removed once the player is there', () => {
  let removed = false;
  removeFallback({ querySelector: (s) => (s.includes('data-mud-fallback') ? { remove: () => { removed = true; } } : null) });
  assert.ok(removed);
});
