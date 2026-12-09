import { test } from 'node:test';
import assert from 'node:assert/strict';
import ads from './plugin.js';
import { ADS_CSS } from './styles.js';
import { ADS_EN, ADS_AR } from './messages.js';

test('the plugin adds the ad-slot behaviour, its styles and Arabic texts', () => {
  assert.equal(ads.name, 'ads');
  assert.deepEqual(Object.keys(ads.behaviors), ['ad-slot']);
  assert.equal(ads.styles, ADS_CSS);
  assert.equal(ads.messages.ar['ads.label'], 'إعلان');
  assert.deepEqual(Object.keys(ADS_AR).sort(), Object.keys(ADS_EN).sort());
});

test('the slot styles use logical properties only, so RTL needs nothing extra', () => {
  assert.doesNotMatch(ADS_CSS, /(^|[\s;{-])(left|right|margin-left|margin-right|padding-left|padding-right)\s*:/m);
  assert.match(ADS_CSS, /inset-inline-end/);
  assert.match(ADS_CSS, /max-block-size: 30vh/);
});
