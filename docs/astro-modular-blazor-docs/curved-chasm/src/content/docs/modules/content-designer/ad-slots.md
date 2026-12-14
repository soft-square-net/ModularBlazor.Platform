---
title: Ad slots in designs
description: A designer places an ad slot block in a view. ContentDesigner writes a marker and checks it, the Ads Server says which slot types exist, and Module.Site turns the marker into an ad.
sidebar:
  order: 5
---

A design can hold **ad slot** blocks: a place in a view where the page shows an ad. Three modules share the work, and
none references another's code:

| Module | Does |
| --- | --- |
| ContentDesigner | The block, its marker and the design checks |
| [Ads Server](/ads-server/admin-guide/#slots) | The slot types a designer may place, and the Studio's **Ad slots** pane and block editor (its `Designer` client module, uploaded on **Client Modules**) |
| [Module.Site](/ads-server/site-integration/#slots-placed-in-a-design) | Turns markers into ads on the public page |

## Place a slot

You need **`ads.place`**. It is not implied by any other permission, including `ads.settings`. You also need an Own view
(a Linked view is copied first, with `contentdesigner.views`).

The pane, the block editor and the toolbox entry are used in the [new Studio](/modules/content-designer/studio/):

- the **Ad slots** pane lists the view's slots with kind, size, position and the count against the page limit, and adds,
  changes, moves and removes them, one undo step each. It is open in Designer and Admin, folded in Editor, and not in
  Writer. Without `ads.place` it is read only;
- the Toolbox offers the block under **Blocks from modules**;
- Properties edits the slot type (only placeable ones), the paragraph for an in-article slot (1 to 50) and the AMP size.

A new block goes where its kind belongs: a top banner at the start of the `main` region, a rail at the end of a
`side` or `aside` region if the view has one, the others in the selected region. On the canvas a slot is a striped,
captioned box as high as the reserved height.

The server also checks `ads.place` on every save or arrange of a view that adds, changes, moves, hides or removes such a
block (403 otherwise).

## The marker

The block stores `slot` (an Ads slot type code), `kind` (`top-banner`, `in-article`, `mobile-anchor`, `rail` or
`between`), `after`, `reserve` (pixels for mobile and desktop) and an optional `amp` size. Web pages get one empty
element, with no script and no style:

```html
<div class="cd-ad" data-ad-slot="top-banner" data-ad-kind="top-banner" data-ad-place="ad-slot-3" data-block-type="ad-slot" data-mb-template="ad-slot"></div>
```

An in-article slot with a paragraph also has `data-ad-after`. AMP pages get nothing yet. With no ads, the page looks as
it did. `GET /render/{publicId}?ads=none` leaves the slots out (any other value is a 400).

The published event carries `adSlots`: the count of ad blocks per page and kind.

## Checks

Run per view; a hidden block is not counted.

| Code | Level | When |
| --- | --- | --- |
| `ad-too-many` | warning | More than `ContentDesigner:Ads:MaxSlotsPerView` (default 6) |
| `ad-near-heading` | warning | Mobile: an ad other than a top banner right under the headline |
| `ad-anchor-many` | error | More than one mobile anchor |
| `ad-in-amp` | warning | The AMP view holds ad blocks |
| `ad-no-reserve` | warning | A top banner, in-article, rail or between slot with no reserved height |
| `ad-in-body-after` | warning | An in-article slot with no paragraph, or one beyond the body's paragraphs |

The Ads pane adds its own findings to Problems: `ad-unknown-slot`, `ad-not-placeable`, `ad-over-limit` and
`ad-kind-over-limit`. They are reported only while the pane is loaded, so a user without it (a Writer) does not see
them.

The Ads Server has its own page limit (`maxPlacedPerPage`), separate from `MaxSlotsPerView`.
