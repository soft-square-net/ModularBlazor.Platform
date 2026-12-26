---
title: Public API
description: Every route of the Ads Server under /api/ads, the page config and its prebid block, the analytics report, and the answers a page without ads gets.
sidebar:
  order: 9
---

All routes are under `/api/ads`. The tenant comes from the host name or the `X-Tenant` header. The module's OpenAPI
document is `src/openapi/ads.json` in its repository; the typed client (`ModularBlazor.Modules.Ads.Server.Client`) is
generated from it, and a running host shows it in Scalar.

## Routes

### Public (anonymous)

| Route | Does |
| --- | --- |
| `GET /public/page?post=&section=&lang=&tags=&placed=` | The page config of one public page. `Cache-Control: public, max-age=60` |
| `GET /public/ads.txt` | `text/plain`: Google's line from the AdSense publisher id, then the extra lines, without duplicates |
| `GET /public/floors` | Prebid Floors data (schema v2) for the viewer's tier, from the country header. `max-age=300`, `Vary` on that header (G2) |
| `GET /public/currency.json` | Prebid's `conversionRateFile`: USD base, the `conversions` map (G2) |
| `POST /public/analytics` | A sampled page view's auction results; `204` (G2) |
| `POST /public/house` | Which slots of the page a house campaign fills: `sponsor`, `house` or `bid` (with an optional house `bid`). `private, no-store`. 1 to 20 slots, 8 KB (G3) |
| `GET /public/media/{creativeId}` | The picture of an approved creative of a running campaign (G3) |
| `POST /public/house-events` | `shown`, `click`, `won`, `lost` counts of house creatives; 204; at most 20 events, 4 KB (G3) |
| `GET /public/plan?section=&lang=&post=&duration=&device=&page=` | A video's ad plan; 204 without ads (G4) |
| `POST /public/video-events` | The video player's report; only our own impressions and clicks are counted (G4) |

The calls marked G3 and G4 are described in [House campaigns](/ads-server/house-campaigns/) and [Video ads](/ads-server/video-ads/).

### Signed in

| Route | Permission | Does |
| --- | --- | --- |
| `GET /settings` | `ads.settings` | The current settings and their version |
| `PUT /settings` | `ads.settings` | Save as a new version: `{ basedOn, settings, comment }`. 409 when someone saved after `basedOn` |
| `GET /settings/starter` | `ads.settings` | The starter settings, to begin from or reset to |
| `GET /settings/versions?page=&pageSize=` | `ads.settings` | Who changed the settings, and when |
| `GET /settings/versions/{version}` | `ads.settings` | One saved version |
| `GET /placement/slot-types` | `ads.place` or `ads.settings` | The slot types a design can place, and the placement limits |
| `GET /ads-off?search=&page=&pageSize=` | `ads.posts` | Posts shown without ads |
| `PUT /ads-off/{publicId}` | `ads.posts` | Show a post without ads, with an optional reason |
| `DELETE /ads-off/{publicId}` | `ads.posts` | Show ads on the post again; `204` |
| `GET /gam/status` | `ads.settings` | The floor sync: key configured, network, last run |
| `POST /gam/sync?dryRun=true\|false` | `ads.settings` | Sync the floors to GAM's unified pricing rules. `dryRun` defaults to `true` and only reports. 503 without the service account key |
| `GET /prebid/line-items` | `ads.settings` | The GAM line items the price buckets (and deals) need, as a plan. Nothing is created (G2) |
| `GET /prebid/measurement?days=14` | `ads.reports` | Bids, wins and timeouts per tier and bidder, and a suggested floor per tier (G2) |
| `GET /advertisers`, `POST /advertisers`, `PUT /advertisers/{id}` | `ads.campaigns` (reads also `ads.approve`) | House advertisers (G3) |
| `GET /campaigns`, `GET /campaigns/options`, `GET /campaigns/{id}`, `POST /campaigns`, `PUT /campaigns/{id}` | `ads.campaigns` (reads also `ads.approve`) | House campaigns (G3) |
| `POST /campaigns/{id}/creatives`, `PUT /creatives/{id}` | `ads.campaigns` | Creatives. A change returns an approved creative to draft |
| `POST /creatives/{id}/approve`, `POST /creatives/{id}/reject` | `ads.approve` | Review a creative |
| `GET /campaigns/{id}/report?from=&to=&format=csv` | `ads.campaigns` or `ads.approve` | Per day and creative: shown, clicks, won, lost, delivered value (G3c) |
| `GET /changes?kind=&entityId=` | `ads.campaigns` or `ads.approve` | The history of advertisers, campaigns and creatives |

### Internal

| Route | Does |
| --- | --- |
| `GET /internal/pbs/stored?request-ids=[…]&imp-ids=[…]` | Prebid Server's stored-request fetcher (JSON arrays): a request per account, an imp per slot type. Needs the host secret `Modules:Settings:ads:Ads:Pbs:Token` as `X-Pbs-Token` or `?token=`; without the secret: 404 |

## The page config

`GET /api/ads/public/page` for a page with ads:

```json
{
  "enabled": true,
  "gpt": { "networkCode": "1234567", "lazy": { "fetchMarginPercent": 200, "renderMarginPercent": 100 } },
  "cmp": { "kind": "google", "publisherId": "ca-pub-1234567890123456" },
  "label": { "ar": "إعلان", "en": "Advertisement" },
  "targeting": { "section": "sports", "lang": "ar", "post": "abc123" },
  "slots": [
    { "id": "top-banner", "type": "top-banner", "adUnit": "/1234567/sports/top",
      "sizes": [ { "minWidth": 0, "sizes": [[320, 50], [320, 100]] },
                 { "minWidth": 768, "sizes": [[728, 90], [970, 90], [970, 250]] } ],
      "reserve": { "mobile": 100, "desktop": 250 } },
    { "id": "in-article-1", "type": "in-article", "adUnit": "/1234567/sports/in-article", "sizes": [ … ], "reserve": { … }, "after": 4 },
    { "id": "mobile-anchor", "type": "mobile-anchor", "adUnit": "/1234567/sports/anchor", "sizes": [ … ], "reserve": { … }, "closable": true }
  ]
}
```

- In-article slots are numbered `in-article-1`, `-2`, …; `after` is the paragraph each follows.
- The section key in `adUnit` and `targeting` is the `section` sent, or `general` without one. `lang` defaults to `ar`.

### Slots a design placed (`placed=`)

A post's design can hold Ad slot blocks. Module.Site repeats each one as `placed={code}@{place}`, with an optional
`~{after}`:

```
GET /api/ads/public/page?post=abc123&section=sports&lang=ar&placed=top-banner@ad-slot-3&placed=in-article@ad-slot-5~4
```

- `code` is a slot type code and `place` the block's id, which becomes the slot's `id` (both `[A-Za-z0-9_-]`, up to 40);
  `after` is 1 to 50 and matters for in-article only. At most 12 values; more, or a malformed one, is a 400.
- Accepted slots are listed with `"placed": true`. **A design wins per kind:** the section rule's slots of a kind the
  design placed are not added. `rail` and `between` never come from a rule.
- A slot the page does not show is listed in `rejected: [{ place, reason }]` (present only when `placed` was sent):
  `unknown-slot`, `limit`, `duplicate`, `kind-limit` or `in-article-max`.
- The "No ads" answers below still apply.

`GET /api/ads/placement/slot-types` answers `{ slotTypes: [{ code, kind, adUnit, sizes, reserve, placeable, ampSizes? }],
policy: { maxPerPage, kinds } }`.

### The `prebid` block (G2)

With header bidding on, the config also has:

```json
"prebid": {
  "enabled": true, "timeoutMs": 800, "pbsTimeoutMs": 550, "failsafeMs": 3000,
  "pbsUrl": "https://pbs.example.com", "accountId": "ads", "currency": "USD",
  "priceGranularity": { "buckets": [ { "max": 3, "increment": 0.01 }, { "max": 8, "increment": 0.05 }, { "max": 20, "increment": 0.5 } ] },
  "floors": { "url": "/_ads/floors", "currencyUrl": "/_ads/currency.json" },
  "bidders": [ { "code": "rubicon", "mode": "server", "params": { "top-banner": { … } } } ],
  "analytics": { "url": "/_ads/analytics", "sample": 10 },
  "ortb2": { … },
  "deals": { "enforceFloor": false, "items": [ { "bidder": "rubicon", "dealId": "D-1", "slotTypes": ["top-banner"] } ] },
  "userIds": [ { "name": "sharedid", "params": {} } ]
}
```

Only enabled bidders are listed. The URLs start with `/` and are on the site's own origin; Module.Site forwards them
(see [Site and MudTail](/ads-server/site-integration/#the-paths-site-forwards)). **Added in G2.5:** `ortb2` (only when
contextual signals are on), `deals` and `userIds`.

## A page without ads

The page route answers a **404 problem** whose detail starts with `No ads: `. The reasons:

| Reason | Cause |
| --- | --- |
| off | **Show ads on the public sites** is off |
| not configured | No GAM network code |
| post off | The post is on **Posts without ads** |
| section off | The section's rule is **No ads**, or no rule matches |
| no slots | The section's rule names no slot type that exists |

A **plain** 404 or a 401 (no problem body) means the module is not installed or not active for the tenant. Site treats
every one of these as "no ads" and serves the page unchanged.

## The analytics report (G2)

`POST /api/ads/public/analytics`, `application/json`, at most 40 events and 8 KB:

```json
{ "sample": 10, "events": [
  { "bidder": "rubicon", "slotType": "top-banner", "size": "728x90", "outcome": "won", "cpm": 1.25 },
  { "bidder": "ix", "slotType": "top-banner", "size": "728x90", "outcome": "lost", "cpm": 0.9, "reason": "lost-google" }
] }
```

| Field | Values |
| --- | --- |
| `outcome` | `bid`, `won`, `timeout`, `nobid`, `belowfloor`, `lost` (G2.5) |
| `cpm` | USD, or `null` |
| `reason` (G2.5) | `floor`, `timeout`, `lost-google`, `lost-other`; other values are skipped |
| `dealId` (G2.5) | The bid's own deal id, when it has one |

The server adds the viewer's tier itself, buckets the CPM, and scales counts up by `sample`. Unknown bidders, slot
types and sizes are skipped.
