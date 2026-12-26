---
title: Contents
description: Domain boundaries and design for tenant-scoped posts whose type-specific payloads are defined by Dynamic Fields forms.
---

> **Status: implemented** in the repository
> [`ModularBlazor.Module.Content`](https://github.com/soft-square-net/ModularBlazor.Module.Content)
> (branch `main`): wave 4 C1–C4 and the 3c fixes, the wave 5 cutover (E3, PR #16), and wave 6: server-computed post
> actions, the content item page and the work-item declaration (PRs #17, #18), **New content** (PR #19), **going live**
> (resolve by address, redirects, unpublish, the published list and publication events, PRs #20, #21) and translated
> plain bodies (PR #22). It needs Platform **preview.9** or later. `Content.Contracts` 1.0.0-preview.2 is tagged.

The **Contents** module owns the company's editorial posts and the rules that govern them. A post has a stable Contents-owned envelope (tenant, press, category, author, state, revision, scheduling, and publication data) and a versioned document (`content` and `style` JSON plus nested child nodes) whose `content` is meant to be validated against an immutable form version from **Dynamic Fields**. Post forms can define articles, video posts, image posts, document posts, albums, or mixed posts containing ordered paragraph/image/video/document blocks.

In this strategy, **Post** is the Contents aggregate for any editorial item, whether it is a video, paragraph-led article, document, image, album, or mixed composition. Dynamic Fields defines payload shape and validation, not the Post identity, editorial lifecycle, authorization, or media storage.

This is a domain module, not a generic file store or workflow engine. It can be omitted from an ERP deployment without changing Identity, Tenancy, or unrelated modules. Shifts and Elsa are optional collaborators; the Content module remains the authority for content state even when neither is deployed.

## Agreed boundaries

| Concern | Owner | Boundary |
| --- | --- | --- |
| Global accounts, authentication, tenant membership | Identity service | Content stores stable actor IDs, never credentials or account copies. |
| Company/tenant directory and tenant resolution | Tenancy and host | Every query and mutation runs inside one resolved tenant. |
| Presses, categories, posts, payload-version references, editorial state, revisions, and history | Contents | The module validates all post-level invariants and transitions. |
| Published form definitions, nested payload schemas, reusable fields, and payload validation | Dynamic Fields | It validates versioned payload JSON; it does not own posts or their submitted values. |
| Org units (Org → Sector → Department → Section), their members and the categories each Section serves | [Organization](/modules/organization/) | Contents stores a post's and a content's unit id and path; it never owns units. |
| Rota, shift clock, check-in/out, shift grants on unit scopes | [Shifts](/modules/shifts/) | It produces time-bounded grants (from check-in to check-out); it does not own Post data. |
| Proposals, post projects, routing to a Section | [NewsRoom](/modules/newsroom/) | It asks Contents to create the draft posts; Contents keeps their state. |
| Workflows, delayed assignment, deadlines, the content sub-workflows | [Elsa](/modules/elsa/) | Elsa requests operations from Contents and Shifts APIs; it does not update their databases directly. Contents publishes its own due posts and hands reviews back with its clock. |
| The public pages | [Site](/modules/site/), [Readers](/modules/readers/) | They read Contents' anonymous, published-only routes and events. |

Modules communicate through contracts and HTTP APIs. They do not share a `DbContext`, join each other's tables, or take cross-module database dependencies. In an all-in-one deployment, calls may be routed through a local gateway; in a distributed deployment, they use the service routes. The module boundaries stay the same in both modes.

## Recommended section structure

- [Posts, dynamic forms, and structure rules](/modules/contents/posts/) defines the Post envelope, form-defined payloads, invariants, and authorization checks.
- [Workflow and module integrations](/modules/contents/workflow-and-integrations/) describes the authoring lifecycle, Shifts/Elsa responsibilities, deployment choices, and rollout sequence.

Contents selects the published form version for each post kind and persists that version reference with its payload. The optional [Dynamic Fields module](/modules/dynamic-fields/) owns the definitions and validation; Contents owns the post values and lifecycle.

For canonical topics/entities, multilingual aliases, and tag resolution, see the [Keywords module](/modules/keyword/) and the [Taxonomies module](/modules/taxonomies/). Contents remains the authority for tags assigned to each Post.

The existing [authentication and authorization design](/backend/auth-design/) records the agreed identity, grant, and shift workflow decisions. This section focuses on the Content module's own domain and its contracts with those modules.

## What exists versus what is planned

The code (repository `ModularBlazor.Module.Content`, module `content`) already has:

- **Clean Architecture layers** (see the [template](/backend/module-template-clean-architecture/)):
  `WebApi.Modules.Content.Core` (the `PostAggregate`, `PressAggregate` and `CategoryAggregate`),
  `WebApi.Modules.Content.UseCases` (Mediator commands and queries returning an Ardalis `Result`),
  `WebApi.Modules.Content.Infrastructure` (`ContentDbContext`, tenant migrations) and `WebApi.Modules.Content.Web`
  (the entry assembly, one REPR endpoint per route). Its build output is what you upload.

- **The `Post` aggregate**, whose **kind is a DynamicFields root post field key** (`post.article`, `post.news`, `post.review`, `post.video`, ... or a tenant's own). The database still uses the deployed names: table `articles`, the kind in column `Type`, history in `article_history`. See [Post kinds and URLs](#post-kinds-and-urls).
- **Shared contents.** A post references contents from a shared library (`ContentItem`: paragraph, image, video, ...). Each content has its own stage in a pipeline stored as data, and the post pins the accepted versions. Every change is written to a change feed (`GET /events?after=`).
- **Categories and units.** A post has a primary category and up to 20 categories in its press, and may belong to an [Organization](/modules/organization/) unit. See [Categories and units](#categories-and-units).
- **Work items, guards and events.** Each content is a [work item](/backend/work-items/); DynamicFields checks the content before review and the post before approve, schedule and publish; every change goes out as an [integration event](/backend/integration-events/). See [Work items, checks and events](#work-items-checks-and-events).
- **A stable public ID.** Every new Post gets a random `PublicId`. Rows that existed before migration `AddPostDocumentAndPublicId` were backfilled with `legacy-{Id}`, the permalink they already had.
- **A versioned Post document.** `SchemaId` and `SchemaVersion` identify the field contract. `DocumentJson` holds a `PostDocument` with separate `content` and `style` JSON objects and a tree of nested `PostNode` children (see [Post document](/modules/contents/posts/#post-document-implemented)). A new post gets a root of its kind, with `headline` taken from the title; its values are edited with `PUT /posts/{id}/root`.
- **A published snapshot.** Publishing copies the title, body and document into `PublishedTitle`, `PublishedBody` and `PublishedDocumentJson`. Anonymous readers get only that snapshot from `GET /api/content/public/{publicId}`.
- **The newsroom workflow**, its permissions and the `Content:Newsroom:WorkflowOwnsAssignment` setting. See [Workflow and module integrations](/modules/contents/workflow-and-integrations/#serviceapi-boundary).
- **The pages.** **Contents Management** (`/contents`) lists posts and contents ("Assigned to me" or "All I can see"). The **post page** offers only the buttons the server says the caller may use (`actions`), including **New content** (a block the post's kind allows, created attached to the post), **Unschedule**, **Unpublish…** and **Body in {language}**. The **content item page** (`contents/items/{id}`, a stable address other modules link to) shows one item's values, review note, history, pipeline steps and assignment. A refused save reopens the dialog with what was typed. A content item opened from a post shows **Back to the post**
  (otherwise it goes back to the post the content was written for).
- **Content types and authors.** **Content types** (`/contents/types`), **Authors** (`/contents/authors`) and **Post
  kinds & addresses** (`/contents/kinds`); see [Content types](#content-types) and [Authors](#authors).
- **My work.** The manifest declares the work-item type `content` (page `contents/items/{id}`, closed state `accepted`), and archiving or deleting a content publishes `content.work-item-removed.v1`. See [My work](/backend/my-work/).
- **Going live.** Published addresses with redirects and "gone", a published list for sitemaps, unpublish and takedown, and the publication events. See [Public permalink](/modules/contents/posts/#public-permalink).
- **Live updates and a lookup.** The post topic is declared with `LiveTopic.AnyOf("post", ...)` (author plus every permission that can see a post), and the `content.categories` [lookup](/backend/lookups/) lists a press's categories in Arabic and English.
- **`Content.Contracts`**, the published package (`soft.square.net.Content.Contracts` 1.0.0-preview.1): event types and records, `ContentWorkItems`, `ContentLiveTopic`. The module itself runs on a Platform **preview.8** host.
- **The browser side**, as two client modules:
  - `WebApi.Modules.Content.Client`, the generated API client, ships as a hidden client module.
  - `Module.Content` is the **Contents Management** UI, with its menu item and pages under `/contents`:
    - a post list by view (mine, queue, review, desk) and state;
    - a post page with the workflow actions (submit, accept, assign, approve, return, schedule, publish), editing and history;
    - presses and categories.

  It needs a tenant sign-in and the `content.*` permissions in that tenant. The UI is in Arabic and English (see
  [Languages](/guides/i18n/)).
- **Translations** of a post's document, described [below](#translations).
- **A playground** (`playground/`) that runs the platform with the module for development. It grants the dev accounts
  their `content.*` permissions through `Access:DevGrants`, and `--Playground:DynamicFields=<path>` loads the
  DynamicFields module beside it. How to build both parts and the playground for a module of your own:
  [Create a module, A to Z](/backend/create-a-module/).

### Translations

A post's document is written in one language. Each other language is a **translation overlay** kept with the post, in
the format the [DynamicFields module](/modules/dynamic-fields/) defines: per node id and value key, the translated
text and a hash of the source it was made from. Only textual values are translated; ids, numbers, choices, style and
the tree's shape always come from the source.

| Route (under `/api/content`) | Does |
| --- | --- |
| `PUT /posts/{id}/translations/{language}` `{ version, nodes }` | Adds or replaces one language. Whoever may edit the post now may translate it; the workflow state does not change |
| `DELETE /posts/{id}/translations/{language}?version=` | Removes one language |
| `GET /public/{publicId}?culture=ar-EG` | The published document with its text from the `ar-EG` translation, then `ar`, then its own; `languages` lists what it is translated into, `servedLanguages` what this answer used |

The translations are published with the document: on a post whose live version is the current one, a translation
change is live at once; otherwise it goes live with the next publication. When the source text changes, a translation
is kept and shown as stale. The post page lists the translations and opens `Module.DynamicFields/translate-content`
to add or edit one, when that module is installed.

### Post kinds and URLs

A post's kind is the key of a **DynamicFields root post field**. Contents reads the published ones from
`GET /api/dynamicfields/catalog/root-post-fields` (cached per tenant for `Content:PostKindCacheSeconds`, 60 s) and
serves them to its own picker at `GET /api/content/kinds`. Each root field has a static **URL prefix** (`news`,
`articles`, `reviews`, ...).

| Rule | Result |
| --- | --- |
| Create with a kind that is not published | 400 |
| Publish or schedule a kind with no published root field | 409: the post can be edited but has no URL yet |
| DynamicFields unreachable | 503 |
| URL | Made by the kind's **URL pattern**, kept with the live version at publish (`PublishedUrlPrefix`, `PublishedUrlPattern`); `canonicalPath` on the detail and the public read. `GET /posts/{id}` also returns `urlPattern` and `plannedPaths` (culture → the path a publication now would give) |

**URL patterns** are Contents' own (`post_kind_urls`, one row per kind a tenant changed):

| Kind | Default pattern | Example |
| --- | --- | --- |
| `post.news` | `{urlPrefix}/{year}/{month}/{day}/{publicId}` | `/ar/news/2026/12/02/k3x9q2m7ab` |
| any other | `{urlPrefix}/{slug}` | `/ar/articles/my-post` (the public id when the post has no slug) |

- **Tokens:** `{urlPrefix}`, `{year}`, `{month}`, `{day}`, `{slug}`, `{publicId}`. The last segment is exactly `{slug}`
  or `{publicId}`, at least one segment comes before it, and each token appears at most once (400 otherwise).
- **The date** is the post's first publish date (`FirstPublishedAt`, UTC). It never changes, so a dated address is
  permanent. A `{publicId}` pattern gives one address for every language; a `{slug}` pattern gives one per slug.
- **Changing a pattern:** `PUT /kinds/{kind}/url-pattern { urlPattern }` (`content.manage`, tenant-wide; blank
  restores the default), or the **Post kinds & addresses** page (`/contents/kinds`), with a live example. Published
  posts keep their address until they are next published; then the old one answers `moved` (301).
- **Dated news is the default for new tenants only.** Tenants that had published news keep `{urlPrefix}/{slug}` for
  `post.news` (migration `ExistingNewsKeepSlugs`) until an admin opts in on the kinds page.
- **Every language in its own subfolder.** Patterns have no `{language}` token: a post answers at
  `/{language}/{pattern}` for each of its languages (its own, its published translations', its slugs' cultures). An
  address from before subfolders, another language asked with `?culture=`, a parent tag or another letter case answers
  `moved` (301).

### Public addresses, lists and going offline

All public reads are anonymous and return published data only. The tenant comes from the host name or `X-Tenant`.

| Endpoint | Answer |
| --- | --- |
| `GET /public/resolve?prefix=&slug=&culture=` | What is at an address: `found` (with the published post), `moved` (a permanent redirect to `location`) or `gone`; 404 when no post ever had it |
| `GET /public?page=&pageSize=&prefix=` | The published posts that have an address, oldest first, with every language's path (for a sitemap) |
| `GET /public/lists/{language}[/terms/{term}\|/concepts/{concept}]?page=&display=` | A public list, newest first: all posts in a language (`?kind={key}`: those of one kind), or those about a Taxonomies term, a Keywords concept or an author (`/authors/{slug}`). Each item has its title, summary, lead image, dates, its address in every language, `noindex`, and whether its canonical is elsewhere. With `display=card\|teaser\|list-item`, each item's HTML in that list display |
| `GET /public/{publicId}?culture=` | The published snapshot |

- **Unknown terms and concepts answer 404**, also on a host without Taxonomies or Keywords; a 401, 403 or server error
  from them is a 503. An anonymous request where Content has no service client stays 503.
- **Redirects.** An address a post gave up answers `moved`, straight to its current address. A live address always
  wins: a new post can take an old one, and the earlier post's redirect from it ends.
- **The list index** (`post_listings`) is kept in the same save as each change of what readers get. A backfill lists
  posts published before it.
- **Unpublish and takedown:** `POST /posts/{id}/unpublish { version, reason?, note? }` (`content.publish`; `reason` is
  `unpublished` or `takedown`). Every address answers `gone` and the public read 404. The working version stays; a
  post that was Published, Approved or Scheduled goes to `AwaitingDeskReapproval`. Publishing again brings the
  addresses back.

### Content types

The **Content types** page (`/contents/types`) holds a few settings per post kind; the fields themselves are made in
Dynamic Fields. Links to other modules' pages (workflows, designer templates, SEO) show only while their menu entry does.

| Setting | Meaning |
| --- | --- |
| `listPage` | The site lists the kind's posts at `/{language}/{urlPrefix}`. Off by default |
| `names` | The kind's name by language (`ar`, `en`, `en-gb`, ...) |
| `urlPrefix` | Copied from the field when the settings are saved; save again after changing the field's prefix |
| `pressIds` | The presses that offer the kind. Empty: every press |

`GET /kinds/settings` is for signed-in callers; `PUT /kinds/{kind}/settings` needs `content.manage` for the whole tenant;
`GET /public/kinds` (anonymous) returns the kinds with a list page. A new post is refused when its press does not offer
the kind, or when its root schema is another field's; existing posts stay as they are (`legacy.basic` still passes).
[Site](/modules/site/) and [SEO](/modules/seo/) use these settings for list pages and the news sitemap.

### Authors

An **author record** is what readers see of an author. It is published content, not a user profile, so a guest writer
can have one. `/contents/authors` (`content.manage`, tenant-wide) edits the name and biography per language, a photo
address, links, the address (`slug`, made from the name) and whether it is published.

| Route (under `/api/content`) | Answer |
| --- | --- |
| `GET`, `POST /authors`, `PUT /authors/{id}` | Manage the records (`content.manage`) |
| `GET /public/authors/{language}[/{slug}]` | Anonymous; published records only |
| `GET /public/lists/{language}/authors/{slug}` | The author's posts, newest first, a page at a time. With a published record: their name, biography, photo and links. 404 for an unknown or unpublished author whose name no live post has |

A post belongs to an author by its bylines (values whose schema.org property is `author`): a text byline matches any of
the record's names or its slug, a member byline the record's linked user (`userId`, set through the API only). The photo
is an address, not a Storage picker.

**Every byline has a page.** A name in a live post's byline has a page with its posts even without a published record (just the name as posts write it, no photo, biography or links; translated bylines count too). A member (a user named by a `User` value) links only through their published author record, and a member without one is left out of the public answer: neither their id nor their name is public. `GET /public/{publicId}` and `resolve` carry `authors` (`name`, `slug`). Bylines in a rendered page link to `Content:Render:AuthorUrlTemplate` (default `/{language}/authors/{slug}`; a host that saved the setting empty keeps it empty). Saving a record that is or was public publishes `content.author-changed.v1`, which [Module.Readers](/modules/readers/) forwards to the Readers service. Run end to end in a demo; not tried on a device.

### The post's language

`GET /api/content/posts/{id}` returns `language`, the language the post is written in as its pages are made: the root's `inLanguage`, else the language of a slug it was written with, else the tenant's default language, else `en`. The default is a setting, `Content:DefaultLanguage` (for example `ar`) for every tenant and `Content:TenantLanguages` (`alfajr=ar, acme=en-GB`) for single tenants, which wins; both are empty by default. A post never live follows the setting; when it first goes live the language is kept with it (`Post.Language`), so changing the setting later moves no address. A post that went live before the setting stays in `en`; to move it, give it an `inLanguage` or a slug in its language, and its old `/en/...` address then answers 404. [SEO](/modules/seo/) checks a post in this language.

### Keyword links made in the editor

Links made with the text editor's keyword link button are kept as `/tags/{concept id}`. A post is listed on the page of every keyword its texts link to (in the original or a published translation; links in values the reader does not see do not count), so such a link never leads to an empty keyword page, and publishing a translation has the keywords read again. A keyword linked by hand gets no automatic keyword link in the same post. The picker is Keywords' pick-concepts dialog (it needs `keywords.read`).

### Preview and work item names

- The content page and the post page each have a **Preview** button that opens the post as readers will see it in a dialog (`Module.Content/preview-post`, `{ postId }`). The post page previews the post as last saved.
- The `content` work-item type and its six built-in stages have English and Arabic names in the manifest (a tenant's own stage keys still show as keys), so lists of tasks and the Shifts reports show them translated.
- A new-post form can be opened prefilled with a way back to the post (by its public id), and a public post's `title` is the translated headline when the language has one. In Arabic the content pages say المحتوى, and a version is نسخة.
- The post page's Body card lists content and image names (Arabic "المتن" for the body), preview pictures and links to the post's category.

### My desk, corrections and one-step approval

The simple editor's start page `/contents/desk`, asking for a correction of a published post, and **Approve and publish** have their own page: [My desk and corrections](/modules/contents/my-desk/).

### Rendering a post's page

Contents renders a post as a whole HTML document through DynamicFields' displays, on the server
(`soft.square.net.DynamicFields.Rendering`): the head (title, description, Open Graph, canonical, `hreflang`,
`amphtml`, JSON-LD) and the body.

| Endpoint | Renders |
| --- | --- |
| `GET /posts/{id}/render?display=&device=&culture=` | The working copy and its translations, for callers who may see the post. Always `noindex`, never cached. The post page's **Preview** |
| `GET /public/{publicId}/render?display=&device=&culture=` | The live version and its published translations, for anyone |

- `display` defaults to `full`; `device` is `default`, `mobile`, `tablet`, `desktop` or `amp`.
- **AMP** follows the tenant's Module.Seo publication profile (`GET /api/seo/site/settings.json`, kept 60 seconds).
  Without Module.Seo, AMP is off.
- **Term names follow the page's language:** a term is named by its linked Keywords concept's name in that language when
  there is one, else by its own name. Content Designer's designed and preview pages still show the term's own name.
- **Anonymous renders** call DynamicFields, Keywords and Taxonomies with Contents' own service client
  (`Content:Render:ServiceClientId` and secret); grant it the read permissions in each tenant. Without one, a cached
  page is served, else 503.
- **Caching:** `Content:Render:CacheMinutes` (10), at most `CacheEntries` (500) pages.
  `dynamicfields.display-published.v1` drops the pages of that field.
- **Other settings:** `Content:Render:SiteBaseUrl`, `SiteName`, `Stylesheets`, `AmpCss`, `AuthorUrlTemplate`,
  `KeywordUrlTemplate` and `TermUrlTemplate`.

The old enum names (`Article`, `News`, `Video`, `Reportage`, `PhotoStory`, `Other`) were migrated to `post.article`,
`post.news`, `post.video`, `post.reportage`, `post.photo-story` and `post.other` on all four engines, and are still
accepted as input for one release. A tenant must install the DynamicFields starter fields before these kinds can be
published. Posts made before a kind root existed keep their `legacy.basic` root until someone fills in the kind's
values ("Fill in the values" on the post page); nothing is migrated automatically.

### Categories and units

- **Categories.** `PrimaryCategoryId` (column `articles.CategoryId`) plus `post_categories` rows: the primary and up to
  20 categories of the post's press. `PUT /posts/{id}/categories { version, primaryCategoryId, categoryIds }`.
  Categories have `NameEn` and `NameAr`.
- **A category points to a Taxonomies term** (`termId`; null for a category that is no term). It keeps its own id, so
  posts, grants and events still name categories by id; the term is the shared vocabulary Organization's Sections list.
  One term can be a category of several presses, at most once in each: `POST /categories { termId, pressId, nameEn,
  nameAr }` makes the id `{pressId}-{termId}` (409 when the press has the term already). On **Presses & categories**,
  **Choose terms…** opens `Module.Taxonomies/pick-terms`. A post keeps each category's term (`post_categories.TermId`);
  a unit serves a post when its categories list a category id **or a term id** of the post, and the post's grant scopes
  add `category:{termId}`, so a Shifts grant on a Section's term covers it. The category events carry `termIds`.
  Categories made before keep no term and match by id, as before.
- **Units.** A post and a content may have an Organization `UnitId` and its stored `UnitPath`. `PUT /posts/{id}/unit`
  and `PUT /contents/{id}/unit` need **`content.unit.assign`** (granted to nobody by default; it is meant for the
  workflow's service identity). A unit must serve one of the post's categories (or `*`): 409 otherwise, 400 for an
  unknown unit, 503 when Organization is down. Stored paths are rebased on `org.unit-moved.v1`.
- **Scopes.** A post's grants match `press:`, `category:` for every category, and `unit:{id}` of its unit and every
  ancestor (`UnitScopes.For`). A content with a unit also matches `section:{unit id}`.
- Contents handles `shifts.section-moved.v1`: contents of a moved legacy section get the section's new unit.

### Work items, checks and events

- **Stages are work-item states.** The default pipeline is `assigned → in-progress → submitted → in-review → accepted
  | returned`; actions `start`, `submit`, `review`, `accept`, `return` (note required), `reopen`. The old keys `draft`,
  `desk`, `rejected` and the action `reject` were renamed (migration `WorkItemStages`) and are still accepted on
  input.
- **Guards.** An action that moves a content to a review or accepted stage first runs DynamicFields `validate-node`;
  approve, schedule and publish run `validate` on the post. A refusal is **422** with `problems`
  (`[{ path, message, nodeId }]`), recorded in its own save as a feed row and a `content.validation-failed.v1` event.
  File rules and required alt texts are covered in [Posts](/modules/contents/posts/#files-alt-text-and-file-rules).
- **A post's review is a work item too.** While a post is in review its reviewer holds
  `content:post-review:{postId}` (state `in-review`, page `contents/posts/{id}`). It closes as `done`, `returned` or
  `handed-back`, so [My work](/backend/my-work/) and NewsRoom's [workload](/modules/newsroom/workflows-and-assignment/)
  count a review only while it is open. A later review of the same post reuses the item. Posts already in review when
  this version was installed send nothing until their review changes.
- **Events** (source `content`, written to the outbox in the same save): `content.post-created.v1`,
  `post-categories-changed`, `post-unit-changed`, `validation-failed`, `work-item-assigned`,
  `work-item-state-changed`, and one event per feed type (`content-created`, `content-changed`, ...,
  `post-state-changed`). The records are in `Content.Contracts`.

Still planned:

- More Post kinds (document, image, album, mixed story), immutable revisions, media assets and Keyword tags.
- Moving `Title`/`Body` into the document. Both are still required columns, and the list views and search depend on them.
- A service token for the DynamicFields and Organization calls: today they forward the caller's token, so they work
  only on authenticated requests.
- Translating a post's `title`, and adding parts to a block (a gallery) from a page.

The complete production model is still a design target. Media and asset lifecycle, audit retention, publication channels, moderation and editorial configuration, and the final API versioning strategy need separate analysis before they are built. Do not infer these features from the starter schema.

## Database migrations: one baseline per engine

Before 1.0 the module's EF Core migrations were **squashed** (PR #78, merged 2026-12-08). Each engine (PostgreSQL, SQL
Server, MySQL, Oracle) now has one migration, `ContentBaseline`, in place of the chain `InitialContent` …
`FieldMigrationRuns` (24 migrations, 26 on Oracle). The model snapshots did not change. The baseline keeps the column
defaults and engine details the old chain had left on the tables, and the schema was compared on all four engines: a
new tenant, and one upgraded from the old chain, end up identical.

What happens to a tenant database when the module starts (the `SquashedMigrations` tenant initializer, which runs
before the migration, under the same migrate lock):

| The tenant's migration history | What happens |
| --- | --- |
| New database, or already on `ContentBaseline` | Nothing extra: the baseline runs as usual |
| Its last row is `FieldMigrationRuns` (the last migration before the squash) | In one transaction the baseline row is inserted and the old chain's rows are deleted. **No schema or data change** |
| Any older migration | The tenant fails with a clear error and nothing is changed |

- **An older tenant must first run the last pre-squash version** of Module.Content, so that its history reaches
  `FieldMigrationRuns`. Then update to the squashed version.
- **Going back is not automatic.** After the rewrite the history holds only `ContentBaseline`, so an older version no
  longer finds its own migrations. To run it again, the migration history must be restored (for example from a
  backup taken before the update).
- Later migrations are added on top of the baseline in the usual way.

## Design principles

1. Tenant isolation is mandatory; a press always belongs to exactly one tenant.
2. Every Post belongs to one press, with a primary category and optional further categories in that press. An Organization Section serves a list of categories (or `*`), which may come from several presses.
3. Content state is changed through application use cases and version-checked commands, never by direct table updates from Elsa or Shifts.
4. Authorization is checked at request time against tenant grants and the Post's press/category scopes. A role name alone does not authorize an action.
5. Shift access starts at check-in and ends at check-out or by the shift clock. A long-lived token does not extend an expired shift grant.
6. Keep editorial identity and lifecycle fields in the Contents Post envelope; let an immutable Dynamic Fields form version define the shape of the document `content`.
7. Preserve the published snapshot while a new edit waits for Desk approval. A draft edit must not silently change live output.

These boundaries allow the platform to ship one image and run on one machine, scale selected modules into separate pools, or omit the newsroom modules entirely.
