// MudTail Ads, site edition (mudtail.ads.site.js): for server-rendered public pages that do not load MudTail, such
// as Module.Site's post pages. One small module, no MudTail runtime: it reads
//   <script type="application/json" id="mud-ads-config">{ …the Ads Server's page config… }</script>
// and turns every [data-mud~="ad-slot"] into an ad. Add it with
//   <script type="module" src="/_content/soft.square.net.UI.MudTail/js/plugins/mudtail.ads.site.js"></script>
//
// window.mudAds = { attach(el), configure(config), config, slots() } for page scripts (and slots added later).
// Its styles go in through a constructed stylesheet, which a strict style-src CSP allows (no inline <style>).

import { createAdsRuntime } from './runtime.js';
import { ADS_CSS } from './styles.js';

function addStyles(doc) {
  if (doc.querySelector('style[data-mud-ads]') || doc.adoptedStyleSheets?.some((s) => s.mudAds)) return;
  try {
    const sheet = new CSSStyleSheet();
    sheet.replaceSync(ADS_CSS);
    sheet.mudAds = true;
    doc.adoptedStyleSheets = [...doc.adoptedStyleSheets, sheet];
  } catch {
    const style = doc.createElement('style');
    style.dataset.mudAds = '';
    style.textContent = ADS_CSS;
    doc.head.appendChild(style);
  }
}

function start() {
  if (window.mudAds) return;
  const runtime = createAdsRuntime();
  if (!runtime.config?.enabled) return;
  addStyles(document);
  const handles = new Map();
  const attach = (el) => {
    if (handles.has(el)) return handles.get(el);
    const handle = runtime.attach(el);
    if (handle) handles.set(el, handle);
    return handle;
  };
  document.querySelectorAll('[data-mud~="ad-slot"]').forEach(attach);
  window.mudAds = {
    attach,
    detach: (el) => { handles.get(el)?.dispose(); handles.delete(el); },
    configure: (config) => runtime.configure(config),
    get config() { return runtime.config; },
    slots: () => runtime.slots(),
  };
}

if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', start, { once: true });
else start();
