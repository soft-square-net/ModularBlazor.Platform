// MudTail Ads: the plugin for MudTail pages and Blazor apps. Install it and MudTail gains
//   behaviour   data-mud="ad-slot"   a Google Ad Manager slot (data-ad-id names it in the page config)
//   API         getPlugin('ads'): configure(config), config(), slots(), attach(el), parseConfig, consentDecision
//
//   import { use } from 'mudtail';  import ads from 'mudtail/ads';  use(ads, { config });
//   Blazor:  await mud.InvokeAsync<object>("loadPlugin", "./_content/MudTail/mudtail.ads.js");
//
// The page config is the Ads Server's JSON (README, "Ads"): pass it as options.config, call configure() (a Blazor
// route change with new key-values), or leave it in <script type="application/json" id="mud-ads-config">.
// With `prebid` in that config the plugin also loads the custom Prebid.js build (mudtail.prebid.js, next to it);
// options.prebidUrl moves it.
// Server-rendered pages without MudTail use the site edition instead (site.js → mudtail.ads.site.js).
//
// It imports nothing from MudTail: the same file works bundled or loaded at runtime.

import { createAdsRuntime } from './runtime.js';
import { ADS_CSS } from './styles.js';
import { ADS_AR } from './messages.js';
import { parseAdsConfig } from './core/config.js';
import { consentDecision } from './core/consent.js';

export const ADS_VERSION = '0.1.0';

const runtimes = new WeakMap(); // ctx -> runtime (one per installed plugin)

function runtimeFor(ctx) {
  let runtime = runtimes.get(ctx);
  if (!runtime) {
    runtime = createAdsRuntime({
      config: null,
      translate: (key) => {
        const text = ctx.t(key);
        return text === key ? undefined : text;
      },
    });
    runtimes.set(ctx, runtime);
    ctx.track(() => runtimes.delete(ctx));
  }
  return runtime;
}

const ads = {
  name: 'ads',
  version: ADS_VERSION,
  description: 'Google Ad Manager display ads: reserved, labelled, lazy-loaded slots with consent (TCF v2) and a mobile anchor.',
  requires: { mudtail: '^0.1.0' },
  styles: ADS_CSS,
  messages: { ar: { ...ADS_AR } },
  behaviors: { 'ad-slot': (el, ctx) => runtimeFor(ctx).attach(el) },

  setup(ctx, options = {}) {
    const runtime = runtimeFor(ctx);
    if (options.prebidUrl) runtime.setPrebidUrl(options.prebidUrl);
    if (options.config) runtime.configure(options.config);
    return {
      version: ADS_VERSION,
      edition: 'plugin',
      /** Sets the page config (object or JSON text). Returns { enabled, errors }. New slots use it; page key-values change now. */
      configure: (config) => runtime.configure(config),
      /** The page config as parsed, or null. */
      config: () => runtime.config,
      /** The live slots: [{ id, elementId, state }]. */
      slots: () => runtime.slots(),
      /** Attaches an ad to an element outside autoInit (a Blazor component's own lifecycle). Returns { dispose } or null. */
      attach: (el) => ctx.handle(runtime.attach(el)),
      parseConfig: (input) => parseAdsConfig(input),
      consentDecision: (tcData) => consentDecision(tcData),
    };
  },
};

export default ads;
