// MudTail Ads, DOM-free: the reader's newsletter sign-up, as far as ads are concerned.
//
// The sign-up pages (Module.Site's /newsletter pages) keep one record in the browser's localStorage, first-party:
//   mudtail.audience.v1 = { state: 'pending' | 'active', hash, wording, at }
// `hash` is the base64 SHA-256 of the normalised email, made in the browser; the email itself is never stored here, and
// no server of ours ever receives the hash. 'pending' = signed up, not yet confirmed (this device); 'active' = the
// reader confirmed the mail's link AND ticked the separate ad-ID box. Anything else, or any damage, reads as "no ID".
// The ads plugin only READS the record (here) and hands the hash to Prebid's uid2IdSystem when the visitor's TCF
// consent also allows it. An opt-out (the sign-up pages) deletes the record; `forgetUid2()` deletes what Prebid stored.

export const AUDIENCE_KEY = 'mudtail.audience.v1';
/** The name Prebid's userId module stores the UID2 token under (html5 storage also writes `<name>_exp` and `<name>_last`). */
export const UID2_STORAGE = 'mudtail_uid2';

const HASH = /^[A-Za-z0-9+/]{43}=$/;

/**
 * UID2's own normalisation of an email before hashing: trim and lower-case; for gmail.com and googlemail.com also drop the
 * dots and anything from "+" in the part before the "@". Returns null for something that is not one address.
 */
export function normalizeEmail(email) {
  const value = String(email ?? '').trim().toLowerCase();
  const at = value.lastIndexOf('@');
  if (at < 1 || at === value.length - 1 || /\s/.test(value) || value.indexOf('@') !== at) return null;
  let local = value.slice(0, at);
  const domain = value.slice(at + 1);
  if (domain === 'gmail.com' || domain === 'googlemail.com') local = local.split('+')[0].replaceAll('.', '');
  return local ? `${local}@${domain}` : null;
}

/** base64(SHA-256(normalised email)), the form uid2IdSystem takes as `emailHash`; null for a bad address. `subtle` is crypto.subtle. */
export async function hashEmail(email, subtle) {
  const normalized = normalizeEmail(email);
  if (!normalized) return null;
  const digest = new Uint8Array(await subtle.digest('SHA-256', new TextEncoder().encode(normalized)));
  let binary = '';
  for (const byte of digest) binary += String.fromCharCode(byte);
  return btoa(binary);
}

/** The stored record when it is whole, else null. Never throws (storage may be blocked or hold anything). */
export function readAudience(storage) {
  try {
    const record = JSON.parse(storage?.getItem(AUDIENCE_KEY) ?? 'null');
    if (record && (record.state === 'pending' || record.state === 'active') && typeof record.hash === 'string' && HASH.test(record.hash)) return record;
  } catch { /* unreadable: no ID */ }
  return null;
}

/** The hash to give UID2: only an 'active' record (confirmed, ad-ID consent given); pending or none → null. */
export function activeHash(storage) {
  const record = readAudience(storage);
  return record?.state === 'active' ? record.hash : null;
}

/** Opt-out, or consent no longer there: forgets the record and every UID2 value Prebid kept. Never throws. */
export function forgetUid2(storage) {
  for (const key of [AUDIENCE_KEY, UID2_STORAGE, `${UID2_STORAGE}_exp`, `${UID2_STORAGE}_last`]) {
    try { storage?.removeItem(key); } catch { /* blocked storage holds nothing of ours to clear */ }
  }
}

/**
 * Whether user IDs (SharedID, ID5, UID2) may be used on this page view: the TCF decision (../core/consent.js) is
 * personalised (purposes 1, 3 and 4 by consent) or there is no GDPR/CMP. Nothing else makes an identifier: not npa, not
 * limited, not an unanswered CMP.
 */
export function userIdsAllowed(decision) {
  return !decision || (decision.gdpr === false) || decision.mode === 'personalized' && decision.gdpr === true;
}

/** Whether the UID2 may be used: the page config names a UID2 setup, the reader has an active record, and userIdsAllowed. */
export function uid2Allowed(decision, uid2Config, storage) {
  return Boolean(uid2Config && activeHash(storage)) && userIdsAllowed(decision);
}

/** What Prebid keeps for the providers that need no sign-up, by provider name in prebid.userIds. */
const STORED_IDS = {
  sharedid: { cookies: ['_sharedid', '_sharedid_last', '_sharedid_cst'], keys: [] },
  id5: { cookies: [], keys: ['id5id', 'id5id_exp', 'id5id_last', 'id5id_cst'] },
};

/**
 * Consent no longer there: forgets what Prebid kept for the listed providers. Prebid puts a cookie on the widest domain
 * it may, so a cookie is expired on the host and on each parent domain. Never throws.
 */
export function forgetUserIds(userIds, { storage, doc, hostname = '' }) {
  const labels = hostname.split('.');
  const domains = ['', ...labels.slice(0, -1).map((_, i) => `; domain=${labels.slice(i).join('.')}`)];
  for (const { name } of userIds ?? []) {
    for (const key of STORED_IDS[name]?.keys ?? []) {
      try { storage?.removeItem(key); } catch { /* blocked storage holds nothing to clear */ }
    }
    for (const cookie of STORED_IDS[name]?.cookies ?? []) {
      for (const domain of domains) {
        try { doc.cookie = `${cookie}=; max-age=0; path=/${domain}`; } catch { /* cookies are blocked */ }
      }
    }
  }
}
