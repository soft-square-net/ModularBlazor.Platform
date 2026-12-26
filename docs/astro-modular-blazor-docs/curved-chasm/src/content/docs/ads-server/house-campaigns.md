---
title: House campaigns
description: Our own advertisers, campaigns and creatives (G3a to G3c), who fills a slot, the house bid in the Prebid auction, the campaign report, and what to configure.
sidebar:
  order: 7.1
---

House campaigns are the tenant's **own ads**: a booked sponsorship, or a campaign priced per thousand views, shown
next to (or instead of) the ads Google and the bidders sell. They need no consent, because nothing about the reader is
stored in the browser or on the server, only counts. Phases G3a to G3c are merged; refresh (G3d) has
[its own page](/ads-server/ad-refresh/).

:::caution[Not verified]
Everything was tested with fakes and in the local lab. Not run against **real Ad Manager delivery** (a house bid that
wins in Prebid is served through the same GAM line items as any bid), **real SQL Server, PostgreSQL, MySQL or Oracle
databases** (tests use SQLite), a real Storage module for the picture picker, or a real device.
:::

## Permissions

| Permission | Allows |
| --- | --- |
| `ads.campaigns` | Create and edit advertisers, campaigns and creatives; read them and the history; read a campaign's report |
| `ads.approve` | Approve or reject creatives; read what is to be approved (and the campaigns, like the reports) |

## What you manage (G3a)

Under **Ads** there are three pages, in English and Arabic: **Advertisers** (`/ads/advertisers`), **Campaigns**
(`/ads/campaigns`) and the campaign page (`/ads/campaigns/{id}`) with its creatives. **History** shows every change to
an advertiser, campaign or creative.

- **Pricing.** `cpm` is a price per country tier, in that tier's currency (set with the tiers). `sponsorship` is one flat
  price. There is no price per click.
- **Targeting.** Slot types, sections, tiers, languages and devices. An empty list means all.
- **Dates and goal.** First and last day, an impression goal and even pacing. The goal and the pacing are enforced when
  serving.
- **Sponsorship clashes.** Two sponsorships that are not cancelled cannot book the same slot type, section and day
  (409). The clash ignores tier, language and device. Only a cancelled campaign frees its booking, and nothing can be
  deleted.
- **Creatives.** An image or GIF of one size, or a native creative (title, picture, sponsor name). Click addresses are
  `https`. A picture is an `https` address or the platform's storage address
  (`/api/storage/public/{tenant}/{fileId}/{name}`), picked with the Storage module's picker or pasted.
- **Approval.** Only an approved creative is shown. Any change returns an approved creative to draft, and an approval
  names the version the approver saw. Saves carry the version the user saw: a stale save gets 409.

## Who fills a slot (G3b)

The page config carries `house: { url, eventsUrl }` when ads are on and an approved creative of a running campaign
exists. The first slot on the page then sends one batched call (at most 20 slots), and the Ads Server answers per slot.
The first rule that applies wins; `bid` leaves the slot to GPT and Prebid:

1. Ads are off for the site or the post: `bid`.
2. A **direct** deal holds the slot type and section: `bid`.
3. A **sponsorship** active today for the slot type, section, tier, language and device: `sponsor`. The most specific
   one wins.
4. The viewer's country is in **Countries where house campaigns always win** and a matching CPM campaign exists:
   `house`.
5. No auction is allowed for this viewer (no consent) and a matching CPM campaign exists: `house`.
6. Otherwise `bid`.

Among CPM campaigns the highest price in USD wins (a tier with no price, or a currency with no rate, is not eligible).
At equal prices the campaign furthest behind its pacing goes first. A campaign whose goal is met is skipped. The
creative that fits the slot best is taken; a native creative fills `in-article` and `between` slots only.

`sponsor` and `house` slots are drawn by the MudTail ads plugin with no GPT, no Prebid and no wait for consent. A
slow, failed or missing answer leaves the slot on the normal path. The picture and the click are counted: `shown` when
half the slot is in view, `click` on each click, sent with `sendBeacon` and carrying only the creative, the slot and
the type. The ad keeps the "Advertisement" label (and «برعاية» in Arabic).

## The house bid (G3c)

For a slot whose outcome is `bid`, and when the page allows an auction, the reply may carry a `bid` with a CPM in USD
(cut to four decimals, not rounded) and the creative. The MudTail **house bidder** (code `house`, banner) lets that
price compete in the Prebid auction in every country, with no request leaving the page. It takes part only when the page
config has the `house` block, Prebid is in use and the reply carries a valid bid. The bidder is in the custom Prebid
build, so a host must have the Prebid file of this release. Floors are the browser's to apply.

The browser counts `won` (the house bid won the auction) and `lost` (it took part and lost). A house ad delivered
through Google is drawn in Google's frame, so the page cannot count `shown` for it: a win stands for the view.

The planned GAM line items match `hb_pb` alone, so a winning house bid needs no line items of its own. The GAM line
items page shows this as a note. If a network is ever set up per bidder, this no longer holds.

## Report

`GET /api/ads/campaigns/{id}/report?from=yyyy-MM-dd&to=yyyy-MM-dd` (`ads.campaigns` or `ads.approve`), and the page
`/ads/campaigns/{id}/report`, linked from the campaign page. It shows per day and creative: shown, clicks, ctr, won,
lost and delivered value in USD, with totals, the goal and the pacing (`none`, `met`, `behind`, `on-track`). Without
dates it covers the last 30 days; the most is 366 days (400 otherwise). `?format=csv` sends the same table as a
file; cells that could be read as formulas get a leading quote.

**Delivered value** is (shown + won) x the campaign's CPM in USD / 1000, each at its own tier's price. A sponsorship has
no price per view, so its value is 0 and its flat price is shown on the goal line. Nothing is counted twice: a
page-drawn ad counts a view and never a win, and a Google-delivered house bid counts a win and never a view. A bid that
wins in Prebid but then loses to AdX in Google gets neither count. The report page and the CSV button were checked
only in tests, not in a real browser.

## Configure

| Where | What |
| --- | --- |
| Host config `Modules:Settings:ads:Ads:Media:ApiBaseUrl` | The gateway's address. With it, the Ads Server fetches a Storage picture and streams it (only png, jpeg, gif, webp and avif, at most `Ads:Media:MaxBytes`, 5 MB, within `Ads:Media:TimeoutSeconds`, 10). Without it, a Storage picture answers a redirect that public sites cannot follow |
| Ads → Settings, **Countries where house campaigns always win** | Two-letter codes. The starter settings say Egypt |
| Module.Site | Forwards `/_ads/house`, `/_ads/media/{id}` and `/_ads/house-events` ([paths](/ads-server/site-integration/#the-paths-site-forwards)) |
| UI.MudTail | Hosts that installed the UI.MudTail client module keep the old plugin script until the module is uploaded again |

## Database

The module has migrations for SQL Server, PostgreSQL, MySQL and Oracle: `Campaigns`, `HouseStats` (the counters,
`house_stats`) and `HouseBidResults` (the `won` and `lost` columns). Two fixes since: on **Oracle** the settings JSON is
stored as `NCLOB`, so settings longer than 2,000 characters save (before that they would probably have failed), and on
**MySQL** the index of the `BidStatReasons` migration is quoted so the migration runs. Neither was run against a real
Oracle or MySQL server here.
