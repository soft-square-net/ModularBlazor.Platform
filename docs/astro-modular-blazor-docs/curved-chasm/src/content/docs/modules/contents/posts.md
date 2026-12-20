---
title: Posts, dynamic forms, and structure rules
description: Proposed Post aggregate, Dynamic Fields payload contract, module integrations, invariants, state transitions, and authorization rules.
---

## Editorial hierarchy

The company is represented by a tenant. A tenant can own several presses; each press has its own categories. A Post belongs to one press, with a primary category and up to 20 categories of that press. A post may also belong to an [Organization](/modules/organization/) unit. A Section unit serves a list of categories (or `*`, all of them), which may come from several presses; a post may be put in a unit only if the unit serves one of its categories.

### Categories are not Keyword tags

The Contents module owns each press category. A category is part of the editorial domain: it determines where a Post belongs and participates in category-scoped grants, the categories a Section unit serves, queues, and publication rules. A category ID is therefore not interchangeable with a Keyword ID.

Contents may optionally map an editorial category to a canonical Keyword concept when they represent the same subject (for example, the “Sports” category in a press may map to the shared Sports concept). That mapping helps search and SEO, but does not replace the category, grant tag access, or automatically tag every Post in the category.

Tags are separate associations from a Post to one or more Keyword concept IDs. Contents owns and persists those assignments with the Post; Keyword supplies canonical concepts and can build a searchable backlink projection. See [Keyword rules for tags, taxonomies, and categories](/modules/keyword/#rules-for-tags-taxonomies-and-categories).

## Post envelope and document

Use one Contents-owned Post aggregate. It has a stable **envelope** (identity, tenant, press, category, owner, kind, state, version, schedule, publication) and a versioned **document** that holds the post's own data. A Post may be an article, news item, video, reportage, photo story, or another approved kind. Its document may contain nested child nodes such as paragraphs, images, videos, documents or albums.

| Contents-owned envelope | Dynamic Fields-owned definition (planned) |
| --- | --- |
| Post ID, `PublicId`, tenant, press, category, owner, post kind, state, version, assignment/reviewer, schedule, published snapshot and history | The schema each node's `content` must match: nested fields, validation, conditional visibility/requiredness, reusable components and immutable versions |
| `SchemaId` and `SchemaVersion` of the document, and of every child node | The published form behind that `SchemaId`/`SchemaVersion` pair |
| Keyword IDs and asset IDs referenced by the Post (planned) | Validation results only; it never stores Posts or their values |

`SchemaId`/`SchemaVersion` is the same pair Dynamic Fields calls the form key and form version. The schema defines only the shape of the data. It must not define or override authorization, press/category scope, state transitions, shift rules or publication rights.

### Post document (implemented)

`PostDocument` is stored as JSON in `DocumentJson` (camelCase). `content` holds the field values and `style` holds presentation values. They are separate objects, so one schema can validate `content` while `style` changes per layout. Children form one semantic tree shared by every viewport; responsive values go in `style`.

~~~json
{
  "schemaId": "post.mixed-story",
  "schemaVersion": 2,
  "content": { "title": "Final day", "summary": "What happened at the venue" },
  "style": { "layout": "wide" },
  "children": [
    {
      "nodeId": "p1", "postKind": "post.article", "schemaId": "block.paragraph", "schemaVersion": 1,
      "content": { "text": "Opening text..." }, "style": {}, "children": []
    },
    {
      "nodeId": "img1", "postKind": "post.photo-story", "schemaId": "block.image", "schemaVersion": 1,
      "content": { "assetId": "asset_21", "caption": "The venue" },
      "style": { "width": { "base": "100%", "md": "60%" } }, "children": []
    }
  ]
}
~~~

`POST /api/content/posts` takes `{ categoryId, categoryIds, title, body, postKind, document }`, and `PUT /api/content/posts/{id}` takes `{ version, title, body, document }`. Without a `document`, create gives the post a root of its kind (the kind's published DynamicFields root field), with `headline` taken from the title; `PUT /posts/{id}/root` edits its values. Older posts may still have a `legacy.basic` version 1 root whose `content` is `{ title, body }`. An edit without a `document` keeps the stored one, so send the document whenever its `content` mirrors the title or body.

`PostDocumentRules` checks only the structure. A violation is a `DomainException`, which the endpoints return as **409**:

| Rule | Limit |
| --- | --- |
| `schemaId` | Required, at most 128 characters; `schemaVersion` ≥ 1 (the same for every node) |
| `content`, `style` | Must be JSON objects, at the root and in every node |
| `nodeId` | Required, at most 64 characters, unique within the document |
| Nesting | At most 500 nodes and 12 levels |
| Size | At most 2 MB once serialized |
| `postKind` of a node | A kind key (DynamicFields key format); an old enum name is read as its key |

On top of these structural checks, Dynamic Fields now validates the content: `validate-node` before a content moves to review or accepted, and `validate` on the post before approve, schedule and publish. A refusal is **422** with `problems` (`[{ path, message, nodeId }]`). See [Work items, checks and events](/modules/contents/#work-items-checks-and-events).

Large media binaries stay outside both databases: the document holds stable asset IDs and editorial metadata.

The universal title, press/category, owner, publication timestamps and workflow state stay in the envelope for indexing and policy checks.

```mermaid
erDiagram
    TENANT ||--o{ PRESS : owns
    PRESS ||--o{ CATEGORY : organizes
    TENANT ||--o{ POST : contains
    PRESS ||--o{ POST : publishes
    CATEGORY ||--o{ POST : classifies
    POST ||--o{ POST_REVISION : records
    POST ||--o{ POST_EVENT : audits
    POST }o--o| SHIFT : assigned-during
    TENANT {
        string id
    }
    PRESS {
        string id
        string tenantId
        string name
    }
    CATEGORY {
        string id
        string pressId
        string name
    }
    POST {
        int id
        string tenantId
        string pressId
        string categoryId
        string postKind
        string publicId
        string schemaId
        int schemaVersion
        json documentJson
        json publishedDocumentJson
        string ownerId
        string state
        int version
    }
```

`SHIFT` belongs to the Shifts module; its ID is a reference, not a foreign key into another module's database. `schemaId`/`schemaVersion` name a Dynamic Fields form version; they are a contract reference, not a cross-module foreign key. `POST_REVISION` (immutable revision snapshots of the document and its schema version) is planned; the starter code keeps only the current document and the published snapshot. The table is still named `articles`, and `postKind` is stored in column `Type`.

## Logical structure

```text
Tenant (company boundary; resolved by host)
└── Press (tenant-owned)
    └── Category (belongs to one press)
        └── Post
            ├── stable editorial envelope
            ├── public ID (permanent permalink)
            ├── document: schema ID/version, content, style, child nodes
            ├── Keyword concept and media asset references
            ├── current state and concurrency version
            ├── assignment and schedule references
            ├── published snapshot
            └── append-only editorial history
```

### Stable Post envelope

| Field | Meaning / rule |
| --- | --- |
| `Id` | Contents-owned Post identifier. |
| `TenantId` | Tenant partition/security boundary, set from trusted request context. Never accepted as an arbitrary body value. |
| `PressId`, `PrimaryCategoryId`, categories | Every category must belong to the selected press in this tenant. The primary is stored in column `CategoryId`, all of them in `post_categories` (at most 20). |
| `UnitId`, `UnitPath` | The Organization unit the post belongs to, and its stored path (rebased when the unit moves). Set with `content.unit.assign`. |
| `PublicId` | Random 32-character ID set at creation; never changes. Older rows use `legacy-{Id}`. Unique index. |
| `PostKind` | The key of a DynamicFields root post field (`post.article`, `post.news`, `post.video`, `post.reportage`, `post.photo-story`, `post.other`, `post.review`, `post.blog` or a tenant's own). Only published kinds can be created; only kinds with a URL prefix can be published. |
| `PublishedUrlPrefix` | The kind's URL prefix at publish time; the canonical path is `/{prefix}/{slug}`. |
| `SchemaId`, `SchemaVersion` | The document's field contract: the kind's root field version for new posts, `legacy.basic` v1 for older ones. |
| `DocumentJson` | The `PostDocument` (`content`, `style`, `children`). Contents stores it; Dynamic Fields will only validate it. |
| `KeywordIds`, `AssetIds` | Planned. Stable references to Keyword concepts and Media assets; each referenced module owns its records. |
| `OwnerId` | Stable Identity subject who created the Post. Keep it after membership removal for audit; anonymize if account deletion policy requires it. |
| `State`, `Version` | Current editorial state and optimistic concurrency token. Every accepted state-changing command checks the current version. |
| `AcceptedAt`, `AcceptedShiftId` | When the post was accepted, and the shift that holds its review: Accept records the shift it names, Assign the shift whose grant gives the reviewer `content.review` now; a return, transfer or handover clears it. Shown as "Shift" on the post page. |
| `AssigneeId` | Current reviewer. Assignment does not grant permanent access. `AssignedShiftId` was removed in E3. |
| `ScheduledFor`, `PublishedAt` | Scheduled publication and live publication timestamps. |
| `PublishedTitle`, `PublishedBody`, `PublishedDocumentJson` | The snapshot served by the public permalink while a later revision is reviewed. |
| Addresses (`post_addresses`) | Every address the live version has (`/{urlPrefix}/{slug}` per slug) and every earlier one, for redirects and "gone". |
| `History` | Actor, time, action, state, reason/detail, and related shift/assignment references. A change made while [acting as another member](/backend/impersonation/) also stores the real person (`ActedBy`, Content #25); the post page and the content item page show it as "mona (by ahmed)". |

### Form-defined document content

Posts share identity, press/category, ownership, state, and revision rules. Their variable data is the document `content`, whose shape a published Dynamic Fields field defines, avoiding an unbounded table of nullable columns. The kind is the root field's key, so the server picks the root schema from the kind; only published kinds are accepted. Form changes create a new immutable version, and existing revisions remain pinned until explicitly migrated.

For mixed stories, each child node names its own `schemaId` (for example a paragraph, image, video, document or album block). Only declared block kinds and their schemas are accepted. Dynamic Fields validates structure and values; Contents validates editorial and asset-reference rules. A future Media module owns binary upload, scanning, transformations, storage, and retention. The payload stores stable asset IDs and editorial metadata, never the binary itself.

Do not store video files or image binaries in the Contents relational database. A later Media module can own upload, scanning, transformations, storage, and retention; Contents owns the editorial association to those assets.

## Files, alt text and file rules

- **A required alt text** is checked at publish and schedule, whether the field marks it required or a "required when"
  rule does (such as "when the image is set"). The post's own text or Media's text in the post's language satisfies it.
  When Media cannot be asked nothing is refused, and the publishing clock does not check again
  (the repository's `docs/pinned-files.md`).
- **File rules** (extensions, size, image width and height): Dynamic Fields cannot read Storage, so Content's checks
  send it the name, size and dimensions of each file whose value has such a rule. Content reads them as the person
  acting, then with its service client; where there is no caller, the service client needs `storage.read`. A file that
  neither can read is logged and skipped, so no rule applies to it.

## Values and styles the field dropped

A post or a content can hold a value or a style that its field version no longer defines. DynamicFields' edit dialog
does not show it. Content's pages keep it on save, and DynamicFields reports it as `unknown-value` or `unknown-style`, so
review and publishing are refused until it is removed. Both pages list these under **Values the field no longer has** and
**Styles the field no longer has**, where whoever may edit the values removes one, after a question that shows what it
holds. The API still takes values and style as a whole: `PUT /posts/{id}/root` and `PUT /contents/{id}` remove whatever
is left out. The check of this behaviour was in component tests, not against a running DynamicFields.

## Invariants

1. A press and category must exist and be active in the current tenant; the category's press ID must match the Post's press ID. An optional Keyword mapping is additional metadata, not a substitute for this check.
2. A user can create a Post only in a category covered by their standing `content.author` grant. Editors can have this permission in one or many press/category scopes.
3. Draft creation outside a shift is allowed for the user's own eligible categories. It does not grant review or publication rights.
4. The owner may edit a submitted Post during the agreed 24-hour window only while it has not been accepted/assigned. Manager acceptance or assignment locks owner edits. A return reopens author changes.
5. Another editor's Post can be reviewed only after explicit assignment to that editor and while the corresponding shift/category grant is active.
6. Assignment requires the manager's active `content.assign` scope and an eligible Editor checked in to an active shift whose grants cover the Post (its unit, press or category). With `Content:Newsroom:WorkflowOwnsAssignment` on, only the workflow (`content.unit.assign`) accepts and assigns. Compare-and-set prevents a timer and manager action from overwriting each other.
7. Desk return/publish operations require category scope and a valid state. A Desk user who authored or reviewed the item may self-publish only if they also have the standing Editor permission for that company category.
8. An edit to a scheduled version cancels its pending publication. An edit to an already published Post moves the new revision to Desk reapproval while the previous published snapshot remains live.
9. A scheduled publish rechecks that the Post is still in the scheduled version/state and due. A stale schedule or later edit cannot publish obsolete content.
10. All commands append an auditable event and increment `Version`; retries must be idempotent or return a conflict clients can safely reconcile.
11. Keyword tags are descriptive metadata only. They do not replace the Post's required press/category assignment and do not grant access.

## State transitions

| From | Command / actor | To | Key condition |
| --- | --- | --- | --- |
| — | Author creates Post | Draft | `content.author` in Post category. |
| Draft / Returned | Author submits | Submitted | Owner and current version match. |
| Submitted | Shift Manager accepts | Accepted | Active `content.accept` and category coverage; store `AcceptedAt` and shift ID. |
| Accepted | Manager assigns | InReview | Active `content.assign`; reviewer is eligible on the shift. |
| Accepted | Elsa assigns after delay | InReview | With `WorkflowOwnsAssignment` and a reviewer role; never the post's owner. |
| InReview | Assigned Editor approves | Approved | Same assignee, active review grant, and current version. |
| Submitted / Accepted / InReview / Approved / Scheduled / AwaitingDeskReapproval | Authorized user returns | Returned | `content.return`; record reason and actor. |
| Approved / AwaitingDeskReapproval / Scheduled | Desk schedules (or reschedules) | Scheduled | `content.publish`, eligible state, future time, current version. |
| Approved / AwaitingDeskReapproval | Desk publishes | Published | `content.publish` plus self-publish exception check. |
| Scheduled | Contents' clock publishes when due | Published | Same scheduled version remains valid and due; under the prefix kept at scheduling. |
| Scheduled | Desk unschedules | Approved | `content.publish`; nothing publishes it until the Desk publishes or schedules it. |
| Published / Approved / Scheduled | Desk unpublishes | AwaitingDeskReapproval | `content.publish`; the live version is taken down, every address answers "gone". |
| Approved / Scheduled / AwaitingDeskReapproval / Published | Desk edits | AwaitingDeskReapproval | Cancel pending schedule; the previous live snapshot stays public. |
| InReview | Manager hands over | Accepted | `content.transfer`; the assignee is cleared and `TransferredFromShift` recorded. |
| InReview | Contents' clock hands over | Accepted | The reviewer has had no `content.review` on the post for `ReviewHandoverGrace` (10 min). |
| Submitted | Manager assigns directly | InReview | Allowed by the current code (skips `Accepted`); see [known gaps](#known-gaps-in-the-starter-code). |

`Accepted` is intentionally separate from `InReview`: it is the manager-accepted queue state during which the configurable assignment delay runs. If no eligible editor exists, the Post remains queued and is surfaced for manager action; Elsa must not invent access or broaden scopes.

## Public permalink

`GET /api/content/public/{publicId}` is the permanent public URL of a Post:

- It is **anonymous**. The tenant still comes from the host name or the `X-Tenant` header, so a reader without a tenant gets 400 and an unknown tenant 404.
- It returns only the **published snapshot**: `PublishedTitle` and `PublishedDocumentJson`, or the legacy title/body when an older row has no document snapshot. A newer draft is never served.
- It serves any Post that has been published (`PublishedAt` is set). The live version therefore stays online while a later edit waits for Desk re-approval, is scheduled, or is returned.
- `legacy-{id}` IDs keep working for rows created before `PublicId` existed.

The response is `PublishedPost`: `id`, `publicId`, `permalink`, `postKind`, `pressId`, `categoryId`, `title`, `body`, `publishedAt`, `schemaId`, `schemaVersion`, `document`, `urlPrefix` and `canonicalPath` (from the live addresses).

- **Field value rules apply** to the public JSON as they do to the page. A value hidden by a show-when rule is left out
  (with its file's `$assets` pin), and a calculated value is computed, on the root and every nested content, in the
  language served. List summaries follow the same rules. The stored document does not change. When DynamicFields does
  not answer, `GET /public/{publicId}` and a `found` address answer **503** rather than serve the stored values, so a
  host needs `Content:Render:Service*` for anonymous reads of posts that have a kind. Copies made earlier (search
  documents, exports, concept-list rows) keep hidden values until they are rebuilt or the post is published again.
- **`?culture=`** serves a translation along the culture chain. A kind without a `body` value in its root can still have its plain body translated: the translation `$root.body`, entered in the post page's **Body in {language}** box. Without one, the body as written.
- **Resolve by address.** `GET /public/resolve?prefix=&slug=&culture=` answers `found`, `moved` (a redirect to the post's current address) or `gone`; a public site turns these into 200, 301 and 410. A live address always wins: another post cannot take it while this post's live version has it.
- **Published list.** `GET /public?page=&pageSize=&prefix=` lists the published posts with their addresses and languages, for a sitemap.
- **Events.** `content.post-published.v1`, `content.post-updated.v1` (`republished`, `translations` or `filing`) and `content.post-unpublished.v1` carry published data only, for a service that keeps a copy of what readers get. They name users by id (`ownerId`, `writerIds`): such a service must resolve them to names and never forward ids.

## Permission model

Permissions are plain module-defined names; grants live in the host's tenant grant store and are evaluated against current scopes/windows.

| Permission | Typical scope | Purpose |
| --- | --- | --- |
| `content.author` | Category or press | Create and submit own Posts. |
| `content.editor` | Category or press | Standing Editor role, including the agreed self-publish exception. |
| `content.accept` | Shift-provided unit or category scope | Manager accepts submissions into the shift's queue. |
| `content.assign` | Shift-provided unit or category scope | Manager assigns Posts and contents. Elsa needs it only where Contents' `WorkflowOwnsAssignment` is off. |
| `content.review` | Shift-provided unit or category scope | Review/edit only assigned Posts during the active shift. It lets a person see a content item, but the content pipeline's review steps need `content.publish`. |
| `content.return` | Shift-provided unit or category scope | Desk or Shift Manager returns a Post. |
| `content.publish` | Shift or standing unit or category scope | Desk publishes, schedules, unschedules or takes a post down; reviews, accepts and returns contents in the default pipeline. |
| `content.transfer` | Shift scope | Hand unfinished Posts over by hand. |
| `content.unit.assign` | Tenant (workflow service identity) | Put a post or a content in a unit; with `WorkflowOwnsAssignment` on, also accept, assign, transfer and return. Granted to nobody by default. |
| `content.manage` | Tenant | Manage presses and categories. |

The host resolves the tenant from trusted context and compares it with token/tenant membership. Do not put press/category/shift permissions in JWT claims: grants change with the rota clock, assignment, and check-out.

## Known gaps in the starter code

| Gap | Effect | Suggested fix |
| --- | --- | --- |
| `Assign` also accepts a `Submitted` Post | A manager can skip `Accept`, so `AcceptedAt` and `AcceptedShiftId` stay empty and the assignment delay never starts | Allow `Assign` only from `Accepted`, or document skipping as intended |
| Structural document errors are 409 | Clients cannot tell a bad request from a conflict | Map validation failures to 400 or 422 with a problem-details `errors` map |
| A post's `title` is not translated | The Arabic page shows a translated body under the original title when the kind has no translatable headline | Translate the title like the body |
| No page adds parts to a block | **New content** lists a gallery but cannot create it | Add part editing to the content item page |

Fixed since the starter code: unpublish and takedown exist (`POST /posts/{id}/unpublish`), the `/automation/*` endpoints are gone, and long bodies, translations and empty bodies save on Oracle (PRs #14 and #15).
