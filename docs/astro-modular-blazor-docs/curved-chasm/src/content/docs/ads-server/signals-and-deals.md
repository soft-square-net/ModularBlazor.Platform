---
title: Signals, loss reasons and deals (G2.5)
description: Tell bidders what a page is about with contextual signals (section to IAB categories, post tags), read why bids lost, and run SSP and direct GAM deals.
sidebar:
  order: 5
---

:::note[Added in G2.5]
These features are in **open pull requests**: in the Ads Server, `feat/g25-h1` (signals, loss reasons) and
`feat/g25-h2` (deals); in Module.Site, `feat/g25-h1-tags` (the post's tags). MudTail's parts (H1, H2) are merged on the
Platform's `main`. Until the Ads Server and Site parts merge, a released build does not have them.
:::

## Contextual signals

Bidders pay more when they know what a page is about. With signals on, the page config's `prebid` block carries
OpenRTB data (`ortb2`), which Prebid gives to browser bidders and to Prebid Server. It holds **no data about the
reader**, only about the page.

### Turn them on

On **Ads** → **Header bidding** → **Signals for bidders**:

1. Tick **Tell bidders what the page is about (language, the post's tags and IAB categories)**.
2. Fill **IAB categories per section**: one line per section, the section key, a colon, and IAB Content Taxonomy 3.0
   ids. `*` is every other section.

```
42: 483 1
57: 640
*: 386
```

Rules: up to 8 categories per section, ids of digits (at most 4), at most 200 sections. A section key is the same term id
the section rules use. Look the numbers up in the IAB Content Taxonomy 3.0 list.

### What bidders get

```json
{
  "site": {
    "keywords": "football,league",
    "sectioncat": ["483"], "pagecat": ["483"], "cattax": 7,
    "content": { "language": "ar", "keywords": "football,league", "cat": ["483"], "cattax": 7 }
  }
}
```

- `language` is the page's language.
- `keywords` are the post's **tags**: Module.Site sends the names of the tag pages the post links to (keyword links),
  at most 10, each cut to 40 characters, without empty or repeated ones, as repeated `tags=` values of
  `GET /api/ads/public/page`. The tags are part of Site's cache key, so a tag edit is used by the next answer.
- `content.cat`, `site.sectioncat` and `site.pagecat` are the section's IAB ids (the section's own, else `*`'s);
  `cattax` 7 is Content Taxonomy 3.0. A section without categories gets no category fields.

MudTail keeps only strings and lists of strings (`cattax`: a small integer); it cuts strings at 200 characters and
lists at 10 items, and drops anything else.

## Loss reasons

Since G2.5 the auction report says **why** a bid did not win. Each analytics event may carry a `reason`, and there is
a sixth outcome, `lost`:

| Outcome | Reason | When |
| --- | --- | --- |
| `belowfloor` | `floor` | The bid was under the floor |
| `timeout` | `timeout` | The bidder answered too late |
| `lost` | `lost-google` | The bid cleared the floor but GAM served AdSense (`isBackfill`) |
| `lost` | `lost-other` | The bid cleared the floor but GAM served another line item |

The page decides `lost` **3 seconds after** GPT's `slotRenderEnded`, because the winning creative reports `bidWon`
only after it renders. It reports the slot's highest bid. An empty render is no verdict. No creative, advertiser or line
item ids are sent.

On **Measurement**, the bidders table gains **Lost to Google** and **Lost to other line items**. Many bids lost to
Google mean Google's demand pays more; many lost to other line items may mean a line-item priority problem in GAM.

## Deals

A deal is a price agreed with one buyer. There are two kinds:

| Kind | How it is delivered | What the Ads Server does |
| --- | --- | --- |
| **SSP deal** (through Prebid) | The bidder answers with a deal bid; a GAM line item on `hb_deal_<bidder>` at **priority 10**, above the open auction's price line items (12) | Sends the deal to the page (and to PBS when the bidder has **Send it the deals** on); plans the line item |
| **Direct deal** (made in GAM) | Programmatic Guaranteed or Preferred, made and delivered in Google Ad Manager | Keeps it in a **registry**, listed on the line-items plan at priority 6, so its slots stay free |

### Add a deal (Deals tab)

| Field | Meaning |
| --- | --- |
| Id | Your id: lower-case letters, digits and `-` (at most 40) |
| Name | A name for people (at most 80) |
| Kind | **SSP deal (through Prebid)** or **Direct deal (made in GAM)** |
| Bidder | For an SSP deal: a bidder configured on the Bidders tab |
| Deal id | The id the buyer or SSP gave: letters, digits and `_ . : -` (at most 64) |
| Price (CPM, USD) | The agreed price (0–1000) |
| Slot types | Comma-separated codes; empty is all |
| Sections | Section keys; empty is all |
| From / To | `yyyy-MM-dd`, UTC, both days included; empty is no limit |
| Enabled | Off keeps the deal without running it |

At most 200 deals. A page gets only the deals that are enabled, run today, and cover its section and its slot types:
`deals: { enforceFloor, items: [{ bidder, dealId, slotTypes, send? }] }`. `send` marks a deal of a server bidder with
**Send it the deals** on: the page puts its id, without the price, in that bidder's `imp.pmp`.

**Apply the price floors to deal bids too** (`enforceDealFloors`) is **off by default**. Buyers expect their deal
price to hold even when it is below a tier's floor, so leave it off unless the buyer agrees. MudTail's ads plugin
follows this setting for deal bids.

### In GAM

1. For each **SSP deal**, create the deal line item the plan lists: targeting `hb_deal_<bidder>` with the deal id, at
   priority 10.
2. A **direct deal** is made in GAM. List it here only so you and others can see it, and keep house campaigns off its
   slots.

The analytics events carry the bid's `dealId` when it has one, and **Measurement** shows a **Deals** table (deal id,
bids, won, lost).

:::caution[Not verified]
No real SSP deal or direct GAM deal has run through this yet. Test each new deal with the buyer before its first day.
:::
