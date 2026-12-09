import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createGptService } from './gpt.js';

function fakeWin({ setConfig = true } = {}) {
  const calls = [];
  const pubads = {
    enableLazyLoad: () => {}, setTargeting: () => {}, collapseEmptyDivs: () => {}, addEventListener: () => {},
    setPrivacySettings: () => {}, setForceSafeFrame: (v) => calls.push(['setForceSafeFrame', v]),
  };
  const slot = { defineSizeMapping: () => {}, setTargeting: () => {}, addService: () => {}, getSlotElementId: () => 'a' };
  const googletag = {
    cmd: { push: (fn) => fn() },
    pubads: () => pubads,
    enableServices: () => calls.push(['enableServices']),
    defineSlot: () => { calls.push(['defineSlot']); return slot; },
    sizeMapping: () => ({ addSize() { return this; }, build: () => [] }),
    display: () => {},
  };
  if (setConfig) googletag.setConfig = (c) => calls.push(['setConfig', c]);
  return { win: { googletag }, calls };
}

test('SafeFrame is forced once, before the first slot is defined', () => {
  const { win, calls } = fakeWin();
  const gpt = createGptService({ win, onSlotEvent: () => {} });
  gpt.define({ elementId: 'a', adUnit: '/1/x', sizes: [[300, 250]], mapping: [] }, () => {});
  gpt.start({ targeting: {} }, null, {});
  gpt.define({ elementId: 'b', adUnit: '/1/y', sizes: [[300, 250]], mapping: [] }, () => {});
  assert.deepEqual(calls[0], ['setConfig', { safeFrame: { forceSafeFrame: true } }]);
  assert.equal(calls.filter(([n]) => n === 'setConfig').length, 1);
});

test('an older GPT without setConfig uses pubads().setForceSafeFrame', () => {
  const { win, calls } = fakeWin({ setConfig: false });
  createGptService({ win, onSlotEvent: () => {} }).start({ targeting: {} }, null, {});
  assert.deepEqual(calls[0], ['setForceSafeFrame', true]);
});
