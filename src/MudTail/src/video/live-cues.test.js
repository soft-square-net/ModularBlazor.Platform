import { test } from 'node:test';
import assert from 'node:assert/strict';
import { parseAttributes, cueFromPlaylistLine, fitPod, liveBreak } from './live-cues.js';

const T0 = Date.parse('2026-12-09T18:00:00Z');

test('parseAttributes reads quoted and plain values', () => {
  assert.deepEqual(parseAttributes('ID="b1",START-DATE="2026-12-09T18:00:00Z",PLANNED-DURATION=90,SCTE35-OUT=0xFC30'), {
    ID: 'b1', 'START-DATE': '2026-12-09T18:00:00Z', 'PLANNED-DURATION': '90', 'SCTE35-OUT': '0xFC30',
  });
});

test('EXT-X-DATERANGE with SCTE35-OUT is a cue, SCTE35-IN ends it', () => {
  const cue = cueFromPlaylistLine('#EXT-X-DATERANGE:ID="b1",START-DATE="2026-12-09T18:00:00Z",PLANNED-DURATION=90,SCTE35-OUT=0xFC30');
  assert.deepEqual(cue, { id: 'b1', start: T0, duration: 90, source: 'daterange' });
  assert.deepEqual(cueFromPlaylistLine('#EXT-X-DATERANGE:ID="b1",START-DATE="2026-12-09T18:01:30Z",SCTE35-IN=0xFC30'), { end: 'b1', at: T0 + 90000 });
});

test('other DATERANGEs and bad ones are ignored', () => {
  assert.equal(cueFromPlaylistLine('#EXT-X-DATERANGE:ID="chapter",START-DATE="2026-12-09T18:00:00Z",DURATION=60'), null);
  assert.equal(cueFromPlaylistLine('#EXT-X-DATERANGE:ID="b2",START-DATE="nope",DURATION=60,SCTE35-OUT=0x1'), null);
  assert.equal(cueFromPlaylistLine('#EXT-X-DATERANGE:ID="b3",START-DATE="2026-12-09T18:00:00Z",SCTE35-OUT=0x1'), null); // no duration
  assert.equal(cueFromPlaylistLine('#EXTINF:6.0,'), null);
});

test('EXT-X-CUE-OUT and CUE-IN use the stream clock', () => {
  assert.deepEqual(cueFromPlaylistLine('#EXT-X-CUE-OUT:60', { now: T0 }), { id: `cue-${T0}`, start: T0, duration: 60, source: 'cue-out' });
  assert.deepEqual(cueFromPlaylistLine('#EXT-X-CUE-OUT:DURATION=30.5', { now: T0 }).duration, 30.5);
  assert.equal(cueFromPlaylistLine('#EXT-X-CUE-OUT:60'), null); // no clock yet
  assert.deepEqual(cueFromPlaylistLine('#EXT-X-CUE-IN', { now: T0 }), { end: '*', at: T0 });
});

test('fitPod keeps the order, skips ads that do not fit, and leaves the rest to the slate', () => {
  const ads = [{ id: 'a', duration: 30 }, { id: 'b', duration: 45 }, { id: 'c', duration: 15 }, { id: 'd' }];
  const pod = fitPod(ads, 60);
  assert.deepEqual(pod.ads.map((x) => x.id), ['a', 'c']);
  assert.equal(pod.used, 45);
  assert.equal(pod.slate, 15);
  assert.deepEqual(fitPod(ads, 60, { minSlate: 20 }).ads.map((x) => x.id), ['a']);
  assert.deepEqual(fitPod([], 30), { ads: [], used: 0, slate: 30 });
});

test('liveBreak fills only the remaining time for a viewer who joins late', () => {
  const cue = { id: 'b1', start: T0, duration: 90 };
  const ads = [{ id: 'a', duration: 30 }, { id: 'b', duration: 30 }, { id: 'c', duration: 30 }];
  assert.deepEqual(liveBreak(cue, T0, ads).ads.map((x) => x.id), ['a', 'b', 'c']);
  const late = liveBreak(cue, T0 + 40_000, ads);
  assert.equal(late.remaining, 50);
  assert.deepEqual(late.ads.map((x) => x.id), ['a']);
  assert.equal(late.slate, 20);
  assert.equal(late.endsAt, T0 + 90_000);
  assert.equal(liveBreak(cue, T0 + 87_000, ads), null); // under 5 s left
  assert.equal(liveBreak(cue, T0 + 120_000, ads), null); // over
});
