---
title: Displays
description: A display is a template that shows a field's content, a tree of layout and value nodes per device, checked against the field and published in revisions. One shared renderer library serves Content, ContentDesigner, the site and the readers' apps.
---

> **Status: built in waves 1a to 9b** of the SEO rollout, in
> [`ModularBlazor.Module.DynamicFields`](https://github.com/soft-square-net/ModularBlazor.Module.DynamicFields)
> (`master`): the display model and its checks, drafts, revisions and publishing, `DynamicFields.Rendering`, the
> starter displays, the field builder's **Displays** tab, draft resolve, the rich-text hook, list displays and
> [page formats](/modules/content-designer/formats/). The repository's `docs/displays.md` is the full reference.
> Not built yet: installing starter displays into a tenant, and locked nodes.

A **display** is a template that shows a field's content: a declarative tree of layout and value nodes, checked against
the field and published with its own revisions. DynamicFields owns displays. Content, ContentDesigner, NewsRoom, the
public site and the readers' apps use them through one shared renderer library. Displays replaced ContentDesigner's
block templates and most of its hand-written block renderers.

## A display

- It belongs to one field and has a **key**, unique within that field: `card`, `teaser`, `list-item`, `full`,
  `full-visual`, …. It has a title in the user's languages.
- It holds a **Default tree**. **Mobile**, **Tablet**, **Desktop** and **AMP** trees are optional.
- Every tree is checked against the field. A `value` node must name one of the field's properties, and its *as* must
  fit that property's kind. A `children` node may name only fields the field's child rules allow.
- A display is not content: changing one never changes or re-validates a post.
- Limits: 200 nodes and 12 levels per tree, 50 displays per field.

```json
{
  "field": "block.image",
  "key": "card",
  "title": { "en": "Card", "ar": "بطاقة" },
  "fits": "^3",
  "trees": {
    "default": {
      "kind": "stack", "tokens": { "spacing": "sm" },
      "children": [
        { "kind": "value", "property": "image", "as": "image", "options": { "aspect": "16:9" } },
        { "kind": "value", "property": "caption", "as": "text", "if": { "has-value": "caption" } },
        { "kind": "value", "property": "credit", "as": "badge", "tokens": { "tone": "muted" } }
      ]
    },
    "amp": { "kind": "value", "property": "image", "as": "image" }
  }
}
```

## Nodes

Every node has a `kind` and a stable `id` (kept across revisions, so ContentDesigner's overrides can name it). It may
carry style `tokens` and an `if` condition.

| Kind | What it does |
| --- | --- |
| `stack`, `row`, `grid`, `media`, `divider` | Layout: one under another; side by side; in columns; media beside text; a line |
| `tabs`, `tab` | A strip of titles with the chosen page under it; `tabs` holds only `tab` nodes, each with a per-language `label` (see [Tabs and column span](#tabs-and-column-span)) |
| `link` | Wraps its children in a link to the content's page, or to a URL value. Terms, authors, files and addresses inside it are shown as text, and a `link` inside a `link` becomes a `span`, because HTML has no link in a link |
| `value` | Shows one property **as** something (below) |
| `children` | The content's child contents: `only`, `except`, `first`, a display per child field, `limit`. Stops at a depth of 8 and never renders a content inside itself |
| `text` | Static text in the user's languages ("Read more") |
| custom | Kinds a module registers with `[assembly: DisplayNode("embed", typeof(EmbedNode), Amp = …, Accepts = …)]`. An unknown kind saves with a warning and renders its values plainly |

| Property kind | *as* |
| --- | --- |
| Text | `heading`, `text`, `badge` |
| RichText | `rich` (sanitized markup), `excerpt` |
| Integer, Decimal | `number`, `rating` |
| Date, DateTime | `date` (`short`, `long`, `relative`, `formatted`) |
| Boolean | `badge`, shown only when yes |
| Asset | `image`, `video`, `video-player` (see [Video field](/modules/dynamic-fields/value-fields/#video-field-and-ad-breaks)), `audio`, `download` |
| Keyword, Term | `tags`, `chips` (linked) |
| Url | `link`, `embed` |
| Choice, Lookup | `text`, `badge` |
| User | `byline` (names resolved by the host) |

**`formatted`** takes a **Pattern** box for a .NET date pattern such as `dddd d MMMM yyyy hh:mm tt`, written in the
page's language like `short` and `long`. An empty or broken pattern gives `MM/dd/yyyy hh:mm tt` (`MM/dd/yyyy` for a
date). It is newer than the released `DynamicFields.Rendering` 1.0.0-preview.17: Content, ContentDesigner and SEO show
it only after a new release of the package and a version bump.

A page drawn from a display (`RenderMode.Page`) now has `data-mb-page` on its `<article>`, as designed pages do. MudTail's
picture limit, container-query breakpoints and scales depend on it, so the width, spacing and per-breakpoint tokens of
those pages now take effect and the pages can look different. Lists and AMP are unchanged.

A value hidden by a [field rule](/modules/dynamic-fields/field-rules/) is not shown by any display, and a calculated one
is computed again.

Conditions: `has-value`, `equals`, `not`, `all`, `any`. There is no device condition, because devices have their own
trees. A device without its own tree uses the nearest one: AMP → Mobile → Default, Tablet → Desktop → Default.

## Tabs and column span

**Tabs.** A `tabs` node draws a strip of titles and the open page under it. No script is needed (the public pages'
security policy allows none): a hidden radio button per page does the switching with CSS, and the arrow keys work. The
first page is open, every page is in the markup (search engines read them all, and print shows them all). A page whose
`if` fails loses its tab as well, so put a condition on a page whose values may be empty. AMP pages, and tabs inside a
`link`, show the pages one under another, each under its title. The server check refuses a `tabs` that holds anything
but `tab` nodes, a `tab` outside `tabs`, and a page without a title, and warns about tabs inside a link.

```json
{ "kind": "tabs", "children": [
  { "kind": "tab", "label": { "en": "Story", "ar": "القصة" }, "children": [ { "kind": "value", "property": "body", "as": "rich" } ] },
  { "kind": "tab", "label": { "en": "Photos", "ar": "الصور" }, "if": { "has-value": "image" }, "children": [ { "kind": "value", "property": "image", "as": "image" } ] }
] }
```

**Column span.** A node directly inside a `grid` may carry the token `span`: `1` to `12` columns, or `full` for the whole
row, as one value or one per screen size like `columns`. A span never adds columns: when the grid has fewer on some
screen size, the item takes the whole row there (so a title on 3 of 4 columns stands under the image on a phone). Outside
a grid the token does nothing and the check warns, as it does for a span wider than its grid. AMP pages ignore it: their
grid fits as many equal columns as there is room for.

**In the designer.** The Toolbox has **Tabs** (it comes with two pages) and **Tab page** (joins the tabs around the
selected node, or makes new tabs). Click a title to open its page, drop a block on a title to put it in that page, and
edit titles per language in Properties. A page cannot leave its tabs, and changing a layout to Tabs or back keeps what it
holds. For anything directly inside a grid, Properties has **Column span**, offering only the counts the grid has ("3 of
4") and "Whole row". A **By page width** tick box under Columns and under Column span opens one row per width: the
narrowest pages, then from 640, 768, 1024 and 1280 px of page content. Ticking it on a grid of 4 starts with 1 column on
narrow pages and 4 from 768 px, and unticking keeps the widest value. A value in brackets, such as "(4)", is taken from
the narrower width.

Checked in an Arabic demo with a trial display: adding, opening and dropping on tabs, saving, publishing, and the span
mirrored right to left and stacked on narrow previews. Not checked: the public markup on a live site, and AMP.
**To reach the public site**, Content, ContentDesigner and SEO need a `DynamicFields.Rendering` release with these
kinds (preview.20 draws Tabs, preview.21 the column span); an older renderer does not know them.

## Revisions and publishing

- A display has one **draft** and numbered **published revisions**. Each revision records the field versions it
  **fits** (such as `^3`). Publishing checks every tree against each of them.
- When a field version is published that a display does not fit, the display keeps serving older content. Content made
  with the new version falls back until a revision fits it.
- Publishing needs **`dynamicfields.displays`** and raises `dynamicfields.display-published.v1`.

| Route (under `/api/dynamicfields`) | Use |
| --- | --- |
| `GET /fields/{key}/displays`, `GET /fields/{key}/displays/{display}?revision=&draft=` | The field's displays; one display |
| `POST /fields/{key}/displays` | Create a new display as a draft only (needs `dynamicfields.displays.draft` or `.displays`; see [Template library](#template-library)) |
| `PUT /fields/{key}/displays/{display}/draft` | Save the draft (checked) |
| `POST /fields/{key}/displays/{display}/check?publishing=true` | A dry run of the checks; saves nothing |
| `POST /fields/{key}/displays/{display}/publish` | Publish the draft as a new revision |
| `DELETE /fields/{key}/displays/{display}` | Remove (refused while a placement or post kind names it) |
| `POST /displays/resolve[?displays=draft]` | Many displays at once, for renderers and caches. Drafts only for holders of `dynamicfields.displays`; never cached |

## Starter displays and the fallback

The starter library has `card`, `teaser`, `list-item` and `full` for the posts, `default` for each block, `full` for
`block.body` and `block.section`, and the [formats](/modules/content-designer/formats/) `full-visual`, `full-skim`,
`full-long-read` and `full-listen`. A tenant copies a starter display and edits the copy.

When a field has no display of its own for a request, the renderer falls back: **the tenant's display → the starter
display of that key → the field's starter layout** (its values in order, then its children).

A post's page resolves in this order: the post's own ContentDesigner design, the kind's default ContentDesigner
template, the kind's `full` display, the starter layout.

## The body tree

Post kinds hold **one `block.body`** (plus lead and related values) instead of the blocks directly. A body, or a
`block.section` inside it, holds inline blocks and references to the post's **shared contents**, in one order that
Content owns. A shared content in the body keeps its assignee, unit and review state.

## SEO roles

Some schema.org properties carry a role, and the renderer applies it, so a display cannot break it:

| Role | Properties | In a page display |
| --- | --- | --- |
| *title* | `headline` (or `name`) | Always the page's only `<h1>` |
| *lead image* | `image`, `thumbnailUrl` | `alt`, `width` and `height` set; loaded eagerly; every other image is lazy |
| *byline* | `author` | Shown, linked to the author pages the host gives |
| *date* | `datePublished`, `dateModified` | A `<time datetime>` with the same values as JSON-LD |

Every page key (`full` and `full-…`) must show all four in every tree; publishing one without them is an error. In
list displays the title is a heading at the level the list gives, never `<h1>`.

## Lists

`card` (image on top, for grids), `teaser` (square image beside the title) and `list-item` (small, for long lists)
show a post in a list. Each is a link to the post's page, with lazy images and dates that are never relative.
`DisplayPageRenderer.RenderListAsync` renders many posts with one display key and heading level. `SiteJsonLd` builds
`BreadcrumbList`, `ItemList` and `CollectionPage` for site pages. Content's
[public lists](/modules/contents/#public-addresses-lists-and-going-offline) use them.

## Rendering in other modules

**`DynamicFields.Rendering`** is a Razor class library with no UI framework dependency, holding the node renderers
for the web and AMP:

- **In a client module:** `<FieldDisplay Content="node" Display="card" Device="Mobile" />`. Displays are fetched
  through `POST /displays/resolve` and cached per tenant.
- **On the server:** Content's `GET /api/content/posts/{id}/render` and `GET /api/content/public/{publicId}/render`
  use it through `HtmlRenderer` (see [Rendering a post's page](/modules/contents/#rendering-a-posts-page)).

Hosts give the library what DynamicFields doesn't know: asset URLs (Storage), keyword and term names, user names and
links. An image's `width` and `height` come from Storage's image information, or from the file's size when that is
missing or zero; with neither they are left out. Renderers cache by tenant, field, display, revision, device, culture and content version, and drop a field's
pages on `dynamicfields.display-published.v1`.

## Template library

ContentDesigner's [Templates pane](/modules/content-designer/templates/) lists displays as field templates. All the
following metadata is optional, kept in the draft and in each published revision:

| Field | Meaning | Limits |
| --- | --- | --- |
| `description` | `{ "ar": …, "en": … }` | 300 characters per language |
| `tags` | Words of letters (any script) and digits joined by `-`, lower-cased | 12 |
| `previewAssetId` | A Storage file id used as the preview; without it a live or skeleton preview is drawn | |

A display's **origin** is derived: `starter` (installed by the starter library), `mine` (you created it) or `tenant`.

- `POST /fields/{key}/displays` creates a draft and never changes or publishes an existing display. Without a key, one
  is made from the English title. Page keys (`full*`) need `dynamicfields.displays`.
- The [lookup](/backend/lookups/) `dynamicfields.displays` filters by field, tags, views, AMP readiness, origin and
  published, and includes your own unpublished drafts. `dynamicfields.display-tags` lists the tags.
- Dialogs: `Module.DynamicFields/pick-display` (`picker:display`, needs `dynamicfields.read`) and
  `Module.DynamicFields/save-display-draft` (needs `dynamicfields.displays.draft` or `.displays`).
- The field builder's Displays tab has a **Template library** section for the description, tags and preview image.
- `DynamicFields.Rendering` draws skeleton previews with `<DisplaySkeleton>`.

## Editing

- **Built-in displays.** On a field nobody has customized, the Displays list and the preview show the built-in displays
  its pages use, each with a short description and **Customize**, which opens the tenant's own copy under the same key
  (nothing is saved until you save). A field the starter library does not know, such as a tenant's own post kind, is
  offered the starter posts' displays that fit it, and told its pages use the plain layout today. The formats
  (`full-skim`, `full-visual`, …) preview as a page. Not looked at in Arabic.
- **Save buttons and unsaved changes.** The display's bar (save, publish, revisions, devices) stays in view while you
  scroll (not pinned in windows lower than 560 px). The page header scrolls away on this tab, and the field's own save and
  publish buttons show only when the field itself has something to save, saying "Save the field's draft". Leaving with
  unsaved changes (to Builder, JSON, another page, or a reload) asks first, "Leave card without saving its changes?"; a
  new copy nobody edited asks nothing.
- **The field builder's Displays tab** is a docked designer: **Displays** and **Outline** at the start, the live
  **Preview** above **Problems** in the middle, **Properties**, **Details** and a one-click **Toolbox** at the end, and
  Save, Publish, revisions and the device choice in a bar above. A host without dock panels stacks the same parts.
  The preview is a design canvas: drag Toolbox items and nodes to place, move and nest them, select by click,
  double-click a text to edit it, Delete, Ctrl+D, Alt+arrows, undo and redo. Widths and spacing stay in Properties
  (no resize handles). Saving and publishing from this layout, and narrow screens, were not checked in a running app.
- **ContentDesigner's studio:** an **edit display** mode on a placement's canvas; it saves to the display's draft.
- **Content's post page:** a body outline (fold, drag, nest, "Add" offering only the fields each level allows) and a
  tray of shared contents not in the body yet.
