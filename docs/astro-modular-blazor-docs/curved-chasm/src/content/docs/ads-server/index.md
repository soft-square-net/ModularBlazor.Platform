---
title: Ads Server
description: What the Ads Server module is, how it works with Google Ad Manager, Prebid.js, our own Prebid Server, Module.Site and MudTail, and the words this section uses.
sidebar:
  order: 1
  label: Overview
---

The **Ads Server** is a runtime module of the platform: `ModularBlazor.Modules.Ads.Server`. It manages display ads
from **Google Ad Manager (GAM)** on a tenant's public sites, and **AdSense** fills the space that is not sold. Each
tenant keeps one settings document in the module: slot types, section rules, country tiers and price floors, header
bidding, bidders and deals. From that document the module serves each public page its **page config**, and the site
places the ads with it.

The module's id, route prefix and database schema are `ads`. It is built in
[Clean Architecture](/backend/module-template-clean-architecture/) layers from the `platform-module-ca` template. Its
admin pages, under `/ads`, are in English and Arabic.

## Status

| Phase | What | State |
| --- | --- | --- |
| **G1** GAM display | Settings and their versions, slots, sections, tiers and floors, posts without ads, the page config, `ads.txt`, the floor sync to GAM | Merged |
| **G2** Header bidding | Prebid settings, bidders, the floors and currency endpoints, analytics, Prebid Server stored requests, the GAM line-item plan, measurement | Merged |
| **G2.5** Signals, deals, user IDs | Contextual signals (H1), loss reasons (H1), deals (H2), user IDs (H3) | Merged ([User IDs](/ads-server/user-ids/)). Pages mark these parts "added in G2.5" |
| **Slots in designs** | A design can place Ad slot blocks: `placed=` on the page config, `GET /placement/slot-types`, permission `ads.place` | Merged (Ads Server and Site) |
| **G3** House campaigns | Advertisers, campaigns, creatives, serving house ads, the house bid in the auction, the campaign report | Merged ([House campaigns](/ads-server/house-campaigns/)) |
| **G3d** Refresh | Reload an ad while it is in view, off by default | Merged ([Ad refresh](/ads-server/ad-refresh/)) |
| **G4** Video ads | Ad plans for the video player, Google IMA, our ads counted without consent | Merged ([Video ads](/ads-server/video-ads/)) |
| Later | AMP, MP4 ad creatives, caps per viewer, header bidding for video | Not built. See the design note `src/MudTail/docs/video-ads-design.md` (§18) in the Platform repository |

:::caution[Not verified with real accounts]
Everything here was tested against fakes: a fake Google API in the tests, Google's public GPT test network in the
MudTail demo, and a fake bidder in the local lab. Nothing has run yet against a **real GAM network** (the floor sync,
the line items), **real SSPs or deals**, or **real ID5 or UID2 tokens**. Start each of them with a dry run or a test
setup, and check the result in the vendor's own console.
:::

## How the parts fit

```mermaid
flowchart LR
  subgraph Admin["Admin (signed in)"]
    A["Ads admin pages<br/>/ads"]
  end
  subgraph Server["Platform WebApi"]
    ADS["Ads Server module<br/>/api/ads"]
    SITE["Module.Site<br/>public pages"]
  end
  subgraph Browser["Reader's browser"]
    PAGE["Post page"]
    PLUG["MudTail ads plugin<br/>(site edition)"]
    PBJS["Prebid.js<br/>(custom build)"]
  end
  PBS["Our Prebid Server<br/>(PBS-Go)"]
  GAM["Google Ad Manager<br/>+ AdSense backfill"]
  SSP["SSPs / exchanges"]

  A -- "settings, floors" --> ADS
  ADS -- "unified pricing rules<br/>(floor sync, REST API)" --> GAM
  SITE -- "GET /public/page" --> ADS
  SITE -- "page + #mud-ads-config" --> PAGE
  PAGE --> PLUG
  PLUG -- "GPT slots" --> GAM
  PLUG -- "when prebid is on" --> PBJS
  PBJS -- "/_ads/floors, currency, analytics<br/>(forwarded by Site)" --> SITE
  PBJS -- "server bidders" --> PBS
  PBS --> SSP
  PBJS -- "browser bidders" --> SSP
```

1. An admin edits the settings on the **Ads admin pages**. Every save is a new version.
2. **Module.Site** builds a post page. It asks the Ads Server for the page's config (`GET /api/ads/public/page`).
   When the page has ads, Site adds the config as an inert JSON block, the empty slot elements and MudTail's ads plugin.
3. The **MudTail ads plugin** waits for the reader's consent, then loads Google's GPT and fills the slots. Slots load
   lazily, near the viewport.
4. With **header bidding** on, the plugin also loads a custom **Prebid.js** build. Prebid asks the bidders before GAM
   decides:
   - browser bidders directly;
   - server bidders through **our Prebid Server**; the browser sends it their parameters and deals.
5. The winning bid reaches GAM as key-values (`hb_pb`, `hb_bidder`, …). The **Prebid line items** in GAM match them,
   so they compete with AdX and AdSense in GAM's auction.
6. A sample of page views posts its auction results back. The **Measurement** tab turns them into a suggested floor
   per tier.
7. The **floor table** lives in the Ads Server. The GAM sync writes it to GAM's unified pricing rules, and Prebid
   reads the same values from the floors endpoint.

## The pages in this section

| Page | Read it to |
| --- | --- |
| [Install and set up](/ads-server/install/) | Install the module, grant permissions and get a tenant ready |
| [Google Ad Manager (G1)](/ads-server/google-ad-manager/) | Connect the GAM network, slots, sections, floors and the floor sync |
| [Header bidding (G2)](/ads-server/header-bidding/) | Turn on Prebid, add bidders, set price buckets and timeouts, run Prebid Server |
| [Signals, loss reasons and deals (G2.5)](/ads-server/signals-and-deals/) | Tell bidders what the page is about, read why bids lost, run deals |
| [User IDs and reader sign-up (G2.5)](/ads-server/user-ids/) | SharedID, ID5 and UID2, and the newsletter sign-up behind UID2 |
| [Admin pages](/ads-server/admin-guide/) | Every tab and field of `/ads` |
| [Site and MudTail](/ads-server/site-integration/) | How pages get ads: Module.Site, the plugin, the CSP, Blazor pages |
| [Public API](/ads-server/api-reference/) | Every route of `/api/ads` |
| [Privacy and consent](/ads-server/privacy-and-consent/) | What runs before and after consent, and what is stored |
| [Local lab](/ads-server/local-lab/) | Run it all on one machine with a fake bidder |
| [Troubleshooting](/ads-server/troubleshooting/) | Symptoms, causes and fixes |

## Glossary

| Term | Meaning |
| --- | --- |
| **GAM** | Google Ad Manager, the ad server. It decides which ad fills each slot. The free tier is used |
| **AdSense backfill** | AdSense linked to GAM. Through dynamic allocation it competes for the space nobody bought |
| **AdX** | Google Ad Exchange. Not in use yet; it is needed for declared ad refresh (a later phase) |
| **GPT** | Google Publisher Tag, Google's page script that defines and fills slots |
| **Slot type** | A kind of ad place, such as `top-banner`, `in-article` or `mobile-anchor`, with its GAM ad unit and sizes |
| **Ad unit** | GAM's name for a place, a path under the network such as `/1234567/sports/top` |
| **Section** | A post's category term. Section rules decide which slot types a section shows |
| **Tier** | A group of countries priced alike: Saudi Arabia, Kuwait, UAE, Egypt, USA, Other Gulf, Europe, Rest of world |
| **Floor** | The minimum CPM, in USD and net of Google's share, per tier × format × size × device |
| **CPM** | Price per 1,000 impressions |
| **Header bidding** | Asking bidders for prices in the page, before GAM decides |
| **Prebid.js** | The open-source header-bidding library. MudTail ships a custom build with only the modules used |
| **Prebid Server (PBS)** | The server version of Prebid. We host our own; it calls the server bidders |
| **Stored request** | Settings PBS fetches by id instead of the page sending them. The Ads Server serves them |
| **SSP / bidder** | A seller-side platform or exchange that bids for the space |
| **Price bucket** | The rounding of a bid into a price key-value (`hb_pb`); one GAM line item matches each price |
| **Line item** | A GAM booking. Prebid line items match `hb_pb` values; deal line items match `hb_deal_<bidder>` |
| **Deal** | A price agreed with one buyer. An **SSP deal** comes through Prebid; a **direct deal** is made in GAM |
| **ortb2** | OpenRTB 2 data about the page (language, keywords, IAB categories) passed to bidders |
| **IAB category** | A topic id from IAB Content Taxonomy 3.0 (`cattax` 7) |
| **User ID** | An identifier bidders can read: SharedID (first-party), ID5, UID2 |
| **UID2** | Unified ID 2.0: a token made from a hashed email, here only from a reader's confirmed newsletter sign-up |
| **TCF / CMP** | The IAB consent framework (v2) and the consent tool that shows the banner. Google's Privacy & messaging is the default |
| **ads.txt** | The public list of who may sell the site's space, served at `/ads.txt` |
