// MudTail Ads: waits for the visitor's consent through the IAB TCF v2 API (__tcfapi) that the CMP puts on the page
// (Google's own CMP, or any certified one). It never blocks the page: only the ads wait, and only until the CMP has
// answered. No CMP on the page → no wait.

import { consentDecision } from './core/consent.js';

/**
 * Resolves with consentDecision(…) once the CMP's answer is final for this page view ('tcloaded' or
 * 'useractioncomplete'), or at once outside a GDPR scope.
 *   expectCmp  the config names a CMP: wait up to `timeout` ms for its __tcfapi to appear (it loads async)
 * When the CMP never appears or fails, it resolves with non-personalised ads, so a broken CMP costs revenue,
 * not compliance.
 */
export function waitForConsent({ win = window, expectCmp = false, timeout = 4000 } = {}) {
  const fallback = { ready: false, gdpr: null, mode: 'npa', npa: true };
  return new Promise((resolve) => {
    const listen = () => {
      let done = false;
      try {
        win.__tcfapi('addEventListener', 2, (tcData, success) => {
          if (done) return;
          if (!success) { done = true; resolve(fallback); return; }
          const decision = consentDecision(tcData);
          if (!decision.ready) return; // the consent UI is open: wait for the visitor
          done = true;
          if (tcData.listenerId != null) {
            try { win.__tcfapi('removeEventListener', 2, () => {}, tcData.listenerId); } catch { /* the CMP may not support it */ }
          }
          resolve(decision);
        });
      } catch {
        resolve(fallback);
      }
    };

    if (typeof win.__tcfapi === 'function') { listen(); return; }
    if (!expectCmp) { resolve(consentDecision(null)); return; }

    const started = Date.now();
    const timer = win.setInterval(() => {
      if (typeof win.__tcfapi === 'function') { win.clearInterval(timer); listen(); }
      else if (Date.now() - started >= timeout) { win.clearInterval(timer); resolve(fallback); }
    }, 100);
  });
}
