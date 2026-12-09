// MudTail Ads, DOM-free: what the visitor's TCF v2 consent allows Google (vendor 755) to serve.
// GPT reads the TC string itself and applies Google's policy; this decision only tells the page when the CMP has
// answered and which mode to expect, and asks for non-personalised ads explicitly when that is all that is allowed.
//
// Google's rules (EU User Consent Policy, TCF v2.2):
//   personalised      purpose 1 + 3 + 4 consent, purposes 2/7/9/10 consent or legitimate interest, vendor 755
//   non-personalised  purpose 1 consent, purposes 2/7/9/10 consent or legitimate interest, vendor 755
//   limited ads       anything less (no purpose 1, or no vendor 755): Google serves Limited Ads, no cookies
// Outside GDPR (gdprApplies false, or no CMP on the page) everything is allowed.

export const GOOGLE_VENDOR_ID = 755;
const BASIC_PURPOSES = [2, 7, 9, 10];

/** The TCF event states in which the CMP's answer is final for this page view. */
export const TCF_READY = Object.freeze(['tcloaded', 'useractioncomplete']);

const has = (map, id) => Boolean(map?.[id] ?? map?.[String(id)]);

/**
 * Turns a TCData object (from __tcfapi('addEventListener', 2, cb)) into
 *   { ready, gdpr, mode: 'personalized' | 'npa' | 'limited', npa }
 * `null`/`undefined` means "no CMP on the page": ready, not GDPR, personalised.
 */
export function consentDecision(tcData) {
  if (tcData == null) return { ready: true, gdpr: false, mode: 'personalized', npa: false };
  const ready = TCF_READY.includes(tcData.eventStatus) || tcData.gdprApplies === false;
  if (tcData.gdprApplies === false) return { ready, gdpr: false, mode: 'personalized', npa: false };

  const consents = tcData.purpose?.consents;
  const interests = tcData.purpose?.legitimateInterests;
  const vendor = has(tcData.vendor?.consents, GOOGLE_VENDOR_ID) || has(tcData.vendor?.legitimateInterests, GOOGLE_VENDOR_ID);
  const basic = BASIC_PURPOSES.every((p) => has(consents, p) || has(interests, p));
  const storage = has(consents, 1);

  let mode = 'limited';
  if (storage && vendor && basic) mode = has(consents, 3) && has(consents, 4) && has(tcData.vendor?.consents, GOOGLE_VENDOR_ID) ? 'personalized' : 'npa';
  return { ready, gdpr: true, mode, npa: mode !== 'personalized' };
}
