---
title: Admin pages
description: Every tab of the Ads admin pages (/ads), the permission it needs and what each field means.
sidebar:
  order: 7
---

The Ads admin pages are one main-menu entry, **Ads**, with a tab bar. They are in English and Arabic and lay out
right to left in Arabic. Fields people type in are `dir="auto"`, so Arabic reads right to left on an English page and
the other way round.

The pages are open to every signed-in user; the API decides. A tab you lack the permission for shows the API's answer.

| Tab | Address | Permission |
| --- | --- | --- |
| Settings | `/ads` | `ads.settings` |
| Slots | `/ads/slots` | `ads.settings` |
| Sections | `/ads/sections` | `ads.settings` |
| Tiers and floors | `/ads/pricing` | `ads.settings` |
| Posts without ads | `/ads/posts` | `ads.posts` |
| Header bidding | `/ads/prebid` | `ads.settings` |
| Bidders | `/ads/bidders` | `ads.settings` |
| Deals (**G2.5**) | `/ads/deals` | `ads.settings` |
| GAM line items | `/ads/line-items` | `ads.settings` |
| Measurement | `/ads/measurement` | `ads.reports` |
| GAM sync | `/ads/gam` | `ads.settings` |
| History | `/ads/history` | `ads.settings` |

Placing ad slots in post designs is a separate permission, **`ads.place`**: no other permission implies it, and
`ads.settings` does not allow it. See [Ad slots in designs](/modules/content-designer/ad-slots/).

## Saving works the same on every settings tab

All settings tabs edit **one document per tenant**. Each tab has:

- **What changed (optional)**: a note kept with the version;
- **Save**: saves the whole document as a **new version**. If someone saved since you loaded it, the save is refused
  (409); **Reload** and apply your change again;
- **Reload**: drops your unsaved changes.

Problems (a duplicate code, a bad size) are listed and nothing is saved until they are fixed.

## Settings

| Field | Meaning |
| --- | --- |
| Show ads on the public sites | The master switch. Ads also need a GAM network code |
| GAM network code | The GAM network's code |
| AdSense publisher id | `ca-pub-…`; makes Google's `ads.txt` line and the consent tool's address |
| Consent tool | **Google Privacy & messaging** or **None (the site loads its own)** |
| Ad label (Arabic) / (English) | The label above every ad |
| Lazy load: fetch margin / render margin (% of the screen) | How early GPT fetches and renders a slot before it scrolls into view |
| Countries where house campaigns always win | Two-letter codes, separated by spaces or commas. Used by [house campaigns](/ads-server/house-campaigns/) (G3) |
| Extra ads.txt lines | One per line (SSPs, Amazon). The Google line is made from the AdSense publisher id |

**Start from the starter settings** loads the starter document into the form (ads off, three slot types plus the
design-only `rail` and `between`, the tiers, the low floors). It is not kept until you save.

## Slots

One row per slot type: **Code**, **Kind** (Top banner, In the article, Mobile anchor, Side rail, Between blocks), **GAM
ad unit** (a path under the network; `{section}` is the page's section), **Sizes** (`0: 320x50 320x100 | 768: 728x90
970x250`), **Space on mobile (px)**, **Space on desktop (px)** and **Placeable in designs** (a designer may put it in a
post design; settings saved before this field count as placeable). **Add a slot type** / **Remove**.

**Placed slots per page (at most)** (default 6, 0 to 12) limits the slots a design places. A page has at most one top
banner, one mobile anchor and one rail. Side rail and Between blocks come only from designs: section rules never add
them. Details: [Google Ad Manager, step 2](/ads-server/google-ad-manager/#2-slot-types-and-gam-ad-units-slots-tab).

## Sections

One rule per section: **Section**, the slot types it shows, **No ads**, **In-article every (paragraphs)**, **In-article
at most**. **Add a section rule** / **Remove**. With a term picker (Module.Taxonomies) you pick the section and see its
name; the term id is what is saved. Without one you type the id. The rule for all other sections is `*`. A design that
places a kind replaces the rule's slots of that kind.

## Tiers and floors

- **Country tiers**: **Code**, **Name**, **Countries** (ISO codes; each country in one tier at most). **Default tier**:
  where every other country goes.
- **Floors**: **Tier**, **Format** (Display, Video), **Size** (`*` or `300x250`), **Device** (Any, Mobile, Desktop),
  **Minimum CPM (USD)**, net of Google's share. GAM takes at most 5 floors per tier and device.

Saving does not change GAM: run the **GAM sync** after.

## Posts without ads

Search by title or reason, or use **Choose a post…** to pick one, add a **Reason (optional)** and **Turn ads off**. The
list shows the post's title, reason, who (by name) and since when, 20 to a page; **Show ads again** removes it. A post
that is no longer published is marked so. Pages follow within Site's cache time. Needs `ads.posts`.

## Header bidding

| Field | Meaning |
| --- | --- |
| Run header bidding on the public sites | Turns Prebid on |
| Prebid Server address / Prebid account id | Our PBS's origin and the account its stored requests use |
| Bidder timeout / Prebid Server timeout / Failsafe (ms) | 800 / 550 / 3000 to start. PBS 200–300 ms below the bidder timeout; the failsafe above it |
| Country header | The CDN's country header, for the viewer's tier |
| Analytics sample (% of page views) | How many page views report their auction |
| Price buckets | One per line: the top in USD and its step, like `3 0.01`. Each price is a GAM line item; an order holds 450 |
| Exchange rates (units per 1 USD) | SAR and AED at their pegs; KWD and EGP by hand for now |
| Signals for bidders (**G2.5**) | Turn signals on, and **IAB categories per section** (`news: 640 598`; `*` for the rest; up to 8) |
| User IDs (**G2.5**) | SharedID; ID5 with its partner number; UID2 with its server public key and subscription id |

Tutorials: [Header bidding](/ads-server/header-bidding/), [Signals](/ads-server/signals-and-deals/),
[User IDs](/ads-server/user-ids/).

## Bidders

One row per bidder: **Bidder code**, **Called from** (Our Prebid Server, The browser), **Enabled**, **Send it the deals
(imp.pmp)** (G2.5), **Parameters per slot type** (a JSON object per slot type code, or `*`). **Add a bidder** /
**Remove**. Start with three to five; drop the ones that never win.

## Deals (G2.5)

**Apply the price floors to deal bids too** (off by default), then one row per deal: **Id**, **Name**, **Kind** (SSP deal
through Prebid, Direct deal made in GAM), **Bidder**, **Deal id**, **Price (CPM, USD)**, **Slot types** and **Sections**
(comma-separated; empty is all), **From** / **To** (`yyyy-MM-dd`), **Enabled**. See
[Deals](/ads-server/signals-and-deals/#deals).

## GAM line items

A read-only plan of what to create in GAM:

- **Orders**: from and to (USD), how many line items, creative sizes. One line item per price; at most 450 per order.
- **Deals** (G2.5): line item, kind, key-value, price, priority and what it covers. Deal line items sit at priority 10,
  above the price line items (12); direct deals are listed at 6.

Nothing is created in GAM from this page.

## Measurement

**Last days** (14 by default), then:

- **Floors by tier**: winning bids, median winning bid, current floor, suggested floor, fill lost, or *not enough data*;
- **Bidders by tier**: bids, won, win rate, timeouts, no bid, below floor, lost to Google, lost to other line items,
  median bid;
- **Deals** (G2.5): deal id, bids, won, lost.

The numbers are estimates from sampled page views. See [step 8 of Header bidding](/ads-server/header-bidding/#8-measure-then-raise-floors).

## GAM sync

**Status**: whether the host has the service account key, the network, and the last run (dry run, done or failed).
**Dry run** lists the changes (change, rule, floors) without making them; **Sync to GAM** asks *Write the floors to
Google Ad Manager now?* and writes them. Only rules named `ads-server: …` are touched. If the key is missing, the tab
says which host setting to ask for.

## History

Every saved version: **Version**, **By** (the member's name, else *Unknown user*), **When**, **What changed**. **Open**
shows that version's document.
