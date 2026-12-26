---
title: Site and MudTail
description: How Module.Site puts ads on post pages, the slot markup, the Content-Security-Policy, the paths Site forwards, and how to use MudTail's ads plugin on other pages and in Blazor.
sidebar:
  order: 8
---

The Ads Server never writes HTML. It answers each page's **page config**, and two other parts place the ads:

- **Module.Site** builds the public post pages and adds the config, the slot elements and the plugin;
- **MudTail's `ads` plugin** reads the config in the browser, waits for consent and fills the slots with GPT (and
  Prebid when header bidding is on).

## On Module.Site's post pages

For each post page (the web page, **never the AMP page**), Site asks:

```
GET /api/ads/public/page?post={publicId}&section={termId}&lang={language}&tags={tag}&tags={tag}
```

anonymously, with the tenant in `X-Tenant`. `section` is the post's category term (left out without one). `tags` are
the post's tags (**added in G2.5**, see [Signals](/ads-server/signals-and-deals/#what-bidders-get)).

When the answer has ads, Site adds to the page, after everything else:

1. In the head:
   - the config as an inert JSON block, `<script type="application/json" id="mud-ads-config">`, escaped so no value
     can end it;
   - Google's consent tool (`https://fundingchoicesmessages.google.com/i/pub-…?ers=1`, async), when the config's `cmp`
     is `google` with a publisher id;
   - MudTail's ads plugin, **site edition**, as a module script (`Site:Ads:PluginUrl`).
2. Empty slots, `<div class="mud-ad" data-mud="ad-slot" data-ad-id="{id}"></div>`:
   - `top-banner` after the article's `<h1>` (on designed pages, after the breadcrumbs at the start of the body);
   - each `in-article` slot after its `after`-th paragraph of the page's first `<article>` (the site's own date line
     and summary not counted), never after the last paragraph;
   - `mobile-anchor` before `</body>`.

   Other slot types are left out of Site's pages, except where the design placed them (below).

**Ads fail open.** A page without ads (the Ads Server's 404 problem, or `enabled: false`) is unchanged. Without the
Ads Server (a plain 404 or 401 at its route), or when it fails, the page is served exactly as without ads, never a 503.
After a failure the page's last answer on this replica is used, and the Ads Server is asked again after 10 seconds.
Answers are cached like Content's (`Site:CacheSeconds`).

### Slots placed in a design

A page designed with [ad slot blocks](/modules/content-designer/ad-slots/) carries empty `cd-ad` markers. Site sends
each to the Ads Server as `placed={code}@{place}`, plus `~{after}` for an in-article paragraph (at most 12; the first of
each place counts):

```
GET /api/ads/public/page?post=abc123&section=sports&lang=ar&placed=top-banner@ad-slot-3&placed=in-article@ad-slot-5~4
```

- An accepted slot (`"placed": true`) replaces its marker with a `mud-ad` slot that keeps the design's `data-mb-*`
  attributes and reserves the slot's height. An in-article slot with a paragraph moves to that paragraph; the summary,
  byline and date lines of a designed page are not counted.
- **The design wins per kind**: rule slots of a kind the design placed are not added. `rail` and `between` only ever
  come from a design.
- The Ads Server lists what it left out as `rejected: [{ place, reason }]`: `unknown-slot` (no such type, or not
  placeable), `limit` (over the placed slots per page), `duplicate`, `kind-limit` (a second top banner, anchor or
  rail), `in-article-max`. Site logs them and removes their markers.
- With no ads at all (turned off, or the Ads Server absent or failing) every marker is removed. AMP pages are not
  touched, and a page without markers is unchanged.

### Site settings

| Setting | Default | Meaning |
| --- | --- | --- |
| `Site:Ads:Enabled` | `true` | `false`: no tenant's post pages show ads, whatever its Ads Server says (`/ads.txt` is still served) |
| `Site:Ads:PluginUrl` | `/_content/soft.square.net.UI.MudTail/js/plugins/mudtail.ads.site.js` | The site edition. A path on the site only (the policy allows `'self'`) |
| `Site:Ads:ForwardHeaders` | `CF-IPCountry`, `CloudFront-Viewer-Country`, `X-Vercel-IP-Country`, `X-Country-Code`, `X-Geo-Country` | The request headers passed on with the header-bidding calls (the viewer's country). Nothing else of the request is |

### The paths Site forwards

The page's scripts call the **site's own origin**, so the page's policy and cookies stay on one host and the tenant
comes from the host name. Site forwards these to the tenant's Ads Server with `X-Tenant`, and answers with its status,
body, `Cache-Control` and `Vary`:

| On the site | Goes to |
| --- | --- |
| `GET /ads.txt`, `GET /app-ads.txt` | `GET /api/ads/public/ads.txt` (on every host of the tenant, no redirect) |
| `GET /_ads/floors` | `GET /api/ads/public/floors` |
| `GET /_ads/currency.json` | `GET /api/ads/public/currency.json` |
| `POST /_ads/analytics` | `POST /api/ads/public/analytics` (at most 8 KB, else 413) |
| `POST /_ads/house` | `POST /api/ads/public/house` (at most 8 KB, else 413) ([House campaigns](/ads-server/house-campaigns/)) |
| `GET /_ads/media/{id}` | `GET /api/ads/public/media/{id}` (a house creative's picture) |
| `POST /_ads/house-events` | `POST /api/ads/public/house-events` |
| `GET /_ads/plan` | `GET /api/ads/public/plan` (a video's ad plan; 204 passes through) ([Video ads](/ads-server/video-ads/)) |
| `POST /_ads/video-events` | `POST /api/ads/public/video-events` (at most 32 KB, else 413) |

Only these paths are forwarded. The reader's cookies and other headers are not sent, only the country headers above.
Without an Ads Server, or with `Site:Ads:Enabled` off: 404. An Ads Server that fails: 503.

### Content-Security-Policy

While ads show, the default template's policy is widened:

| Directive | Adds |
| --- | --- |
| scripts and connections | `'self'` (the plugin), `securepubads.g.doubleclick.net` (GPT), `fundingchoicesmessages.google.com` (consent), `*.doubleclick.net`, `*.googlesyndication.com`, `adservice.google.com` |
| frames | `tpc.googlesyndication.com`, `*.googlesyndication.com`, `*.doubleclick.net`, the consent tool |
| images and media | https |
| `connect-src` | our Prebid Server's origin (`prebid.pbsUrl`), for one that is not https; the reader-formats beacon when it has one |

Without ads the policy is unchanged. **Designed pages** (ContentDesigner) carry no policy of the site; if you add one
there, include the same sources.

## MudTail's ads plugin

Two editions, one behaviour:

| Edition | File | For |
| --- | --- | --- |
| Site | `mudtail.ads.site.js` | Server-rendered pages without MudTail (Module.Site). About 6 kB gzipped. Reads `#mud-ads-config` and fills every `[data-mud~="ad-slot"]` |
| Plugin | `mudtail.ads.js` (`import ads from 'mudtail/ads'`) | MudTail pages and Blazor apps |

With header bidding on, either edition also loads `mudtail.prebid.js`, the custom Prebid.js build, from next to it.
UI.MudTail serves all three from `js/plugins/`.

### On any page

```html
<div class="mud-ad" data-mud="ad-slot" data-ad-id="top-banner"></div>
<script type="application/json" id="mud-ads-config">{ …the page config… }</script>
<script type="module" src="/_content/soft.square.net.UI.MudTail/js/plugins/mudtail.ads.site.js"></script>
```

`data-ad-id` names a slot `id` of the config. The site edition offers `window.mudAds`: `attach(el)`, `detach(el)`,
`configure(config)`, `config`, `slots()`, for slots added later. Its styles go in through a constructed stylesheet, so a
strict `style-src` needs no `'unsafe-inline'` for them (GPT and the consent tool still need their own sources).

### In Blazor or a MudTail app

```csharp
await mud.InvokeAsync<object>("loadPlugin", "./_content/MudTail/mudtail.ads.js");
```

Pass the config as the plugin's `config` option, leave it in `#mud-ads-config`, or call
`getPlugin('ads').configure(config)`. A Blazor route change is a new page view: removing a slot element destroys its
GPT slot, and `configure()` with the new page's config sets the new key-values.

### What a slot does

- keeps its reserved height before the ad arrives (no layout shift);
- is labelled «إعلان» / "Advertisement" (the config's `label`);
- loads lazily near the viewport;
- waits for the reader's TCF consent; the page is never blocked;
- collapses when no ad comes;
- `mobile-anchor`: fixed to the bottom on phones only, never taller than 30 % of the screen, with a close button.
- when the page config has a `house` block, asks the Ads Server once per page view which slots a house campaign fills.
  `sponsor` and `house` slots are drawn by the plugin with no GPT, Prebid or wait for consent ([House campaigns](/ads-server/house-campaigns/));
- refreshes while in view, when the config says so ([Ad refresh](/ads-server/ad-refresh/)).

Slots raise DOM events and carry `data-state`:

| Event | Detail |
| --- | --- |
| `ad:auction` | With Prebid: `status` (`bids`, `failsafe`, `error`, `skipped`) and `ms` |
| `ad:requested` | The slot was requested from GAM |
| `ad:rendered` | `size` |
| `ad:empty` | `reason`: `no-fill` or `unavailable` |
| `ad:closed` | The reader closed the anchor |

`data-state` is one of `loading`, `requested`, `rendered`, `empty`, `failed`, `off`, `closed`.

MudTail's demo (**Components ▸ Plugins ▸ Ads**) shows the slots against Google's public GPT test network
(`/6355419/…`), in LTR and RTL.

## The page config

The full shape is in [Public API](/ads-server/api-reference/#the-page-config).
