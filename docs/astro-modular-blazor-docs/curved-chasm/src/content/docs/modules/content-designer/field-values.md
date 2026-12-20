---
title: Field values in the Studio and on pages
description: How ContentDesigner applies field rules on the canvas and published pages, what happens to values and styles a field no longer has, and what recipe and video posts need to publish.
sidebar:
  order: 6
---

ContentDesigner renders and edits values defined by [Dynamic Fields](/modules/dynamic-fields/). Content saves them and
decides who may.

## Field rules on pages and the canvas

A [field rule](/modules/dynamic-fields/field-rules/) can calculate, hide or lock a value.

- A designed page (web, AMP, draft preview) leaves a hidden value out of its body, head and JSON-LD, and shows a
  calculated value as computed, whatever is stored.
- The Studio canvas, tiles and template previews draw the post the same way. Forms keep showing what Content holds. When
  Dynamic Fields does not answer, the canvas draws the stored values.
- Publishing a design keeps the field versions the post uses, so hidden values stay hidden while Dynamic Fields cannot be
  read. A design cannot be published while they cannot be read (503). If the post has moved to a field version the design
  does not know and Dynamic Fields cannot be read, a content of that version is left out, and an unknown post kind version
  answers 503.

## Field rules while editing

- A calculated, locked or hidden text cannot be typed on the canvas. A double-click says why.
- A values save (the editor dialog, or Properties) is refused when it changes a locked value, sets a hidden one, or types
  over a calculated one. A hidden value left out of the save is kept, with its translation.
- In a translated language, values the translated view hides are kept, and the post's calculated values are worked out
  again from its own language.

## Values and styles the field no longer has

A content can hold a value or style that its field version no longer defines. A save keeps it. Content refuses to send
such a content for review or to publish the post until it is removed.

- Remove it with **Remove the value…** or **Remove the style…**, on the finding in Problems or in Properties under
  **Values the field no longer has** and **Styles the field no longer has**. Both ask first and show what goes.
- A value's translations go with it, in every post that uses the content. A published page keeps it until the post is
  published again.
- What you typed and have not applied holds the removal back. If somebody else removes such a value while you edit, your
  text is still saved.
- A change somebody else made to one of the field's own values or styles is a conflict (409): nothing is saved.

This covers contents; values of this kind in nested child nodes and in the post's own values are not listed.

## Other rendering behavior

- A yes-or-no value shows as Yes or No, or نعم or لا on an Arabic page, not `true` or `false`.
- Rich text placed by the default design (such as a recipe's instructions) is shown formatted.
- A **recipe** publishes titled by its `name`, and a **video** may give `uploadDate` for `datePublished` and
  `thumbnailUrl` for `image`, because the kind maps those values so. Neither was checked in a running app.
- Problems shows Content's reasons when it refuses a step with 422.

## Published pages and Dynamic Fields views

Published pages draw blocks with ContentDesigner's own renderers, while the canvas uses
[displays](/modules/dynamic-fields/displays/), so a layout or date format set in a display can differ on the live page.
Making published pages use displays is a **plan**. Only its first step, sharing the display choice and block markup
between canvas and server, is on `main`, and published pages are unchanged.

## When upgrading

- Apply the module's migrations (`PublishedFieldVersions`; on Oracle also `OracleLongJson`, which lets long designs be
  saved).
- Once per tenant, keep field rules with designs published earlier:
  `POST /api/contentdesigner/designs/backfill-field-rules?dryRun=true`, then without `dryRun`, then with `?after={next}`
  until `next` is null. It needs `contentdesigner.publish` on the posts and `dynamicfields.read`. A design it skips is
  listed with the reason; publishing it again also covers it.
