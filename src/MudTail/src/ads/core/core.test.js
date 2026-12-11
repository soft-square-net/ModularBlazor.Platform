import { test } from 'node:test';
import assert from 'node:assert/strict';
import { parseAdsConfig, adLabel, AdsConfigError, normalizeSize } from './config.js';
import { sizesAt, allSizes, sizeMapping, reserveHeight, anchorMaxHeight, anchorSizes, anchorApplies, lazyLoadOptions, isNearViewport } from './layout.js';
import { consentDecision } from './consent.js';

// The contract's sample (G1 plan, "The contract between the pieces").
const SAMPLE = {
  enabled: true,
  gpt: { networkCode: '1234567', lazy: { fetchMarginPercent: 200, renderMarginPercent: 100 } },
  cmp: { kind: 'google', publisherId: 'ca-pub-1' },
  label: { ar: 'إعلان', en: 'Advertisement' },
  targeting: { section: 'sports', lang: 'ar', post: 'abc123' },
  slots: [
    { id: 'top', type: 'top-banner', adUnit: '/1234567/site/sports/top',
      sizes: [{ minWidth: 0, sizes: [[320, 50], [320, 100]] }, { minWidth: 768, sizes: [[728, 90], [970, 90], [970, 250]] }],
      reserve: { mobile: 100, desktop: 250 } },
    { id: 'in-1', type: 'in-article', after: 3, adUnit: '/1234567/site/sports/in', sizes: [{ minWidth: 0, sizes: [[300, 250], 'fluid'] }] },
    { id: 'anchor', type: 'mobile-anchor', adUnit: '/1234567/site/sports/anchor', sizes: [{ minWidth: 0, sizes: [[320, 50], [320, 100], [300, 250]] }], closable: true },
  ],
};

test('the contract sample parses without errors', () => {
  const { config, errors } = parseAdsConfig(JSON.stringify(SAMPLE));
  assert.deepEqual(errors, []);
  assert.equal(config.enabled, true);
  assert.equal(config.gpt.networkCode, '1234567');
  assert.deepEqual(config.gpt.lazy, { fetchMarginPercent: 200, renderMarginPercent: 100, mobileScaling: 2 });
  assert.deepEqual(config.targeting, { section: ['sports'], lang: ['ar'], post: ['abc123'] });
  assert.deepEqual([...config.slots.keys()], ['top', 'in-1', 'anchor']);
  assert.equal(config.slots.get('in-1').after, 3);
  assert.equal(config.slots.get('anchor').closable, true);
  assert.equal(config.slots.get('top').closable, false);
  assert.deepEqual(config.cmp, { kind: 'google', publisherId: 'ca-pub-1' });
});

test('a bad slot is dropped with a reason; the others stay', () => {
  const { config, errors } = parseAdsConfig({
    ...SAMPLE,
    slots: [
      SAMPLE.slots[0],
      { id: 'x', type: 'popup', adUnit: '/1234567/a', sizes: [{ minWidth: 0, sizes: [[1, 1]] }] },
      { id: 'y', type: 'in-article', adUnit: 'not-a-path', sizes: [{ minWidth: 0, sizes: [[1, 1]] }] },
      { id: 'z', type: 'in-article', adUnit: '/1234567/z', sizes: [{ minWidth: 0, sizes: [['a', 2]] }] },
      { ...SAMPLE.slots[0] },
      { id: 'other', type: 'sidebar', adUnit: '/999/a', sizes: [{ minWidth: 0, sizes: [[300, 600]] }] },
    ],
  });
  assert.deepEqual([...config.slots.keys()], ['top', 'other']);
  assert.ok(errors.some((e) => e.includes('unknown type "popup"')));
  assert.ok(errors.some((e) => e.includes('adUnit must be a GAM path')));
  assert.ok(errors.some((e) => e.includes('no usable size')));
  assert.ok(errors.some((e) => e.includes('duplicate id')));
  assert.ok(errors.some((e) => e.includes('outside network 1234567')));
});

test('the kinds a design places itself, rail and between, are known slot types', () => {
  const slot = (id, type) => ({ id, type, adUnit: '/1234567/a', sizes: [{ minWidth: 0, sizes: [[300, 250]] }] });
  const { config, errors } = parseAdsConfig({ ...SAMPLE, slots: [slot('r', 'rail'), slot('b', 'between')] });
  assert.deepEqual([...config.slots.keys()], ['r', 'b']);
  assert.deepEqual(errors, []);
});

test('ads are off when disabled or when no slot is usable; non-objects throw', () => {
  assert.equal(parseAdsConfig({ ...SAMPLE, enabled: false }).config.enabled, false);
  assert.equal(parseAdsConfig({ enabled: true, slots: [] }).config.enabled, false);
  assert.throws(() => parseAdsConfig('{nope'), AdsConfigError);
  assert.throws(() => parseAdsConfig([]), AdsConfigError);
});

test('lazy margins are clamped and defaulted', () => {
  const { config } = parseAdsConfig({ ...SAMPLE, gpt: { lazy: { fetchMarginPercent: 5000, renderMarginPercent: 'x' } } });
  assert.deepEqual(lazyLoadOptions(config), { fetchMarginPercent: 1000, renderMarginPercent: 100, mobileScaling: 2 });
});

test('sizes', () => {
  assert.deepEqual(normalizeSize([300, 250]), [300, 250]);
  assert.equal(normalizeSize('fluid'), 'fluid');
  assert.equal(normalizeSize([0, 250]), null);
  const top = parseAdsConfig(SAMPLE).config.slots.get('top');
  assert.deepEqual(sizesAt(top, 375), [[320, 50], [320, 100]]);
  assert.deepEqual(sizesAt(top, 768), [[728, 90], [970, 90], [970, 250]]);
  assert.equal(allSizes(top).length, 5);
  assert.deepEqual(sizeMapping(top), [[[768, 0], [[728, 90], [970, 90], [970, 250]]], [[0, 0], [[320, 50], [320, 100]]]]);
  assert.deepEqual(sizeMapping(top, { maxHeight: 90 })[0][1], [[728, 90], [970, 90]]);
});

test('reserve heights: the config first, else the smallest size; nothing when no ad serves', () => {
  const { config } = parseAdsConfig(SAMPLE);
  assert.equal(reserveHeight(config.slots.get('top'), 375), 100);
  assert.equal(reserveHeight(config.slots.get('top'), 1280), 250);
  assert.equal(reserveHeight(config.slots.get('in-1'), 375), 250);
  const desktopOnly = parseAdsConfig({ enabled: true, slots: [{ id: 'd', type: 'sidebar', adUnit: '/1/d', sizes: [{ minWidth: 0, sizes: [] }, { minWidth: 1024, sizes: [[300, 600]] }] }] }).config.slots.get('d');
  assert.equal(reserveHeight(desktopOnly, 800), 0);
  assert.equal(reserveHeight(desktopOnly, 1200), 600);
});

test('the mobile anchor stays under 30 % of the screen and only on phones', () => {
  const anchor = parseAdsConfig(SAMPLE).config.slots.get('anchor');
  assert.equal(anchorMaxHeight(800), 240);
  assert.deepEqual(anchorSizes(anchor, 375, 800), [[320, 50], [320, 100]]);
  assert.deepEqual(anchorSizes(anchor, 375, 300), [[320, 50]]);
  assert.equal(anchorApplies(anchor, 375, 800), true);
  assert.equal(anchorApplies(anchor, 1024, 800), false);
  assert.equal(anchorApplies(anchor, 375, 150), false);
});

test('in view: within the margin of the viewport', () => {
  assert.equal(isNearViewport({ top: 900, bottom: 1150 }, 800, 0), false);
  assert.equal(isNearViewport({ top: 900, bottom: 1150 }, 800, 100), true);
  assert.equal(isNearViewport({ top: -1800, bottom: -1500 }, 800, 200), true);
  assert.equal(isNearViewport({ top: -1800, bottom: -1500 }, 800, 100), false);
});

test('labels follow the language, the config first', () => {
  const { config } = parseAdsConfig(SAMPLE);
  assert.equal(adLabel(config, 'ar-EG'), 'إعلان');
  assert.equal(adLabel(config, 'en'), 'Advertisement');
  assert.equal(adLabel({ label: {} }, 'ar', { ar: 'إعلان' }), 'إعلان');
  assert.equal(adLabel({ label: {} }, 'fr'), 'Advertisement');
});

const tc = (overrides = {}) => ({
  eventStatus: 'tcloaded', gdprApplies: true,
  purpose: { consents: { 1: true, 2: true, 3: true, 4: true, 7: true, 9: true, 10: true }, legitimateInterests: {} },
  vendor: { consents: { 755: true }, legitimateInterests: {} },
  ...overrides,
});

test('consent: no CMP or outside GDPR → personalised', () => {
  assert.deepEqual(consentDecision(null), { ready: true, gdpr: false, mode: 'personalized', npa: false });
  assert.deepEqual(consentDecision({ gdprApplies: false, eventStatus: 'cmpuishown' }), { ready: true, gdpr: false, mode: 'personalized', npa: false });
});

test('consent: full consent → personalised; the UI still open → not ready', () => {
  assert.deepEqual(consentDecision(tc()), { ready: true, gdpr: true, mode: 'personalized', npa: false });
  assert.equal(consentDecision(tc({ eventStatus: 'useractioncomplete' })).ready, true);
  assert.equal(consentDecision(tc({ eventStatus: 'cmpuishown' })).ready, false);
});

test('consent: no profiling purposes → non-personalised; legitimate interest counts for 2/7/9/10', () => {
  const d = consentDecision(tc({ purpose: { consents: { 1: true }, legitimateInterests: { 2: true, 7: true, 9: true, 10: true } } }));
  assert.equal(d.mode, 'npa');
  assert.equal(d.npa, true);
});

test('consent: no storage purpose or no Google vendor → limited ads', () => {
  assert.equal(consentDecision(tc({ purpose: { consents: { 2: true, 3: true, 4: true, 7: true, 9: true, 10: true } } })).mode, 'limited');
  assert.equal(consentDecision(tc({ vendor: { consents: {}, legitimateInterests: {} } })).mode, 'limited');
  assert.equal(consentDecision(tc({ purpose: { consents: { 1: true, 2: true, 3: true, 4: true } } })).mode, 'limited');
});
