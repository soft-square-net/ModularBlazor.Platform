// The configured Prebid Server timeout reaches the server request: runs the checked-in Prebid.js build (the file pages
// load) with the pbjs config MudTail builds from a page config, and reads `tmax` from the request it would send.

import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import vm from 'node:vm';
import { parseAdsConfig } from '../core/config.js';
import { buildAdUnit, buildPbjsConfig } from './core/adunits.js';

const BUILD = readFileSync(new URL('../../../../../modules/client/UI.MudTail/wwwroot/js/plugins/mudtail.prebid.js', import.meta.url), 'utf8');

/** Just enough of a browser for Prebid to run an auction; `sent` collects the bodies it posts to Prebid Server. */
function fakeBrowser(sent) {
  const element = () => {
    const node = { style: {}, children: [], setAttribute() {}, getAttribute: () => null, addEventListener() {}, removeEventListener() {}, appendChild() {}, insertBefore() {}, remove() {} };
    node.getElementsByTagName = () => [];
    node.querySelector = () => null;
    node.querySelectorAll = () => [];
    return node;
  };
  const document = Object.assign(element(), {
    cookie: '', referrer: '', readyState: 'complete', visibilityState: 'visible', hidden: false,
    documentElement: element(), body: element(), head: element(),
    createElement: element, getElementById: () => null, getElementsByTagName: () => [],
  });
  const storage = () => { const map = new Map(); return { getItem: (k) => map.get(k) ?? null, setItem: (k, v) => map.set(k, String(v)), removeItem: (k) => map.delete(k) }; };
  const location = new URL('https://site.example.com/news/1');
  const win = {
    document, location, localStorage: storage(), sessionStorage: storage(),
    navigator: { userAgent: 'node', language: 'en', languages: ['en'], cookieEnabled: false, sendBeacon: () => true },
    frames: {}, screen: { width: 1200, height: 800 }, innerWidth: 1200, innerHeight: 800,
    addEventListener() {}, removeEventListener() {}, postMessage() {}, matchMedia: () => ({ matches: false, addEventListener() {} }),
    setTimeout, clearTimeout, setInterval, clearInterval, queueMicrotask, performance,
    console, URL, URLSearchParams, AbortController, TextEncoder, TextDecoder, Headers, Request, Response, crypto: globalThis.crypto,
    DOMException,
    fetch: async (input, init) => {
      const request = new Request(input, init);
      if (request.url.endsWith('/openrtb2/auction')) sent.push(await request.json());
      return new Response('{}', { status: 200, headers: { 'content-type': 'application/json' } });
    },
    // the auction request goes through fetch; other modules (floors, currency) may use XHR
    XMLHttpRequest: class {
      static DONE = 4;
      readyState = 0; status = 0; responseText = ''; response = ''; statusText = '';
      open(method, url) { this.url = String(url); this.readyState = 1; }
      setRequestHeader() {}
      getResponseHeader() { return null; }
      getAllResponseHeaders() { return ''; }
      abort() {}
      send() {
        setTimeout(() => { Object.assign(this, { readyState: 4, status: 200, statusText: 'OK', responseText: '{}', response: '{}' }); this.onreadystatechange?.(); this.onload?.(); });
      }
    },
  };
  win.window = win.self = win.top = win.parent = win.globalThis = win;
  return win;
}

/** One auction for the top banner with this page config's `prebid` block; returns the Prebid Server request. */
async function serverRequest(timeouts) {
  const { config } = parseAdsConfig({
    enabled: true, gpt: { networkCode: '1' },
    slots: [{ id: 'top', type: 'top-banner', adUnit: '/1/site/top', sizes: [{ minWidth: 0, sizes: [[728, 90]] }] }],
    prebid: { enabled: true, failsafeMs: 3000, pbsUrl: 'https://pbs.example.com', accountId: 'ads', bidders: [{ code: 'fakessp', mode: 'server', params: { 'top-banner': { placementId: 't1' } } }], ...timeouts },
  });
  const sent = [];
  const win = fakeBrowser(sent);
  const context = vm.createContext(win);
  vm.runInContext(BUILD, context);
  win.pbjs.processQueue?.();
  win.pbjs.setConfig(buildPbjsConfig(config.prebid, null));
  const unit = buildAdUnit(config.slots.get('top'), 'top', config.prebid, { width: 1200 });
  await new Promise((resolve) => win.pbjs.requestBids({ adUnits: [unit], timeout: config.prebid.timeoutMs, bidsBackHandler: resolve }));
  assert.equal(sent.length, 1, 'one request to Prebid Server');
  return sent[0];
}

test("the page config's pbsTimeoutMs is the Prebid Server request's tmax", async () => {
  assert.equal((await serverRequest({ timeoutMs: 900, pbsTimeoutMs: 420 })).tmax, 420);
});

test('without it, tmax is 80% of the bidder timeout; it is never above the bidder timeout', async () => {
  assert.equal((await serverRequest({ timeoutMs: 900 })).tmax, 720);
  assert.equal((await serverRequest({ timeoutMs: 900, pbsTimeoutMs: 4000 })).tmax, 900);
});
