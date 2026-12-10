---
title: Google Ad Manager (G1)
description: Connect a tenant to its Google Ad Manager network, define slot types and section rules, set country tiers and floors, publish ads.txt and sync the floors to GAM.
sidebar:
  order: 3
---

This tutorial turns on display ads from **Google Ad Manager (GAM)** for one tenant, with AdSense filling unsold space.
It follows the tabs of the Ads admin pages in order. You need `ads.settings`, and `ads.posts` for step 6.

What you need from Google first:

- a **GAM network** (the free tier) and its **network code**, a number like `1234567`;
- an **AdSense account** linked to GAM, so AdSense competes through dynamic allocation, and its **publisher id**
  (`ca-pub-…`);
- a consent tool. Google's **Privacy & messaging** is free and certified for TCF v2; set it up in AdSense or GAM.

:::caution[Not verified with a real network]
The page config, slots and consent run in the MudTail demo against Google's public GPT test network. The floor sync's
request shapes follow Google's reference pages but have **not run against a live network** yet. Always start with a
dry run, and check the rules in GAM after the first real sync.
:::

## 1. Connect the network (Settings tab)

Open **Ads** → **Settings**.

| Field | Enter |
| --- | --- |
| GAM network code | Your network's code. Without it no page gets ads ("No ads: …" with reason *not configured*) |
| AdSense publisher id | `ca-pub-` and 16 digits. It makes the Google line of `ads.txt`, and the consent tool's script address |
| Consent tool | **Google Privacy & messaging** (the plugin and Site load Google's consent script), or **None** (the site loads its own CMP) |
| Ad label (Arabic / English) | The label above every ad. Arabic default «إعلان», English "Advertisement" |
| Lazy load margins | How far from the viewport (in % of the screen) GPT fetches and renders a slot. The starter values are 200 and 100 |

Leave **Show ads on the public sites** off for now, and **Save**. Every save is a new version; the optional
**What changed** text is kept in the history. If someone else saved since you opened the page, the save is refused
(409): reload and apply your change again.

## 2. Slot types and GAM ad units (Slots tab)

A slot type is one kind of ad place. The page config turns each slot type a section shows into GPT slots.

| Field | Meaning |
| --- | --- |
| Code | The slot type's id, such as `top-banner`. Bidder parameters and deals refer to it |
| Kind | **Top banner** (after the article's title), **In the article** (between paragraphs), **Mobile anchor** (fixed at the bottom on phones, closable) |
| GAM ad unit | The ad unit path under the network, such as `{section}/top`. `{section}` becomes the page's section |
| Sizes | Sizes per screen width: a width, a colon, the sizes; breakpoints separated by `|`. Example: `0: 320x50 320x100 | 768: 728x90 970x250` |
| Space on mobile / desktop (px) | The height kept free before the ad arrives, so the page does not jump |

The full ad unit is `/{network code}/{path}`. With `{section}` in the path, the section key is the post's category
term id (what Site sends), or `general` when the post has none. So with the starter path `{section}/top`, a post in
section `42` asks for `/1234567/42/top`.

**In GAM**, create the ad units the paths produce, under **Inventory → Ad units**. You have two choices:

- keep `{section}` and create one ad unit per section key (and `general`), to see and sell each section apart;
- or use a fixed path such as `site/top`, create only those ad units, and target sections with the `section`
  key-value instead (step 4).

## 3. Sections (Sections tab)

A rule per section decides which slot types it shows. The rule `*` applies to every section without its own rule.

| Field | Meaning |
| --- | --- |
| Section | A term id, or `*` |
| Slot types | Which slot types the section shows |
| No ads | The section shows no ads at all |
| In-article every (paragraphs) | An in-article slot after every N paragraphs (1–50; default 4) |
| In-article at most | How many in-article slots (0–10; default 3) |

An in-article slot never follows the last paragraph. The `after` value in the page config is the paragraph it follows.

## 4. Key-values sent to GAM

Every slot gets these page-level key-values, which you can use in GAM for targeting and reports:

| Key | Value |
| --- | --- |
| `section` | The section key (term id, or `general`) |
| `lang` | The page's language, two letters (default `ar`) |
| `post` | The post's public id |

With header bidding on, Prebid adds its own keys (`hb_pb`, `hb_bidder`, …); see
[Header bidding](/ads-server/header-bidding/). To target or report by a key in GAM, define it first under
**Inventory → Key-values** (a GAM step outside this module).

## 5. Tiers, floors and the GAM sync

### Tiers and floors (Tiers and floors tab)

Floors are minimum CPMs in **US dollars, net of Google's share**.

- **Country tiers:** code, name and ISO country codes. A country is in one tier at most; countries not listed are in
  the **default tier**. The starter tiers are Saudi Arabia, Kuwait, UAE, Egypt, USA, Other Gulf (QA, BH, OM), Europe,
  and Rest of world (the default).
- **Floors:** tier × format (display or video) × size (`*` or like `300x250`) × device (any, mobile, desktop) → minimum
  CPM (0–1000 USD, two decimals). GAM takes **at most 5 floors per tier and device**; more are cut with a problem at sync
  time.

Start with the starter floor, **0.05 USD in every tier**, and measure for 2 to 4 weeks before raising it (see
[Measurement](/ads-server/header-bidding/#8-measure-then-raise-floors)). **Saving floors does not change GAM.** Run the
sync after.

### Sync the floors to GAM

The sync writes the floor table to GAM's **unified pricing rules** through the Ad Manager REST API (v1, Beta):

- one rule per tier and device, named `ads-server: {tier} {device}`, with up to 5 FLOOR subrules;
- a tier's rule targets its countries; the default tier's rule targets every country the others do not (it excludes
  them), so tiers never overlap;
- changed rules are patched, new ones created and activated, rules of removed tiers deactivated;
- **rules not named `ads-server: …` are never read for changes or touched.**

To set it up:

1. In Google Cloud, create a service account and enable the **Ad Manager API**.
2. In GAM, add the service account's email as an API user: **Admin → Global settings → API access**.
3. Give the key file's JSON to the host as a secret:

   ```
   Modules__Settings__ads__Ads__Gam__ServiceAccountJson=<the key file's JSON>
   ```

4. Open **Ads** → **GAM sync**. The status shows whether the key is set, the network, and the last run.
5. Run a **Dry run**. It lists every change (rule, change, floors) without making it.
6. When the list is right, **Sync to GAM** and confirm.

Every run is kept. Without the key the sync answers 503 and the tab says what is missing. GAM's error messages are
shown as they come. Countries are looked up by region code; device categories by display name (`Smartphone` for
mobile, `Desktop`).

## 6. Posts without ads (Posts without ads tab)

Some news should never carry ads. Enter the post's **public id** (the one in its address) and an optional reason, then
**Turn ads off**. The list shows who turned it off and since when; **Show ads again** removes it. Pages pick the
change up within Site's cache time (`Site:CacheSeconds`).

## 7. ads.txt

`/ads.txt` (and `/app-ads.txt`) on each site host is built by the Ads Server:

1. Google's line, made from the AdSense publisher id;
2. the **Extra ads.txt lines** from the Settings tab (one per line: SSPs, Amazon), without duplicates.

Add each SSP's line when you sign with it. Site serves the file on every host of the tenant, without a redirect.

## 8. Turn ads on

Back on **Settings**, switch **Show ads on the public sites** on and save. Open a post on the site:

- the page should have a `<script type="application/json" id="mud-ads-config">` block and `div.mud-ad` slot elements;
- after the consent banner is answered, GPT requests the slots. Unfilled slots collapse.

If a page shows nothing, see [Troubleshooting](/ads-server/troubleshooting/).
