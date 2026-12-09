import { test } from 'node:test';
import assert from 'node:assert/strict';
import { webcrypto } from 'node:crypto';
import { AUDIENCE_KEY, UID2_STORAGE, activeHash, forgetUid2, hashEmail, normalizeEmail, readAudience, uid2Allowed } from './audience.js';
import { parseUid2 } from './config.js';

const HASH = 'tMmiiTI7IaAcPpQPFQ65uMVCWH8av9jw4cwf/F5HVRQ='; // the UID2 documentation's example: SHA-256 base64 of "user@example.com"
const memory = (seed = {}) => {
  const data = new Map(Object.entries(seed));
  return { getItem: (k) => data.get(k) ?? null, setItem: (k, v) => data.set(k, v), removeItem: (k) => data.delete(k), data };
};
const record = (state, hash = HASH) => JSON.stringify({ state, hash, wording: 'v1', at: 1 });

test('normalisation: trim and lower-case; gmail loses dots and the +tag, other domains keep them', () => {
  assert.equal(normalizeEmail('  User@Example.COM '), 'user@example.com');
  assert.equal(normalizeEmail('Jane.Doe+news@Gmail.com'), 'janedoe@gmail.com');
  assert.equal(normalizeEmail('a.b+c@googlemail.com'), 'ab@googlemail.com');
  assert.equal(normalizeEmail('a.b+c@example.com'), 'a.b+c@example.com');
  for (const bad of ['', null, undefined, 'x', '@x.com', 'x@', 'a b@x.com', 'a@b@c.com', '+@gmail.com']) assert.equal(normalizeEmail(bad), null, String(bad));
});

test('the hash is the UID2 documentation example and is the same for any spelling of the address', async () => {
  assert.equal(await hashEmail('user@example.com', webcrypto.subtle), HASH);
  assert.equal(await hashEmail(' USER@example.com', webcrypto.subtle), HASH);
  assert.equal(await hashEmail('not an email', webcrypto.subtle), null);
});

test('only an active, well-formed record gives a hash', () => {
  assert.equal(activeHash(memory({ [AUDIENCE_KEY]: record('active') })), HASH);
  assert.equal(activeHash(memory({ [AUDIENCE_KEY]: record('pending') })), null);
  assert.equal(readAudience(memory({ [AUDIENCE_KEY]: record('pending') })).state, 'pending');
  for (const bad of ['', 'null', '{', '{"state":"active"}', record('active', 'user@example.com'), record('other'), '[]']) assert.equal(activeHash(memory({ [AUDIENCE_KEY]: bad })), null, bad);
  assert.equal(activeHash(null), null);
  assert.equal(activeHash({ getItem() { throw new Error('blocked'); } }), null);
});

test('forgetting removes the record and Prebid\'s UID2 values, and survives blocked storage', () => {
  const s = memory({ [AUDIENCE_KEY]: record('active'), [UID2_STORAGE]: 'tok', [`${UID2_STORAGE}_exp`]: 'x', [`${UID2_STORAGE}_last`]: 'y', other: 'keep' });
  forgetUid2(s);
  assert.deepEqual([...s.data.keys()], ['other']);
  forgetUid2({ removeItem() { throw new Error('blocked'); } });
  forgetUid2(null);
});

const UID2 = { serverPublicKey: 'UID2-X-L-' + 'a'.repeat(30), subscriptionId: 'sub_1', baseUrl: null };
const active = memory({ [AUDIENCE_KEY]: record('active') });

test('UID2 needs the config, an active record and personalised consent (or no GDPR/CMP)', () => {
  assert.equal(uid2Allowed({ gdpr: true, mode: 'personalized' }, UID2, active), true);
  assert.equal(uid2Allowed(null, UID2, active), true, 'no CMP on the page');
  assert.equal(uid2Allowed({ gdpr: false, mode: 'personalized' }, UID2, active), true);
  assert.equal(uid2Allowed({ gdpr: true, mode: 'npa' }, UID2, active), false);
  assert.equal(uid2Allowed({ gdpr: true, mode: 'limited' }, UID2, active), false);
  assert.equal(uid2Allowed({ gdpr: null, mode: 'personalized' }, UID2, active), false, 'the CMP never answered');
  assert.equal(uid2Allowed({ gdpr: true, mode: 'personalized' }, null, active), false, 'no UID2 setup');
  assert.equal(uid2Allowed({ gdpr: true, mode: 'personalized' }, UID2, memory({ [AUDIENCE_KEY]: record('pending') })), false);
  assert.equal(uid2Allowed({ gdpr: true, mode: 'personalized' }, UID2, memory()), false);
});

test('prebid.uid2 parses, and anything incomplete leaves UID2 off with a note', () => {
  const errors = [];
  assert.deepEqual(parseUid2({ ...UID2, baseUrl: 'https://op.example.com/' }, errors), { ...UID2, baseUrl: 'https://op.example.com' });
  assert.deepEqual(errors, []);
  assert.equal(parseUid2(undefined, errors), null);
  assert.equal(errors.length, 0);
  for (const bad of [{}, 'x', { serverPublicKey: 'nope', subscriptionId: 'sub_1' }, { serverPublicKey: UID2.serverPublicKey }, { ...UID2, subscriptionId: 'a b' }]) assert.equal(parseUid2(bad, errors), null);
  assert.equal(errors.length, 5);
  const e2 = [];
  assert.equal(parseUid2({ ...UID2, baseUrl: 'http://op.example.com' }, e2).baseUrl, null);
  assert.equal(e2.length, 1);
});
