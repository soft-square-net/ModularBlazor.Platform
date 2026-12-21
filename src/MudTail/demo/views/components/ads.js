// Components ▸ Plugins ▸ Ads: the Google Ad Manager plugin. The slots ask Google's public GPT test network
// (/6355419/…), so real test creatives render here without an Ad Manager account.
import { use, hasPlugin, getPlugin } from 'mudtail';
import ads from 'mudtail/ads';
import { componentPage, esc } from './page.js';

const PUBLISHER_ID = 'pub-7445302147671862'; // the AdSense publisher (a public id: it is also in ads.txt)

// The page config, as the Ads Server sends it (GET /api/ads/public/page) and Module.Site embeds it.
const CONFIG = {
  enabled: true,
  gpt: { networkCode: '6355419', lazy: { fetchMarginPercent: 200, renderMarginPercent: 100 } },
  // Google's consent tool for this AdSense publisher: the plugin waits for its TCF API (the demo answers it with a stub, see below)
  cmp: { kind: 'google', publisherId: PUBLISHER_ID },
  label: { ar: 'إعلان', en: 'Advertisement' },
  targeting: { section: 'travel', lang: 'en', post: 'demo' },
  slots: [
    { id: 'demo-top', type: 'top-banner', adUnit: '/6355419/Travel/Europe',
      sizes: [{ minWidth: 0, sizes: [[300, 50], [320, 50]] }, { minWidth: 768, sizes: [[728, 90]] }], reserve: { mobile: 50, desktop: 90 } },
    { id: 'demo-in', type: 'in-article', after: 2, adUnit: '/6355419/Travel/Europe/France/Paris', sizes: [{ minWidth: 0, sizes: [[300, 250]] }] },
    { id: 'demo-top-rtl', type: 'top-banner', adUnit: '/6355419/Travel/Europe',
      sizes: [{ minWidth: 0, sizes: [[300, 50], [320, 50]] }, { minWidth: 768, sizes: [[728, 90]] }], reserve: { mobile: 50, desktop: 90 } },
    { id: 'demo-in-rtl', type: 'in-article', after: 2, adUnit: '/6355419/Travel/Europe/France/Paris', sizes: [{ minWidth: 0, sizes: [[300, 250]] }] },
    // A unit with no line items: GPT answers "empty", the slot collapses and gives its room back.
    { id: 'demo-empty', type: 'in-article', adUnit: '/6355419/MudTail/NoFill', sizes: [{ minWidth: 0, sizes: [[300, 250]] }] },
    { id: 'demo-anchor', type: 'mobile-anchor', adUnit: '/6355419/Travel/Europe/France/Paris', sizes: [{ minWidth: 0, sizes: [[320, 50], [300, 50]] }], closable: true },
  ],
};

// Header bidding (Prebid). The real build (mudtail.prebid.js, built by npm run build:prebid) needs a signed SSP, so
// this page loads a small stand-in that behaves like pbjs for the calls the plugin makes: it answers after a short
// delay with one fake bid per bidder and puts hb_pb / hb_bidder on the GPT slot, as Prebid's own
// setTargetingForGPTAsync does. Google's test network has no Prebid line items, so the creative itself does not change.
CONFIG.prebid = {
  enabled: true, timeoutMs: 800, failsafeMs: 1500, currency: 'USD',
  priceGranularity: { buckets: [{ max: 5, increment: 0.05 }, { max: 20, increment: 0.5 }] },
  bidders: [{ code: 'fakessp', mode: 'browser', params: { 'top-banner': { placement: 'demo' }, 'in-article': { placement: 'demo' } } }],
};

const STUB = `(() => {
  const pbjs = window.pbjs;
  const bids = {};
  pbjs.setConfig = (c) => { pbjs.config = c; };
  pbjs.onEvent = () => {};
  pbjs.requestBids = ({ adUnits, timeout, bidsBackHandler }) => {
    const delay = window.__mudDemoPrebidDelay ?? 250; // set it above failsafeMs to watch the failsafe
    setTimeout(() => {
      for (const u of adUnits) bids[u.code] = { cpm: 1.2, bidder: u.bids[0].bidder, size: u.mediaTypes.banner.sizes[0].join('x') };
      bidsBackHandler();
    }, Math.min(delay, 60000));
  };
  pbjs.setTargetingForGPTAsync = (codes) => window.googletag.cmd.push(() => {
    for (const slot of window.googletag.pubads().getSlots()) {
      const b = bids[slot.getSlotElementId()];
      if (!b || !codes.includes(slot.getSlotElementId())) continue;
      slot.setTargeting('hb_pb', '1.20'); slot.setTargeting('hb_bidder', b.bidder); slot.setTargeting('hb_size', b.size);
    }
  });
  while (pbjs.que.length) pbjs.que.shift()();
  pbjs.que.push = (fn) => fn();
})();`;

// Demo only: a stand-in for the page's consent tool, so the Prebid example runs here. Google's real CMP (Funding Choices,
// for the publisher below) shows nothing and exposes no __tcfapi on localhost, and without a consent answer the plugin
// (rightly) serves Google only and leaves Prebid off. This stub answers "GDPR does not apply" like a CMP would outside the
// EU. A real page loads its CMP tag instead (Module.Site does), and never ships a stub.
function installDemoConsent() {
  if (typeof window.__tcfapi === 'function') return;
  const data = { tcString: '', gdprApplies: false, eventStatus: 'tcloaded', cmpStatus: 'loaded', listenerId: 1, purpose: { consents: {}, legitimateInterests: {} }, vendor: { consents: {}, legitimateInterests: {} } };
  window.__tcfapi = (command, _version, callback) => {
    if (command === 'ping') callback({ gdprApplies: false, cmpLoaded: true, cmpStatus: 'loaded', displayStatus: 'hidden', apiVersion: '2.2' }, true);
    else if (command === 'addEventListener' || command === 'getTCData') callback(data, true);
    else if (command === 'removeEventListener') callback(true, true);
  };
}

const ensure = () => {
  if (hasPlugin('ads')) return;
  installDemoConsent();
  const prebidUrl = URL.createObjectURL(new Blob([STUB], { type: 'text/javascript' }));
  use(ads, { config: CONFIG, prebidUrl });
};

const PARAS_EN = [
  'The old harbour wakes before the city does: fishing boats unload at first light and the cafés along the quay open their shutters one by one.',
  'By noon the market streets are full. Spice sellers call out their prices, and the smell of fresh bread drifts from the bakeries behind the mosque.',
  'In the evening the promenade fills with families walking by the sea, and the lighthouse turns its slow beam across the water.',
];
const PARAS_AR = [
  'يستيقظ الميناء القديم قبل المدينة: تفرغ قوارب الصيد حمولتها مع أول ضوء، وتفتح المقاهي على الرصيف أبوابها واحدًا تلو الآخر.',
  'وعند الظهيرة تمتلئ شوارع السوق. ينادي باعة التوابل بأسعارهم، وتفوح رائحة الخبز الطازج من المخابز خلف المسجد.',
  'وفي المساء يمتلئ الكورنيش بالعائلات التي تمشي بمحاذاة البحر، ويدير المنار شعاعه البطيء فوق الماء.',
];

const slot = (id) => `<div class="mud-ad" data-mud="ad-slot" data-ad-id="${id}"></div>`;

const article = ({ title, paras, top, inArticle }) => `
  <article class="max-w-3xl rounded-mud border border-line bg-surface p-4">
    <h3 class="text-xl font-bold">${esc(title)}</h3>
    ${slot(top)}
    ${paras.map((p, i) => `<p class="my-3 leading-relaxed">${esc(p)}</p>${i === 1 ? slot(inArticle) : ''}`).join('')}
  </article>`;

/** The hb_* key-values on the GPT slot at the moment it is requested (what a Prebid line item would match). */
function requestedKeyValues(elementId) {
  const slot = window.googletag?.pubads?.().getSlots().find((s) => s.getSlotElementId() === elementId);
  const map = slot?.getTargetingMap?.() ?? {};
  const hb = Object.entries(map).filter(([k]) => k.startsWith('hb_')).map(([k, v]) => `${k}=${v}`);
  return hb.length ? ` [${hb.join(' ')}]` : '';
}

/** Writes the slots' events under the example. */
function withLog(el) {
  const log = document.createElement('ol');
  log.className = 'cp-tree-log text-xs';
  log.setAttribute('role', 'status');
  const write = (e) => {
    const li = document.createElement('li');
    const size = e.detail.size ? ` ${e.detail.size.join('×')}` : '';
    const kv = e.type === 'ad:requested' ? requestedKeyValues(e.target.id) : '';
    li.textContent = `${e.type} · ${e.detail.id}${size}${e.detail.reason ? ` (${e.detail.reason})` : ''}${e.detail.status ? ` (${e.detail.status}, ${e.detail.ms} ms)` : ''}${kv}`;
    log.appendChild(li);
  };
  for (const type of ['ad:auction', 'ad:requested', 'ad:rendered', 'ad:empty', 'ad:closed']) el.addEventListener(type, write);
  el.appendChild(log);
}

const mountArticle = (options, attrs = '') => (el) => {
  ensure();
  el.innerHTML = `<div ${attrs}>${article(options)}</div>`;
  withLog(el);
};

export const ADS_PAGE = {
  id: 'ads', label: 'Ads', icon: 'news',
  render: () => componentPage({
    title: 'Ads (Google Ad Manager)', trail: ['Components', 'Plugins'], kinds: ['Plugin', 'Behaviour', 'Site edition'],
    lead: 'Display ads from Google Ad Manager in <code>data-mud="ad-slot"</code> elements. Each slot keeps its room before the ad arrives (no layout shift), is labelled «إعلان» / “Advertisement”, loads lazily near the viewport, waits for the visitor’s TCF consent, and collapses when no ad comes. The slots on this page ask Google’s public test network, so you see test creatives.',
    examples: [
      {
        title: 'Top banner and in-article slot',
        description: 'Two slots from the page config: <code>demo-top</code> (300×50 on phones, 728×90 from 768 px) and <code>demo-in</code> (300×250) after the second paragraph. The events appear below.',
        mount: mountArticle({ title: 'A day in the old harbour', paras: PARAS_EN, top: 'demo-top', inArticle: 'demo-in' }),
        code: `<div class="mud-ad" data-mud="ad-slot" data-ad-id="top"></div>
          …
          <script type="application/json" id="mud-ads-config">{ "enabled": true, "gpt": { "networkCode": "6355419" }, "slots": [ … ] }</script>`,
        language: 'HTML',
      },
      {
        title: 'Right to left (Arabic)',
        description: 'The same slots in an Arabic article: the label comes from the config (or the plugin’s <code>messages.ar</code>) by the element’s language, and the styles use logical properties only.',
        mount: mountArticle({ title: 'يوم في الميناء القديم', paras: PARAS_AR, top: 'demo-top-rtl', inArticle: 'demo-in-rtl' }, 'dir="rtl" lang="ar"'),
        code: `<article dir="rtl" lang="ar">
            <h1>…</h1>
            <div class="mud-ad" data-mud="ad-slot" data-ad-id="top"></div>
          </article>`,
        language: 'HTML',
      },
      {
        title: 'An empty slot collapses',
        description: '<code>demo-empty</code> asks a unit with no line items. GPT answers “empty”: the slot sets <code>data-state="empty"</code>, raises <code>ad:empty</code> and gives its reserved room back. The text below moves up when that happens.',
        mount: (el) => {
          ensure();
          el.innerHTML = `<div class="max-w-3xl rounded-mud border border-dashed border-line p-4"><p>Above the slot.</p>${slot('demo-empty')}<p>Below the slot.</p></div>`;
          withLog(el);
        },
        code: false,
      },
      {
        title: 'Mobile anchor',
        description: 'Fixed to the bottom on phones (below 768 px), never taller than 30 % of the screen, with a close button. On wider screens it stays off (<code>data-state="off"</code>): narrow the window and open this page again to see it.',
        mount: (el) => {
          ensure();
          el.innerHTML = `${slot('demo-anchor')}<p class="text-sm text-ink-muted">State: <code data-anchor-state></code></p>`;
          withLog(el);
          const anchor = el.querySelector('[data-ad-id="demo-anchor"]');
          const out = el.querySelector('[data-anchor-state]');
          const show = () => { out.textContent = anchor.dataset.state ?? '—'; };
          new MutationObserver(show).observe(anchor, { attributes: true, attributeFilter: ['data-state'] });
          show();
        },
        code: `{ "id": "anchor", "type": "mobile-anchor", "adUnit": "/1234567/site/anchor",
            "sizes": [ { "minWidth": 0, "sizes": [[320, 50], [320, 100]] } ], "closable": true }`,
        language: 'JSON',
      },
      {
        title: 'Header bidding (Prebid)',
        description: 'With a <code>prebid</code> block in the page config, GPT’s initial load is off. When a slot nears the viewport the plugin runs the Prebid auction (here a stand-in that answers in 250 ms with a fake bid), sets <code>hb_pb</code> / <code>hb_bidder</code> on the slot and then requests it: the log shows <code>ad:auction</code> and then <code>ad:requested</code> with the key-values. If Prebid is late the failsafe (1.5 s) requests the slot without bids; to see it, run <code>window.__mudDemoPrebidDelay = 60000</code> in the console and open this page again. Every slot on this page goes through it. Without <code>prebid</code>, or with <code>enabled: false</code>, nothing changes and no Prebid code is loaded.',
        mount: mountArticle({ title: 'Header bidding in the old harbour', paras: PARAS_EN, top: 'demo-top', inArticle: 'demo-in' }),
        code: `{ "prebid": { "enabled": true, "timeoutMs": 800, "failsafeMs": 1500,
              "pbsUrl": "https://pbs.example.com", "accountId": "acc1", "currency": "USD",
              "priceGranularity": { "buckets": [ { "max": 5, "increment": 0.05 }, { "max": 20, "increment": 0.5 } ] },
              "floors": { "url": "/api/ads/public/floors" },
              "bidders": [ { "code": "fakessp", "mode": "server", "params": { "top-banner": { "placementId": "t1" } } } ],
              "analytics": { "url": "/_ads/analytics", "sample": 10 } } }`,
        language: 'JSON',
      },
      {
        title: 'House ads (sponsorship and own campaigns)',
        description: 'With a <code>house</code> block in the page config, the first slot starts one batched call to the Ads Server (400 ms). Slots it answers with <code>sponsor</code> or <code>house</code> are drawn by the plugin itself, an image or a native card, with no GPT, no Prebid and no wait for consent; <code>bid</code>, an error or a timeout carry on through GPT as in the examples above. <code>shown</code> is counted when half of the slot has been in view, <code>click</code> on each click, both with a beacon to <code>eventsUrl</code>. Links open in a new tab with <code>rel="sponsored noopener"</code>. This page has no Ads Server, so the block is not in its config; the Playground lab shows it end to end.',
        code: `{ "house": { "url": "/_ads/house", "eventsUrl": "/_ads/house-events" } }

          // POST /_ads/house   { "section": "sports", "lang": "ar", "post": "p1", "auction": false, "device": "desktop",
          //                      "slots": [ { "code": "top", "type": "top-banner", "width": 728, "height": 90 } ] }
          // reply              { "slots": { "top": { "outcome": "sponsor", "creative": { "id": 7, "kind": "image", "width": 728, "height": 90,
          //                      "alt": "…", "title": "…", "sponsor": "…", "image": "/_ads/media/7", "click": "https://…" } } } }
          // POST /_ads/house-events   { "events": [ { "type": "shown" | "click", "creative": 7, "slot": "top" } ] }`,
        language: 'JSON',
      },
      {
        title: 'Plugin API',
        description: '<code>getPlugin(\'ads\')</code>: <code>configure(config)</code> after a Blazor route change, <code>slots()</code>, <code>attach(el)</code>, and the DOM-free <code>parseConfig</code> and <code>consentDecision</code>.',
        mount: (el) => {
          ensure();
          const out = document.createElement('pre');
          out.className = 'text-xs';
          const show = () => { out.textContent = JSON.stringify(getPlugin('ads').slots(), null, 1); };
          el.appendChild(out);
          setTimeout(show, 1500);
          show();
        },
        code: `import { use, getPlugin } from 'mudtail';
          import ads from 'mudtail/ads';

          use(ads, { config });                 // or leave it in #mud-ads-config
          getPlugin('ads').configure(nextPageConfig); // new key-values for the next page
          // Blazor: await mud.InvokeAsync<object>("loadPlugin", "./_content/MudTail/mudtail.ads.js");`,
      },
      {
        title: 'Site edition (server-rendered pages)',
        description: 'Public post pages rendered on the server load one small module instead of MudTail: it reads <code>#mud-ads-config</code> and fills every <code>[data-mud~="ad-slot"]</code>. Its styles go in through a constructed stylesheet, so a strict <code>style-src</code> needs no change.',
        code: `<script type="application/json" id="mud-ads-config">{ …page config… }</script>
          <script type="module" src="/_content/soft.square.net.UI.MudTail/js/plugins/mudtail.ads.site.js"></script>`,
        language: 'HTML',
      },
    ],
  }),
};
