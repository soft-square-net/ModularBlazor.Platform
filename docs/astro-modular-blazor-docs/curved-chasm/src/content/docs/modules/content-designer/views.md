---
title: Views and pages per device
description: A design has four views. Each is Linked to another view or has its Own copy, you fork, link and re-sync them, and the published post gets one responsive page or one page per distinct arrangement.
sidebar:
  order: 3
---

A design has four views: **Mobile**, **Tablet**, **Desktop** and **AMP**. Each one is either:

- **Linked**: it follows a base view and shows its design;
- **Own**: it has a design of its own, copied from a base that it can be re-synced with.

A new design starts with Mobile as the base and the other three Linked to it. Designs made before this model are
migrated when they are read, and what each view showed is kept.

## The edit rule

An edit changes the view you are in and every view Linked to it, and nothing else. A Linked view gets its own copy on
its first edit. In the Studio, Properties lists the views an edit reaches (**Applies to**).

## Commands

The view tabs show each view's mode, and a dot on an Own view whose base changed. A tab's menu has:

| Command | What it does |
| --- | --- |
| **Own copy** | The Linked view gets its own copy of what it shows |
| **Copy from** another view | An Own view takes a new copy (it asks first) |
| **Link to** another view | The view drops its own layout and follows that view. A link that would loop is not offered |
| **Re-sync with the base** | Opens a window with the base's changes since the copy; you take only the ones you pick |

Each command is one undo step. In the re-sync window, changes that conflict with the view's own edits start unpicked,
and a change the view already has is marked as such. These commands need `contentdesigner.views` and
`contentdesigner.arrange` (see [permissions](/modules/content-designer/permissions/)).

The [new Studio](/modules/content-designer/studio/) also has an **All views** pane (Designer and Admin): a frame per
view and a table of parts against views (shown, hidden, not placed, or with settings of its own).

## API

Under `/api/contentdesigner/posts/{postId}/design/views/{view}`; `{view}` is `mobile`, `tablet`, `desktop` or `amp`.

| Route | Body | Needs |
| --- | --- | --- |
| `POST .../fork` | `{ version, from? }` | `views`, `arrange` |
| `POST .../link` | `{ version, base }` | `views`, `arrange` |
| `GET .../resync` | | `read` |
| `POST .../resync` | `{ version, changes? }` (no `changes`: all without a conflict) | `views`, `arrange` |

## Pages per device

Publishing builds one page per **distinct arrangement** of Mobile, Tablet and Desktop.

- While the three share the same regions and every part is in the same region, they merge into **one responsive page**.
  Order, hidden, span and style tokens may still differ.
- Otherwise each distinct arrangement is its own page, named after the first view that shows it: `mobile` first, then
  `tablet` and `desktop` if they differ.

| Request | Answer |
| --- | --- |
| `GET /render/{publicId}` | The responsive page, or the Mobile page when the views differ |
| `GET /render/{publicId}?view=mobile\|tablet\|desktop` | The page that view is served (any other value: 400) |
| `GET /render/{publicId}/amp` | The AMP page, unchanged |

Both render routes send the header **`X-Design-Outputs`**: `responsive`, or the distinct pages (`mobile,desktop`). The
`contentdesigner.design-published.v1` event carries the same list as `outputs`. All pages share the same head (title,
canonical, `hreflang`, Open Graph, JSON-LD). [Module.Site](/modules/site/#pages-per-device) picks the page for the
reader's device.

A check warns (`mobile-missing`) when Mobile lacks a block that Desktop shows.
