---
title: Video ads
description: "Ads in videos (G4): the Video ads admin page, the ad plan and event calls, who fills a break, Google IMA, counting our own ads without consent, and what is still missing."
sidebar:
  order: 7.3
---

The Ads Server fills the ad breaks of a video played by MudTail's [video player](/guides/mudtail-video/): the player asks
for an **ad plan** and plays it. It is **off until the Video ads page turns it on**, and settings saved before G4 read as
off. There is no database change.

:::caution[Not verified]
Checked with the real player in Chromium, with Google's public sample tags in place of a real Ad Manager network. Not
tried with a real network, Safari, iOS or Firefox. The Arabic texts need an Arabic editor's review.
:::

## Admin

**Ads → Video ads** (`/ads/videos`, permission `ads.settings`), in English and Arabic: breaks per section (before, after,
at a time such as `1:30`, or at a share such as `50%`, or a banner over the video), rules for longer videos only,
sections without ads in videos, the skip button and the time between breaks. A video gets, of its section's rules, the
one with the highest minimum length it reaches, else the same from the rules for `*`. A section or post without ads has
no ads in its videos either.

Videos have two slot types of their own: `video` (stops the video, before, in or after it) and `video-overlay` (a
banner over it). Campaigns, direct deals and reports use them like any slot type, but the page config, the designer's
panes and the banner line items leave them out. Settings saved before G4 have neither: the page offers to add them. A
campaign that names no slot types runs in videos too, **but only with a creative of a size those slot types list**
(`video`: 640x360, 1280x720, 1920x1080; `video-overlay`: 320x50, 468x60, 728x90).

## Calls

Anonymous, under `/api/ads/public`; Module.Site forwards them as `/_ads/plan` and `/_ads/video-events`.

| Call | What |
| --- | --- |
| `GET /plan?section=&lang=&post=&duration=&device=&page=` | The plan (`mudtail-ad-plan`, version 1), `private, no-store`. **204** when the video has no ads. `duration` is in seconds (leave it out for a live stream). `page` is the page's https address, which Google wants as `description_url` |
| `POST /video-events` | The player's own report. Impressions and clicks of our ads count in the house counters as `shown` and `click`, so goals, pacing and reports include videos. Everything else is ignored. At most 200 events, 32 KB |

## Who fills a break

Each break is filled as the page's slots are ([who fills a slot](/ads-server/house-campaigns/#who-fills-a-slot-g3b)),
and the plan says so in `filled`:

1. `sponsor`: a sponsorship that booked the slot type.
2. `house`: a CPM campaign, where house always wins or Google is switched off for videos.
3. `auction`: Google Ad Manager's VAST tag for the slot type's ad unit (an `ima` ad, played with Google's IMA SDK), with
   the best CPM campaign behind it as a `fallbackOnly` ad. The player shows that one when the viewer did not agree to
   ads, or Google has no ad, is blocked or is late (8 seconds).

Google never fills an overlay. A break nobody can fill is left out. The policy (`minGap`, `skipAfter`, `maxNonSkippable`)
goes with every plan. An ad's id is `{slot type}:{creative}`, or `google`.

## Consent

Without `consent.ads` the player requests nothing from Google. Our own ads need no consent: the player counts their
impression and click (`video:12` style ids) and sends only `{event, adId}` to `reportUrl`, with no cookie, no referrer,
no time and nothing else about the viewer. Withdrawing consent cuts the waiting queue down to those counts. A preview
sends nothing. See [the video guide](/guides/mudtail-video/#counting-our-own-ads).

## Site

Module.Site forwards the two calls and gives the player `data-ad-plan-src`, `data-report-url` and the consent answer on
published pages, so a video on a published page can play an ad plan. See the Site README. Not verified on a live site.

## Not there yet

MP4 ad creatives (pictures only so far), breaks edited per video, caps per viewer, Prebid and VMAP for video. CPM
campaigns therefore do not bid against Google in a video: they stand behind it.
