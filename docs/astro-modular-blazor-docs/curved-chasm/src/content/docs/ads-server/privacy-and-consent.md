---
title: Privacy and consent
description: What runs before and after a reader's consent, what the Ads Server and the browser keep, and what the privacy policy must name.
sidebar:
  order: 10
---

This page collects the privacy rules the Ads Server, Module.Site and MudTail follow. It describes the software; it is
not legal advice. Have the privacy policy and any consent wording reviewed before ads or the sign-up go public.

## The consent tool

Ads use the IAB **TCF v2** framework. A tenant picks its consent tool (CMP) on **Ads** → **Settings**:

- **Google Privacy & messaging**: free, Google-certified, set up in the existing AdSense or GAM accounts. Site loads its
  script when the config has a publisher id.
- **None (the site loads its own)**: use another certified CMP that the site loads itself.

## Before and after consent

| Step | Before the reader answers | After |
| --- | --- | --- |
| The page | Shown at once; ads never block it | — |
| Slots | Keep their reserved space, empty | Filled, or collapsed when no ad comes |
| GPT (Google, vendor 755) | Waits | Personalised ads with full consent; **non-personalised or Limited Ads** when that is all the consent allows |
| Prebid auction | Not run | Run. With Limited Ads (no storage consent) the auction is **skipped**; otherwise Prebid's `tcfControl` enforces purposes and vendors **per bidder** |
| User IDs (G2.5) | Nothing loaded or stored | Each provider runs only with a **personalised TCF decision** (purposes 1, 3 and 4) **and its vendor's consent** |
| UID2 from the sign-up | Nothing | Only with an active sign-up record **and** a personalised TCF decision |

## What is sent and kept

| Data | Where | Holds |
| --- | --- | --- |
| Page config | Reader's browser | Page facts only: section, language, post id, slots. Nothing about the reader |
| Contextual signals (G2.5) | Bidders | The page's language, its tags and IAB categories. Nothing about the reader |
| Analytics report | Ads Server (`bid_stats`) | Counts per day, tier, bidder, slot type, size, outcome, CPM bucket, loss reason and deal. **No reader id, no IP, no cookie.** The tier comes from the CDN's country header |
| House campaign counts (G3) | Ads Server (`house_stats`) | Counts per day, campaign, creative, tier and slot type: `shown`, `click`, `won`, `lost`. **No address, no id, no cookie, nothing stored in the browser.** House ads and counts of our own ads in videos need no consent ([House campaigns](/ads-server/house-campaigns/), [Video ads](/ads-server/video-ads/)) |
| Forwarded calls | Module.Site → Ads Server | Only the country headers in `Site:Ads:ForwardHeaders`. The reader's cookies and other headers are not forwarded |
| Settings history | Ads Server (`policy_versions`) | Who changed the settings and when (staff accounts) |
| User IDs (G2.5) | Reader's browser (cookie or local storage, at most 30 days) | The provider's id or token |
| Newsletter sign-up | Audience service; reader's browser | See [User IDs and reader sign-up](/ads-server/user-ids/#what-is-stored-where). The email and its hash never reach a bidder |

GPT, Prebid and the bidders set their own cookies under the consent the reader gave; that is the vendors' processing,
covered by the CMP's vendor list.

## What the privacy policy must name

- Google (Ad Manager, AdSense) and the consent tool.
- Every SSP enabled on the **Bidders** tab.
- Every user ID provider turned on: SharedID is first-party; **ID5** and **UID2** involve third parties.
- The newsletter's ad ID use (UID2), with how to withdraw it, when the sign-up is on.

## Other rules the setup keeps

- **Better Ads Standards:** the mobile anchor stays under 30 % of the screen and can be closed; no pop-ups.
- **Google's code is not modified** (GPT, the consent tool).
- **Posts without ads:** sensitive news can be taken out of every ad; see
  [Posts without ads](/ads-server/admin-guide/#posts-without-ads).
- **The sign-up's consent wording is a draft.** Keep `Site:Audience:Enabled` and UID2 off until it is approved.
