import { test } from 'node:test';
import assert from 'node:assert/strict';
import { parseOffset, resolvePlan, createScheduler, DEFAULT_POLICY } from './ad-schedule.js';

const ad = [{ type: 'image', src: '/ads/a.png' }];
const plan = {
  breaks: [
    { id: 'post', offset: 'end', ads: ad },
    { id: 'pre', offset: 'start', ads: ad },
    { id: 'm1', offset: 60, ads: ad },
    { id: 'm2', offset: '50%', ads: ad },
    { id: 'm3', offset: '02:30', ads: ad },
    { id: 'o1', offset: 20, kind: 'overlay', duration: 10, ads: ad },
  ],
};

test('parseOffset reads start, end, seconds, clocks and percentages', () => {
  assert.equal(parseOffset('start'), 'start');
  assert.equal(parseOffset(0), 'start');
  assert.equal(parseOffset('end'), 'end');
  assert.equal(parseOffset(95), 95);
  assert.equal(parseOffset('95'), 95);
  assert.equal(parseOffset('01:35'), 95);
  assert.equal(parseOffset('1:00:05.5'), 3605.5);
  assert.equal(parseOffset('25%', 200), 50);
  assert.equal(parseOffset('25%'), null); // duration not known yet
  assert.equal(parseOffset('100%', 200), 'end');
  assert.equal(parseOffset('soon'), undefined);
  assert.equal(parseOffset(-3), undefined);
});

test('resolvePlan sorts breaks and names their position', () => {
  const { breaks, errors } = resolvePlan(plan, 200);
  assert.deepEqual(errors, []);
  assert.deepEqual(breaks.map((b) => `${b.id}:${b.position}@${b.at}`), ['pre:pre@0', 'o1:mid@20', 'm1:mid@60', 'm2:mid@100', 'm3:mid@150', 'post:post@200']);
});

test('resolvePlan reports bad breaks and keeps the good ones', () => {
  const { breaks, errors, pending } = resolvePlan({
    breaks: [
      { id: 'a', offset: 10, ads: [] },
      { id: 'b', offset: 'soon', ads: ad },
      { id: 'c', offset: 'start', kind: 'overlay', ads: ad },
      { id: 'd', offset: 500, ads: ad },
      { id: 'e', offset: 10, ads: ad },
      { id: 'e', offset: 20, ads: ad },
      { id: 'f', offset: '10%', ads: ad },
    ],
  }, 300);
  assert.deepEqual(breaks.map((b) => b.id), ['e', 'f']);
  assert.equal(errors.length, 5);
  assert.deepEqual(pending, []);
});

test('percentages wait for the duration; live streams have no post-roll', () => {
  const live = resolvePlan(plan, Infinity);
  assert.deepEqual(live.pending, ['m2']);
  assert.ok(live.errors.some((e) => e.includes('post-roll')));
  const s = createScheduler(plan);
  assert.ok(!s.breaks.some((b) => b.id === 'm2'));
  s.setDuration(200);
  assert.ok(s.breaks.some((b) => b.id === 'm2' && b.at === 100));
});

test('normal playback: pre-roll once, each mid-roll once, post-roll at the end', () => {
  const s = createScheduler(plan, { duration: 200, minGap: 0 });
  assert.deepEqual(s.start().map((b) => b.id), ['pre']);
  assert.deepEqual(s.start(), []);
  s.played('pre');
  const due = [];
  for (let t = 0; t <= 200; t += 0.25) for (const b of s.update(t).linear) { due.push(b.id); s.played(b.id); }
  assert.deepEqual(due, ['m1', 'm2', 'm3']);
  assert.deepEqual(s.ended().map((b) => b.id), ['post']);
});

test('seeking forward over mid-rolls plays only the last by default', () => {
  const s = createScheduler(plan, { duration: 200, minGap: 0 });
  s.update(10);
  assert.deepEqual(s.update(160, { seeking: true }).linear.map((b) => b.id), ['m3']);
  assert.ok(s.isDone('m1') && s.isDone('m2'));
  s.played('m3');
  assert.deepEqual(s.update(30, { seeking: true }).linear, []); // going back does not replay
  assert.deepEqual(s.update(170).linear, []);
});

test('seek policies all and none', () => {
  const all = createScheduler(plan, { duration: 200, seek: 'all', minGap: 0 });
  assert.deepEqual(all.update(160, { seeking: true }).linear.map((b) => b.id), ['m1', 'm2', 'm3']);
  const none = createScheduler(plan, { duration: 200, seek: 'none', minGap: 0 });
  assert.deepEqual(none.update(160, { seeking: true }).linear, []);
  assert.deepEqual(none.update(165).linear, []);
});

test('minGap drops a break too close to the previous one', () => {
  const s = createScheduler({ breaks: [{ id: 'a', offset: 60, ads: ad }, { id: 'b', offset: 70, ads: ad }, { id: 'c', offset: 200, ads: ad }] }, { duration: 300, minGap: 60, seek: 'all' });
  assert.deepEqual(s.update(250, { seeking: true }).linear.map((b) => b.id), ['a', 'c']);
});

test('overlays turn on inside their window and off after it, or when closed', () => {
  const s = createScheduler(plan, { duration: 200, minGap: 0 });
  assert.deepEqual(s.update(19).overlaysOn, []);
  assert.deepEqual(s.update(21).overlaysOn.map((b) => b.id), ['o1']);
  assert.deepEqual(s.update(25).overlaysOn, []);
  assert.deepEqual(s.update(31).overlaysOff, ['o1']);
  const t = createScheduler(plan, { duration: 200, minGap: 0 });
  t.update(21);
  assert.deepEqual(t.played('o1'), ['o1']); // the viewer closed it
  assert.deepEqual(t.update(22).overlaysOn, []);
});

test('the gap between breaks comes from the plan policy, defaulting to 2 minutes', () => {
  const breaks = [{ id: 'a', offset: 60, ads: ad }, { id: 'b', offset: 150, ads: ad }, { id: 'c', offset: 200, ads: ad }];
  const byDefault = createScheduler({ breaks }, { duration: 300, seek: 'all' });
  assert.equal(DEFAULT_POLICY.minGap, 120);
  assert.equal(byDefault.policy.minGap, 120);
  assert.deepEqual(byDefault.update(250, { seeking: true }).linear.map((x) => x.id), ['a', 'c']);
  const fromPlan = createScheduler({ breaks, policy: { minGap: 30, seek: 'all' } }, { duration: 300 });
  assert.deepEqual(fromPlan.update(250, { seeking: true }).linear.map((x) => x.id), ['a', 'b', 'c']);
  assert.equal(fromPlan.policy.skipAfter, 5); // unspecified keys keep their defaults
  const option = createScheduler({ breaks, policy: { minGap: 30 } }, { duration: 300, minGap: 500, seek: 'all' });
  assert.deepEqual(option.update(250, { seeking: true }).linear.map((x) => x.id), ['a']);
});
