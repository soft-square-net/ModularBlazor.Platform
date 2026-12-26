---
title: Ad refresh
description: Reload an ad while it is in view, with the settings, the per-slot-type switch, the rules the browser follows and the warning to declare it to Google first.
sidebar:
  order: 7.2
---

:::danger[Declare refresh to Google first]
Refresh is **off by default**. Declare it to Google (Ad Manager or AdX) before turning it on: refreshing ads without
declaring it puts the account at risk. Keep it off in production until then. Nothing here was checked against Google's
real policy or real viewability measurement.
:::

## Settings

On **Ads → Slots** (English and Arabic):

| Setting | Meaning |
| --- | --- |
| **Ad refresh**: enabled | Off by default. Settings saved before refresh existed load as off |
| Seconds | Between two loads: 30 to 300, default 60 |
| Max | Refreshes per slot per page view: 1 to 5, default 3 |
| **Refreshable** (per slot type) | Off by default. Refresh runs only for slot types switched on |

A value out of range is refused on save with a message naming the range. It is never clamped.

## The page config

`refresh: { seconds, max }` is present only when refresh is on and at least one slot on the page carries
`refresh: true`. A slot gets the flag only when its slot type is refreshable and no enabled, in-date **direct** deal
covers that slot type for the page's section. Without the block, or on a slot without the flag, the plugin never
refreshes.

## What the browser does

The MudTail ads plugin follows these rules:

- The wait counts only time when at least half the slot is in view, the tab is visible and the window is focused. It
  pauses otherwise and resumes without restarting.
- The previous ad must have rendered (not empty) and been viewable.
- At least 30 seconds apart, and at most `max` refreshes per slot per page view.
- Only normal bid slots refresh: never sponsor, house, direct-deal, closed or empty slots.
- Every refresh re-reads consent and stops for good if an auction is no longer allowed, or the consent tool does not
  answer within 1.5 seconds.
- Each refresh runs a new auction. The house bidder does not take part.

Checked with fake clocks and in the local lab with 30 seconds and a maximum of 2: off by default, then requests at 4, 34
and 64 seconds, paused while scrolled out of view. The stops for an empty ad and for a changed consent answer were
tested only with fake clocks.
