---
title: Troubleshooting
description: Symptoms, causes and fixes for pages without ads, empty slots, the GAM sync, Prebid Server, floors and measurement.
sidebar:
  order: 12
---

Start with the page's config. Open the post page and look for `<script type="application/json" id="mud-ads-config">`.
If it is missing, the problem is on the server side; if it is there, it is in the browser. You can also ask the Ads
Server directly, as Site does:

```
GET /api/ads/public/page?post={publicId}&section={termId}&lang=ar     (with X-Tenant: <tenant>)
```

## The page has no ads at all

| Symptom | Cause | Fix |
| --- | --- | --- |
| 404 problem `No ads: …off` | **Show ads on the public sites** is off | Turn it on (Settings) |
| `No ads: …not configured` | No GAM network code | Enter it (Settings) |
| `No ads: …post off` | The post is on **Posts without ads** | Remove it if that was a mistake |
| `No ads: …section off` | The section's rule is **No ads**, or there is no rule and no `*` | Fix the rule (Sections) |
| `No ads: …no slots` | The rule names slot types that do not exist | Fix the rule or add the slot type |
| A plain 404 or 401 | The module is not installed or not active for the tenant | Install and activate it ([Install](/ads-server/install/)) |
| The config is fine but Site adds nothing | `Site:Ads:Enabled` is `false` on the host, or the page is the AMP page (never has ads) | Check the host setting |
| An ads-off change has not shown yet | Site caches answers for `Site:CacheSeconds` | Wait that long |
| The page is a designed page with a policy of its own | ContentDesigner pages carry no policy of the site | Add GPT's and the consent tool's sources to that policy |

## Slots stay empty

| Symptom | Cause | Fix |
| --- | --- | --- |
| Slots keep their space, nothing loads | The consent banner has not been answered | Answer it; ads wait for consent |
| `data-state="empty"`, `ad:empty` with `no-fill` | GAM had nothing to serve | Normal at times. Check the ad unit exists in GAM and has delivering line items or AdSense |
| Every slot empty on a new section | The ad unit `/{network}/{section}/…` does not exist in GAM | Create it, or use a fixed ad unit path and the `section` key-value ([step 2](/ads-server/google-ad-manager/#2-slot-types-and-gam-ad-units-slots-tab)) |
| Console shows blocked scripts | The page's Content-Security-Policy | See [the policy Site uses](/ads-server/site-integration/#content-security-policy) |
| Nothing at all in a reader's browser | An ad blocker blocks GPT and Prebid | Expected; the page still works |
| The anchor shows on desktop | It does not: the anchor is for phones only | Check the screen width |

## The GAM sync

| Symptom | Cause | Fix |
| --- | --- | --- |
| 503, "the host has no GAM service account key" | `Modules__Settings__ads__Ads__Gam__ServiceAccountJson` is not set on the host | Set it ([GAM sync](/ads-server/google-ad-manager/#sync-the-floors-to-gam)) |
| GAM refuses with a permission error | The service account is not an API user in the network, or the Ad Manager API is not enabled | Add it under Admin → Global settings → API access |
| A problem says floors were cut | More than 5 floors for one tier and device | Merge floors; GAM takes 5 per rule |
| Rules you made by hand did not change | Only rules named `ads-server: …` are touched | Intended |
| GAM's prices differ from the table | Floors were saved but not synced | Run the sync after every floor change |

## Header bidding

| Symptom | Cause | Fix |
| --- | --- | --- |
| Save refused: "Header bidding can be on only with at least one enabled bidder" | No enabled bidder | Add or enable one |
| Save refused about timeouts | PBS's timeout must be below the bidder timeout, and the bidder timeout below the failsafe | Keep PBS 200–300 ms below the bidder timeout |
| `ad:auction` with `failsafe` on every page | Prebid did not load or bidders never answered | Check `mudtail.prebid.js` loads, and the bidders' timeouts |
| A browser bidder never bids | Its adapter is not in the Prebid build | Add it to `BROWSER_BIDDERS` and rebuild `mudtail.prebid.js` |
| Server bidders never bid | The auction does not include them, or does not reach Prebid Server. The page sends the bidders and their parameters itself and reads no stored request | Give the bidder parameters for the slot type (or `*`); check the **Prebid Server address**, that the page's Content Security Policy allows it, that PBS has the bidder's adapter enabled, and the reader's consent |
| Every viewer gets the default tier's floors | The CDN's country header does not reach the Ads Server | Set **Country header**, and make sure it is in `Site:Ads:ForwardHeaders` |
| Many bids "below floor" | Floors too high for the demand | See Measurement; lower one step at a time |
| Wins in Prebid but GAM serves others | Missing or wrong Prebid line items | Compare GAM with the **GAM line items** plan |
| Many bids lost to Google (G2.5) | AdSense or AdX paid more | Normal; watch revenue per 1,000 page views |

## Measurement

| Symptom | Cause | Fix |
| --- | --- | --- |
| "No auction results yet" | Header bidding is off, the sample is low, or the analytics calls fail | Check `/_ads/analytics` answers 204 |
| Suggested floor says *not enough data* | Under 200 estimated wins for the tier | Wait, or raise the analytics sample |
| Events seem to be missing | Unknown bidders, slot types or sizes are skipped; a report is at most 40 events and 8 KB | Check the bidder codes and slot types match the settings |

## The admin pages

| Symptom | Cause | Fix |
| --- | --- | --- |
| Save answers 409 | Someone saved since you loaded the page | **Reload** and apply your change again |
| A tab shows "forbidden" | Missing permission | `ads.settings`, `ads.posts` or `ads.reports` ([Permissions](/ads-server/install/#6-permissions)) |
| The Ads menu entry is missing | The client parts are not installed, or the API client was uploaded after the admin module | Upload the API client first, then the admin module |
