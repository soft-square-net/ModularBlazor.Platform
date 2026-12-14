---
title: Header bidding (G2)
description: Turn on Prebid.js with our own Prebid Server, add bidders, set price buckets, floors, timeouts and exchange rates, create the GAM line items, and measure before raising floors.
sidebar:
  order: 4
---

With header bidding, bidders (SSPs and exchanges) price each slot **before** GAM decides. **Prebid.js** runs in the
reader's browser, and **our own Prebid Server (PBS-Go)** calls most bidders from the server side. That keeps phones
light, and it is the only way to bid on AMP pages later. The winning bid reaches GAM as key-values, and Prebid line
items in GAM let it compete with AdX and AdSense.

Header bidding is **off** until you turn it on. A settings document saved before G2 reads as off. You need
[G1](/ads-server/google-ad-manager/) working first, and `ads.settings` (plus `ads.reports` for measurement).

:::caution[What is verified]
The whole chain runs in the [local lab](/ads-server/local-lab/): PBS-Go in a container, the stored requests from the
Ads Server, and a server-side auction against a **fake bidder**. Not verified yet: real SSPs, PBS's configuration with
real adapters, and the line items in a real GAM network.
:::

## 1. Run Prebid Server

Host PBS-Go yourself, close to your readers (the design names a Gulf cloud region). Run two instances behind a load
balancer, with monitoring. Display bids need no Prebid Cache; video and AMP (later phases) will.

The page's auction sends Prebid Server everything it needs (bidders, their parameters, timeout, deals), so it uses no
stored request today. The Ads Server also offers **stored requests** for requests that name one (AMP, a later phase):

```
GET /api/ads/internal/pbs/stored?request-ids=["ads"]&imp-ids=["top-banner","in-article"]
```

- a stored **request** per account id: the price granularity and PBS's timeout (`tmax`);
- a stored **imp** per slot type: the parameters of the **server** bidders for that slot type.

The endpoint needs the host secret `Modules:Settings:ads:Ads:Pbs:Token`, sent as the `X-Pbs-Token` header or
`?token=`. Without the secret it is off (404). PBS cannot send the tenant or the token by itself, so put a small proxy in
front of the endpoint that adds `X-Tenant` and `X-Pbs-Token`, and point PBS's HTTP stored-requests endpoint at it. The
lab does exactly this with a YARP route; see [Local lab](/ads-server/local-lab/#prebid-server-and-the-fake-bidder).

The page gives PBS the Prebid Server timeout (step 3) as `tmax`, so its answer arrives in time. Each SSP must
agree to be called from your PBS; ask where its bidding endpoints are, because a bidder far from the Gulf adds a round
trip to every auction.

## 2. Add the bidders (Bidders tab)

Start with **three to five** bidders and later drop the ones that never win (see step 8).

| Field | Meaning |
| --- | --- |
| Bidder code | Prebid's code for the bidder: lower-case letters and digits, such as `rubicon` or `ix` |
| Called from | **Our Prebid Server** (the default choice) or **The browser** (for bidders that need it: cookie sync, or no server adapter) |
| Enabled | Only enabled bidders reach the page config and PBS |
| Send it the deals (imp.pmp) | **Added in G2.5.** Server bidders only: the bidder gets its running SSP deal ids in `imp.pmp.deals`, and no other bidder sees them. Off: most SSPs attach deals on their side |
| Parameters per slot type | For each slot type code, or `*` for all, the bidder's Prebid `params` as a JSON object (at most 4,000 characters) |

At most 20 bidders. A **browser** bidder also needs its adapter in MudTail's Prebid build. The build ships no browser
adapters until an SSP is signed: add the adapter's module name to `BROWSER_BIDDERS` in
`src/MudTail/src/ads/prebid/build.config.mjs`, or set `PREBID_BIDDERS=rubiconBidAdapter,… npm run build:prebid`, then
rebuild `mudtail.prebid.js`. Server bidders need nothing in the browser.

## 3. Turn on header bidding (Header bidding tab)

| Field | Starter value | Meaning |
| --- | --- | --- |
| Run header bidding on the public sites | off | On needs at least one enabled bidder, and PBS's address if a bidder is a server bidder |
| Prebid Server address | — | An http(s) origin such as `https://pbs.example.com` |
| Prebid account id | `ads` | The account PBS looks stored requests up by |
| Bidder timeout (ms) | 800 | How long the browser waits for bids (100–5000) |
| Prebid Server timeout (ms) | 550 | The page sends it to PBS as `tmax`. Must be below the bidder timeout; a page config without it uses 80% of the bidder timeout |
| Failsafe (ms) | 3000 | After this GAM is called with whatever bids arrived, or none. Must be above the bidder timeout |
| Country header | `CF-IPCountry` | The header your CDN sets to the viewer's country. The floors depend on it |
| Analytics sample (% of page views) | 10 | How many page views report their auction (1–100) |

Then the price buckets and rates, below, and **Save**.

## 4. Price buckets

A bid is rounded **down** into a price key-value, `hb_pb`. One GAM line item matches each price, so the buckets decide
how many line items you need. Enter one bucket per line: the top of the bucket in USD and its step.

```
3 0.01
8 0.05
20 0.5
```

That is the starter: cents up to 3 USD, 5 cents up to 8, 50 cents up to 20. Rules: 1 to 10 buckets, rising, a top of at
most 100, a step of 0.01 to 5 with two decimals that fits the bucket's range. Make the steps fine where bids cluster.
A GAM order holds **450 line items**, which is why the plan (step 6) splits orders.

## 5. Floors and currency in the browser

Prebid uses the **same floor table** as GAM, so it never drops a bid GAM would take:

- `GET /_ads/floors` on the site (forwarded by Site to `GET /api/ads/public/floors`) returns the Prebid Floors data
  (schema v2) for **the viewer's tier**. The tier comes from the country header (step 3); without it, every viewer gets
  the default tier's floors. Cached 5 minutes, `Vary` on that header.
- `GET /_ads/currency.json` returns Prebid's conversion file (USD base) from the **Exchange rates** field: units per
  1 USD. SAR (3.75) and AED (3.6725) are fixed at their pegs; set KWD and EGP by hand for now.

Your CDN must send the country header to the site. Module.Site passes on only the headers in `Site:Ads:ForwardHeaders`
(by default `CF-IPCountry`, `CloudFront-Viewer-Country`, `X-Vercel-IP-Country`, `X-Country-Code`, `X-Geo-Country`).

## 6. Create the GAM line items (GAM line items tab)

The tab shows the **plan** of line items the price buckets need. Nothing is created in GAM by this module.

| Column | Meaning |
| --- | --- |
| Order | One order per group of up to 450 line items |
| From / To (USD) | The price range of the order |
| Line items | How many line items the order holds |
| Creative sizes | The sizes the creatives must cover (the slot types' sizes) |

Each price line item targets `hb_pb` at one price, priority **12**. Create them in GAM (with the GAM API or Prebid's
Line Item Manager), with Prebid's universal creative. **Added in G2.5:** the plan also lists deal line items; see
[Deals](/ads-server/signals-and-deals/#deals).

## 7. What the page does

With `prebid.enabled`, the page config gets a `prebid` block, and MudTail's ads plugin:

1. loads the custom **Prebid.js** build (`mudtail.prebid.js`) after GPT is up;
2. turns off GPT's initial load and its own lazy loading;
3. runs the auction when a slot comes within the lazy margin of the viewport;
4. sets `hb_pb`, `hb_bidder`, `hb_pb_<bidder>`, … on the GPT slot and refreshes it;
5. if Prebid is late, fails, is blocked, or has no unit for the slot: requests the slot **without bids** after the
   failsafe. The page is never blocked.

Consent decides first: with Limited Ads (no storage consent) the auction is skipped; otherwise Prebid's TCF modules
enforce purposes and vendors per bidder. See [Privacy and consent](/ads-server/privacy-and-consent/).

## 8. Measure, then raise floors

A sampled page view posts its auction results to `POST /_ads/analytics` (forwarded to the Ads Server): one event per
bid or outcome. They are counted per day, tier, bidder, slot type, size, outcome and CPM bucket, scaled up by the sample
rate.

**Measurement** (`ads.reports`) shows, for the last N days (14 by default):

- **Floors by tier:** winning bids, median winning bid, current floor, a **suggested floor** and the fill it would lose.
  The suggestion is the highest floor that keeps nine in ten winning bids and stays at or below the median winning bid.
  Under 200 estimated wins it says *not enough data*.
- **Bidders by tier:** bids, won, win rate, timeouts, no bid, below floor, lost to Google, lost to other line items, and
  the median bid. (The "lost" columns are **added in G2.5**.)

The decided method is **measure first**:

1. Run with the low protective floor (0.05 USD) for **two to four weeks**.
2. Raise each tier's floor **one step at a time**, judged by revenue per 1,000 page views.
3. Re-check monthly, and around Ramadan, Q4 and big sports events.

The page only suggests; a person decides, edits the floor on **Tiers and floors**, and runs the
[GAM sync](/ads-server/google-ad-manager/#sync-the-floors-to-gam).
