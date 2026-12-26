---
title: ContentDesigner
description: The ContentDesigner runtime module. It arranges a post of a kind in four views (Mobile, Tablet, Desktop, AMP), checks them against the kind's schema, fills JSON-LD and renders the published post; the studio is unit-scoped and follows Content live.
---

> **Status: implemented** in the repository
> [`ModularBlazor.Module.ContentDesigner`](https://github.com/soft-square-net/ModularBlazor.Module.ContentDesigner)
> (branch `main`): the core and rendering (phase 4), the studio v1 and v2, hot reload on the live channel (6a), the
> newsroom content model (6b), the 3c fixes, DynamicFields warnings (PR #11), problem marks on the canvas (PR #12),
> **plain-text editing in place** (E1, PR #13), **Publish follows the NewsRoom project** and Platform preview.8 (6c,
> PRs #14 and #15), the **Arabic studio** (PR #16), and **public site addresses, studio images and the
> design-published event** (wave 6 B3, PR #17), editing content values (with a rich text editor), the
> [template library](/modules/content-designer/templates/), [independent views](/modules/content-designer/views/), the
> [new Studio](/modules/content-designer/studio/) and [ad slots](/modules/content-designer/ad-slots/), its design v1
> screens, the widget-area block and [field rules](/modules/content-designer/field-values/) (up to PR #165).

**ContentDesigner** is the newsroom's post designer. It opens a post of a known **kind** with the
[contents](/modules/contents/) its units work on, and arranges them in four **views**: Mobile, Tablet, Desktop and AMP.
It checks each view against the kind's DynamicFields schema, fills the JSON-LD, saves block and document templates,
and renders the published post as HTML and as an AMP page.

The module's id, route prefix and database schema are `contentdesigner`. Its permissions are `contentdesigner.read`,
`contentdesigner.arrange`, `contentdesigner.templates`, `contentdesigner.publish`, `contentdesigner.structure`,
`contentdesigner.views`, `contentdesigner.source` and `contentdesigner.layouts.manage`
(see [permissions](/modules/content-designer/permissions/)).

:::note[Since the SEO rollout (waves 4b–7a) and the Personalized Formatter (F1)]
- DynamicFields [displays](/modules/dynamic-fields/displays/) replaced block templates; canvas blocks render through
  their display, and the items part became the post's body.
- The studio has a canvas toolbar, overrides per view, **Save to display draft** and an **edit display** mode, text
  formatting, Focus and Full screen, and an inner dock with Properties (a property grid) and the Toolbox.
- It hosts Module.Seo's **SEO panel** and catches up at once when the panel saves the post's SEO values.
- A **Formats** panel suggests, previews and applies a post's page format: see
  [Page formats](/modules/content-designer/formats/).
:::

## The model

- A **post design** belongs to one Content post. It has a draft and, once published, a published state; both hold the
  four views. A view is a tree of **regions** (section, row, column; at most four deep) with **placements** of the
  post's parts: a root value of the kind (`prop:headline`), one content (`content:{id}`), or `items` (everything not
  placed by name).
- Regions and placements carry **theme tokens** only (width, align, spacing, tone, size, ...), never free CSS. Each
  view is Linked to another or has its own copy, with its own region tree: see
  [Views and pages per device](/modules/content-designer/views/).
- A post's **kind** is the key of its DynamicFields root post field (`post.news`, `post.article`, ... or a tenant's own
  kind), which also owns the kind's URL prefix. The migration `PostKindsAsFieldKeys` turned the old enum names into
  keys, and old names are still read as keys.
- **Document templates** (a design for a kind, one default per kind) and **block templates** (how one block field shows
  in a view).

**Checks** run on `POST .../design/check` and before every publish: parts exist, required values show in every view,
tokens match field styles, heading and reading order (warnings), AMP renderers and AMP rules, and DynamicFields
validates the post and builds its JSON-LD. Errors block publishing. Publishing pins the content revisions it was
checked against.

A post made before Contents gave new posts a root of their kind has a `legacy.basic` root. The check reports one clear
error for it: fill in the kind's values in Contents Management first.

Values follow their field's rules, and values or styles a field no longer has are kept until removed: see
[Field values in the Studio and on pages](/modules/content-designer/field-values/).

## Rights follow the unit and the shift

`arrange` and `publish` are checked on **this post**, with the caller's grants at that moment. A grant counts when its
scope is the post's unit or a unit above it (`unit:{id}`), the post's press or category (kept for compatibility), or
the whole tenant.

- Shift rights start at check-in and end at check-out, so the studio opens and closes with the shift. When rights end
  mid-edit, the studio shows **"Your shift ended"**: drafts are kept in the browser, rights are asked again every 15 s,
  and a refused save is retried. A retried save never overwrites a newer design.
- A post in **no unit yet** belongs to the moderator and the Desk: besides the ContentDesigner permission, the caller
  needs one of `ContentDesigner:UnitlessEditorPermissions` (default `newsroom.moderate,content.accept,content.publish`).
- Templates and the read routes (check, preview) are not unit-scoped.

`GET /posts/{postId}/rights` answers `canArrange`, `canPublish` and why not (`no-unit`, `no-right`, `post-hidden`).

## When Publish is allowed

Publishing a design needs `contentdesigner.publish` on the post (above), passing checks, and, where
[NewsRoom](/modules/newsroom/) runs, a post project in the right state. Unpublish, save, arrange and check are never
gated by the project.

| What NewsRoom says | Publish |
| --- | --- |
| Not installed (its routes answer 404), or the post has no project | allowed |
| The project is **InProduction**, **ReadyForDesk** or **Published** | allowed (Published: a design fix can be published again) |
| Any other state: Approved, NeedsModeration, **Scheduled**, Killed | **409** naming the state |
| No answer: unreachable, an error, or slower than 5 s | **503**, try again |
| It cannot be told whether the post has a project | **503** saying what to set up |

- Of several projects for one post, an InProduction or ReadyForDesk one opens publishing; a Published one does so only
  when it is the newest.
- NewsRoom lists only the projects the asker may see, so the module asks as its **service client** first. With NewsRoom
  installed, set `ServiceAuthority`, `ServiceClientId` and `ServiceClientSecret` to a
  [client of ContentDesigner's own](/backend/auth-implementation/#service-clients), and grant it `newsroom.projects`
  tenant-wide in each tenant.
- The same client renders public pages for visitors who are not signed in. Grant it `dynamicfields.read` tenant-wide
  too, with or without NewsRoom: without it those pages render without JSON-LD.
- Publishing a design again changes only the design (a new published version pinning the contents as they are now),
  not the post or its project.
- The studio shows the project and its state under the toolbar with a link to it, disables **Publish** and says why,
  and picks up a change through its 15-second rights check.

## The studio

The studio (`/contentdesigner/studio/{postId}`) is built on MudDock from UI.MudTail and its panels use the
[studio panel contract](/guides/studio-panels/). This section describes the classic route; the
[new Studio](/modules/content-designer/studio/) is a second route with its own shell and role workspaces.

- Canvas per view, drag and drop, focus mode, undo and redo, the block template library, AMP checks per block, and
  "add an existing content" from Content's shared library (filtered by unit).
- The **tray** shows each content's unit, work-item stage and assignee, with filters by state and unit. The header shows
  the post's unit and categories, read only.
- The **Problems** panel merges the designer's own findings with Content's refusals (`content.validation-failed` from
  the feed, the live nudge and 422 `problems`), deduplicated by node id, path and message. DynamicFields' `issues` are
  errors; its `warnings` (v2 phase 0) are shown as warnings and do not make a design invalid. An older DynamicFields
  sends none.
- **Problem marks**: after a Check, each part with a problem gets a dashed outline on the canvas, in the theme's error
  colour or warning colour (an error wins). A problem in a node inside a content marks that content block; a problem of
  another view does not mark the current one. Selecting a part with problems brings the Problems pane forward and
  narrows it to that part ("Only …" chip, **Show all**). Not checked in a browser yet.
- Studio titles name a selected rich text by its words (no tags, entities decoded, one line). Pictures drawn through a
  display on the canvas get Storage's short-lived links, renewed before they expire; nothing is saved or sent. The
  classic Studio mounts one dock at a time, so its panes are no longer drawn twice (seen once in five loads; not yet
  tried in a running app).
- The style tokens are the same table as DynamicFields' `StyleVocabulary` and MudTail's `_style-tokens.scss`; a test
  in each repository pins it.
- **Hot reload**: the studio joins Content's post [live topic](/backend/live-updates/) and reads the feed again until it
  reaches the nudged event (F2), or polls when the topic cannot be joined.
- **Editing plain text in place** (E1): a one-line DynamicFields Text value of the post's root (`prop:{key}`) or of a
  content can be edited on the canvas. The studio saves it through Content (`PUT /posts/{postId}/text`), so **Content
  decides who may**: the same right as **Edit values** on the post page. The edit is a new revision of that content; 409
  when the text changed meanwhile.
- **Editing other values**: content values are also edited on the canvas and in Properties, rich text with MudTail's
  editor. Everything is saved through Content, which decides who may (`PUT /posts/{postId}/contents/{contentId}/values`).
- **Images**: the canvas and the library preview ask Storage for a short-lived link to each file with the user's own
  token (`GET /api/storage/items/{id}/link?inline=true`), so each user sees what Storage lets them read. A refused file
  shows a placeholder. A link is never saved or published.
- **Panes from other modules**: NewsRoom's **Workflow status** pane shows the project's state, setup and draft errors,
  the bound workflow and a link. A layout saved before a pane existed hides it: **Reset layout** brings it back.
- **Studio language and direction** follow the user's UI culture (PR #89): the studio opens the post in that language
  (`ar` is right to left). Before this it always opened in `en`, left to right, in an Arabic UI. A language chosen in
  the studio's culture box, or the direction select, still overrides it.
- **Toolbar**: icon buttons (PR #90): Designs (back), Undo, Redo, Revert, Check, Save (with the unsaved-changes dot),
  Publish or Publish again, Unpublish, Workflow, Reset layout, and the focus and full screen buttons. Each button's name
  is its `aria-label`, and its tooltip starts with the same name, then the shortcut or the reason it is disabled
  (PRs #92, #93): "Nothing to undo", "Nothing to redo", "No changes since the last save", "Nothing to save", "Saving…",
  "Unsaved changes", or "You may not change this post now." on a locked post. The back, undo and redo arrows mirror in
  right-to-left.
- **Languages**: the studio, the Designs page, dialogs and messages are in English and Arabic (right to left). Messages
  from the server follow `Accept-Language`; without one, the platform's default culture, Arabic. Upload the client
  module again after an update: the platform reads the menu and pane titles at upload.

## Content locks in the studio

While Content's workflow switch is on and a live run uses a content (see
[Content-type workflows](/modules/newsroom/content-type-workflows/#content-lock)), the studio shows who holds its lock and
until when. It is read-only while someone else holds it, takes the lock when you start editing and refreshes your lock
while you edit. Typing does not take back a lock you lost; Content enforces the lock in any case. The run's progress is
in the [Workflow panel](/backend/workflow-changes/) (step 4c).

## API

Under `/api/contentdesigner`; every call except the render routes needs a signed-in caller in a tenant. Edits send
the `version` they read and get 409 if the design changed.

| Route | Does |
| --- | --- |
| `GET`, `POST`, `PUT`, `DELETE /posts/{postId}/design`; `PUT .../design/views/{view}` | Read, create, replace, delete a design, or arrange one view |
| `GET /posts/{postId}/workspace` | What the studio opens: post (unit, categories, URL prefix), contents (unit, stage, assignee, revisions), design, rights |
| `GET /posts/{postId}/rights`, `GET /kinds`, `GET /units` | Rights on the post; post kinds with URL prefixes; unit names for filters |
| `POST .../design/check`, `.../preview`, `.../publish`, `.../unpublish` | Check, preview, publish and take down |
| `/document-templates`, `/block-templates`, `POST .../save-as-template` | Templates |
| `POST .../design/apply-template?dryRun=true` | What applying a post template would change; saves nothing |
| `POST .../design/views/{view}/fork`, `/link`, `/resync`; `GET .../resync` | [View commands](/modules/content-designer/views/#api) |
| `GET`, `PUT /studio-settings`; `GET /studio-layouts`; `PUT`, `DELETE /studio-layouts/{workspace}` | [New Studio switch and tenant layouts](/modules/content-designer/studio/) |
| `GET /library`, `POST /posts/{postId}/contents` | Content's shared library; add a content to the post |
| `PUT /posts/{postId}/text` `{ part, key?, text, expected?, culture? }` | Edit one plain text value in place, through Content |
| `GET /render/{publicId}`, `GET /render/{publicId}/amp` | Anonymous: the published post as HTML (`?view=`, `?ads=none`) or AMP |

Every route that takes `views` answers **400** when they are missing or incomplete.

## Public pages and addresses

- **Addresses.** With `ContentDesigner:SiteBaseUrl` set, `rel=canonical` and the JSON-LD `url` are the site's address
  plus Content's `canonicalPath` (`/{prefix}/{slug}`), and `rel=amphtml` is `/amp/{publicId}/{slug}` on the site. The
  [Site](/modules/site/) module serves both. `{tenant}` in `SiteBaseUrl`, `AmpUrlTemplate` and `AssetUrlTemplate` is the
  tenant the server resolved.
- **Images on published pages.** The default `AssetUrlTemplate` is Storage's download route, which needs a token, so
  readers see no images. Keep publication images in a **public Storage folder** and set `AssetUrlTemplate` to
  `/api/storage/public/{tenant}/{id}`. Anyone with a file's id can read a public-folder file, even before the post is
  published.
- **Private images are refused (PR #94).** A post whose image sits in a private Storage folder used to pass **Check**
  and publish, and readers saw a broken picture (the public address answers 404). One rule, `PublicAssetCheck` (code
  `asset-private`), now runs in two places:
  - **Studio's Check**: an **error** on the value's node, "The image in 'image' is in a private folder (or was deleted)
    … Move the file to a public folder in Storage, or pick another one."
  - **Content's publish gate**: the module provides a publish check named `design` (the platform's `IPublishCheck`),
    which returns a `blocks` finding with the node and property to fix.

  It reads every `Asset` value of the post (root and blocks, any depth; Storage ids only, up to 40) and asks for each
  file at the page's own address, `ContentDesigner:AssetUrlTemplate`, through the gateway **without a token** and
  without following Storage's redirect, so it answers as an anonymous reader would. 2xx or 3xx: public. 404, 410 or 403:
  an error. 401 (the default template needs sign-in) and a template that is not a gateway path (a CDN): **not checked**,
  so set `AssetUrlTemplate` to `/api/storage/public/{tenant}/{id}` for the check to mean anything. If Storage does not
  answer, Studio shows one warning and the publish check reports "not answered", so publishing waits. Images placed
  only inside rich text are not checked.
- **Author links.** A byline written as text links to the author's page, in the body (`<a rel="author">`) and as `url` on
  the JSON-LD author. `ContentDesigner:AuthorUrlTemplate` defaults to `/{language}/authors/{slug}` (placeholders
  `{slug}`, `{language}`, `{tenant}`; a path goes after `SiteBaseUrl`), the Site module's author page. Without
  `SiteBaseUrl`, or with an empty setting, the byline stays text. Only root text values whose schema.org property is
  `author` are linked, not User-value bylines or values inside blocks. A name with no author record leads to a 404, so
  deploy Content's author pages first.
- **Block display.** Blocks can be drawn through Dynamic Fields displays: see
  [Published pages drawn through displays](/modules/content-designer/views/#published-pages-drawn-through-displays)
  (setting `drawDisplays`, off by default).
- **Event.** `contentdesigner.design-published.v1` `{ postId, publicId, change: "published" | "withdrawn", cultures,
  version, designId, at }` goes through the outbox on publish, unpublish and deleting a published design. It says
  nothing about the post: a consumer asks Content whether the post is published and reads the render routes again.
- **Cache.** Rendered pages are cached per tenant, post, culture and AMP for `RenderCacheMinutes` (10). A new publish,
  title, address or document is a new key; a block template or settings edit shows when the page expires.

The designer reads Content, DynamicFields and Organization over HTTP through the gateway with the caller's token, never
in process. Organization is optional: without it the studio shows ids instead of unit and member names.

## Content editing rights

The Studio always saves through Content's own endpoints, so it never bypasses Content's rights. Style tokens are
allowed to whoever may arrange the post. Rich text has two permissions, `content.richtext.basic` and
`content.richtext.full`, which Content enforces and cleans on save.

See [NewsRoom](/modules/newsroom/) for the flow these panes belong to.
