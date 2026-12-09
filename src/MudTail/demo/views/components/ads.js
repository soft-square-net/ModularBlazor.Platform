// Components ▸ Plugins ▸ Ads: the Google Ad Manager plugin. The slots ask Google's public GPT test network
// (/6355419/…), so real test creatives render here without an Ad Manager account.
import { use, hasPlugin, getPlugin } from 'mudtail';
import ads from 'mudtail/ads';
import { componentPage, esc } from './page.js';

// The page config, as the Ads Server sends it (GET /api/ads/public/page) and Module.Site embeds it.
const CONFIG = {
  enabled: true,
  gpt: { networkCode: '6355419', lazy: { fetchMarginPercent: 200, renderMarginPercent: 100 } },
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

const ensure = () => { if (!hasPlugin('ads')) use(ads, { config: CONFIG }); };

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

/** Writes the slots' events under the example. */
function withLog(el) {
  const log = document.createElement('ol');
  log.className = 'cp-tree-log text-xs';
  log.setAttribute('role', 'status');
  const write = (e) => {
    const li = document.createElement('li');
    const size = e.detail.size ? ` ${e.detail.size.join('×')}` : '';
    li.textContent = `${e.type} · ${e.detail.id}${size}${e.detail.reason ? ` (${e.detail.reason})` : ''}`;
    log.appendChild(li);
  };
  for (const type of ['ad:requested', 'ad:rendered', 'ad:empty', 'ad:closed']) el.addEventListener(type, write);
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
