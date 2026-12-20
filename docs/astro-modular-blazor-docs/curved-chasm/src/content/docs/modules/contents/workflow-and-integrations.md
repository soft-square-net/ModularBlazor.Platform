---
title: Workflow and module integrations
description: How Contents coordinates with Shifts, Elsa, Identity, Tenancy, and deployment pools while retaining ownership of editorial state.
---

## Editorial lifecycle

The lifecycle is enforced by Contents. Shifts supplies time-bounded role grants on Organization unit scopes; Elsa waits, reminds, and issues authorized commands through module APIs. The planned [NewsRoom](/modules/newsroom/) module will turn proposals into posts and hand their routing to Elsa workflows.

```mermaid
flowchart LR
    subgraph Intake["1 · Authoring"]
        direction TB
        Draft["Author creates draft<br/>in an allowed category"] --> Submit["Submit for review"]
        Submit --> Submitted["Submitted<br/>24-hour edit window"]
        Submitted -->|No acceptance| Reminder["Elsa reminds manager"]
    end

    subgraph ShiftReview["2 · Shift review"]
        direction TB
        Accepted["Manager accepts<br/>record shift and time"] --> Delay["Assignment delay<br/>5 minutes by default"]
        Delay --> ManagerAssign{"Manager assigned<br/>an eligible Editor?"}
        ManagerAssign -->|Yes| Review["Assigned Editor reviews<br/>active shift grant required"]
        ManagerAssign -->|No| AutoAssign["Elsa requests assignment<br/>from Contents"]
        AutoAssign --> Review
        Review -->|Return| Returned["Return to author<br/>with reason"]
    end

    subgraph Desk["3 · Desk decision"]
        direction TB
        Approved["Approved for Desk"]
        Published["Published snapshot<br/>is live"]
        Scheduled["Scheduled publication"]
        Approved -->|Publish now| Published
        Approved -->|Schedule| Scheduled
        Scheduled -->|Due and unchanged| Published
    end

    subgraph Revision["4 · Later edits"]
        direction TB
        Reapproval["Cancel pending schedule<br/>retain live snapshot"] -->|Desk re-approves| Approved
    end

    Submitted -->|Manager accepts on shift| Accepted
    Returned --> Submit
    Review -->|Approve| Approved
    Published -->|Edit later| Reapproval
    Scheduled -->|Edit before publish| Reapproval
```

The owner edit window is 24 hours by default. Acceptance or assignment can lock the owner earlier. The assigned Editor may edit only while assigned and while their active shift grant covers the Post. Returning the Post reopens the author path. A Desk user who wrote or reviewed the Post may publish only when they also have the standing Editor permission in that company category.

### Posts of workflow runs

Since step 3, a post can carry a workflow **run ID**. With the tenant's `commandsOnly` switch on (off by default) and the
run **live**:

- the post changes state only through the run's commands (`POST /api/content/posts/{id}/workflow/commands`, from the
  engine's client only); manual submit, accept, assign, approve, return, transfer, schedule, publish and unit changes get
  409. Taking a published post down stays manual for those who may do it;
- a command that follows a person's decision is checked against **that person's** rights;
- its contents are **locked** while someone works on them;
- there is a **Processed** state, and **processing times** on presses and sections.

When the run is over, the manual rules apply again. Posts without a run keep every rule on this page. The command table
is in the module's `docs/workflow-runs.md`. See [Content-type workflows](/modules/newsroom/content-type-workflows/).

## Shift integration

[Shifts](/modules/shifts/) owns the shifts of each Organization unit, their rota, role definitions (data, not an enum) and the grants generated from the rota. A member's grants run from **check-in** to check-out, on the unit's scopes (`unit:{id}` of the unit and its ancestors) plus the categories the unit serves. A Department grant therefore covers its Sections.

At shift end, Shifts' own clock checks out the members still in at end + grace (15 minutes by default) and ends the shift, so access ends even if nobody checks out. Content then hands an unfinished review back to the queue once its reviewer can no longer review (after `Content:Newsroom:ReviewHandoverGrace`, 10 minutes by default), and the workflow assigns it again. Elsa no longer reads ended shifts (Elsa E3). A manual handover is a manager action; it must end the outgoing shift's grants and transfer only the Posts selected under the agreed Shifts API contract. Contents records the transfer and preserves Post history.

```mermaid
sequenceDiagram
    participant A as Author
    participant C as Contents
    participant M as Shift Manager
    participant S as Shifts
    participant E as Elsa
    participant D as Desk
    A->>C: Submit Post
    M->>C: Accept for active shift
    C-->>E: Persist acceptance time and shift reference
    E->>C: Query accepted queue after configurable delay
    E->>S: Confirm active shift and unit scope
    E->>C: Request auto-assignment if still unassigned
    S-->>C: Shift grants authorize assignment/review window
    C-->>A: Lock owner edits after acceptance/assignment
    C->>D: Expose approved Posts in Desk queue
    D->>C: Publish or schedule
    E->>C: Request due publication through API
    Note over S: After end + grace: the shift clock checks out and ends the shift
    E->>S: Read ended shifts
    E->>C: Return unfinished Posts to queue
```

Contents never directly queries the Shifts database, and Elsa never changes Content or Shifts rows directly. The API calls carry the tenant context; each module rechecks the tenant, caller, permission, scope, state, and version.

## Identity and tenancy

- Identity issues the user's token and owns the global account and tenant membership. Content uses the token subject as `OwnerId`/actor ID; it does not own passwords, user records, or membership.
- The host resolves one tenant per request and validates the tenant context. Content data is tenant-isolated using the configured tenant database/provider strategy.
- A tenant/company contains its own presses, categories, Posts, grants, rota sections, and workflow instances. A user may have different company roles and category scopes in multiple tenants.
- Post records store press and category IDs as module-owned references, and an Organization unit id and path. A Section unit lists the category ids it serves (from any press), or `*` for all of them.
- Elsa's service identity is a confidential client. It receives only the tenant grants needed for automation and sends an explicit tenant context on each API call. Service credentials belong in the secret provider, never module catalog settings or JWT payloads.

## Service/API boundary

The canonical resource is `/api/content/posts`. `/api/content/articles` and `/api/content/works` are compatibility aliases with the same routes. Responses use Post terminology and the `postKind` field. These routes are not a final public contract yet: review filtering, pagination, response shapes, idempotency and versioning before stabilizing clients.

| Route (under `/api/content`) | Permission | Notes |
| --- | --- | --- |
| `GET /presses`, `GET /categories?pressId=` | signed in | |
| `POST /presses`, `POST /categories` | `content.manage` | |
| `GET /posts?view=Mine\|Queue\|Review\|Desk` | signed in | Each view is filtered by the caller's scopes |
| `GET /posts/{id}` | owner, assignee or a scope that sees it | Otherwise 404 |
| `GET /kinds` | signed in | The tenant's post kinds (DynamicFields root post fields) with URL prefixes |
| `PUT /kinds/{kind}/url-pattern`, `PUT /kinds/{kind}/settings` | `content.manage`, tenant-wide | [Content types](/modules/contents/#content-types) |
| `GET /kinds/settings` | signed in | |
| `GET`, `POST /authors`, `PUT /authors/{id}` | `content.manage`, tenant-wide | [Authors](/modules/contents/#authors) |
| `POST /posts` | `content.author` | Body `NewPost`: `categoryId`, `categoryIds`, `title`, `body`, `postKind`, optional `document` and `idempotencyKey` (a repeat by the same user gets the post made first) |
| `PUT /posts/{id}/root` | depends on state | The values of the post's kind root |
| `PUT /posts/{id}/categories` | as an edit | `{ version, primaryCategoryId, categoryIds }` |
| `PUT /posts/{id}/unit`, `PUT /contents/{id}/unit` | `content.unit.assign` | The unit must serve one of the post's categories |
| `POST /contents/{id}/act` | depends on the stage | A pipeline action (`start`, `submit`, `review`, `accept`, `return`, `reopen`); 422 with `problems` when DynamicFields refuses |
| `PUT /posts/{id}` | depends on state | Owner, assigned reviewer, or Desk (`content.publish`); body `PostEdit` |
| `POST /posts/{id}/submit` | owner | `{ version }` |
| `POST /posts/{id}/accept` | `content.accept` | `{ version, shiftId? }`; the shift id is optional and takes no part in any check |
| `POST /posts/{id}/assign` | `content.assign` | `{ version, assigneeId }`; the assignee must hold `content.review` on the post **now**, through a grant |
| `POST /posts/{id}/approve` | `content.review` | Assigned reviewer only |
| `POST /posts/{id}/return` | `content.return` | `{ version, reason }`; on the workflow's posts also the assigned reviewer |
| `POST /posts/{id}/transfer` | `content.transfer` | `{ version, fromShift }` |
| `POST /posts/{id}/schedule` | `content.publish` | `{ version, publishAt }`; keeps the kind's URL prefix with the post |
| `POST /posts/{id}/unschedule` | `content.publish` | `{ version }`; the post is Approved again and waits for the Desk |
| `POST /posts/{id}/publish` | `content.publish` | Plus the self-publish check |
| `POST /posts/{id}/unpublish` | `content.publish` | `{ version, reason?, note? }`; takes the live version down (`unpublished` or `takedown`) |
| `POST /posts/publish-due` | tenant-wide `content.publish` | A manual fallback: the module's clock publishes due posts by itself |
| `GET /public/{publicId}?culture=` | **anonymous** | Published snapshot only; tenant from host name or `X-Tenant` |
| `GET /public/resolve?prefix=&slug=&culture=` | **anonymous** | `found` (with the snapshot), `moved` (with `location`) or `gone`; 404 when no post ever had the address |
| `GET /public?page=&pageSize=&prefix=` | **anonymous** | The published posts with an address, for a sitemap |
| `GET /public/kinds` | **anonymous** | The kinds with a list page |
| `GET /public/authors/{language}[/{slug}]` | **anonymous** | Published author records |
| `GET /public/lists/{language}[...]` | **anonymous** | Published lists, see [Public addresses](/modules/contents/#public-addresses-lists-and-going-offline) |

Errors are problem details: 403 for a missing right, 404 for a Post the caller may not see, 409 for a stale `version`, a concurrent change or a domain rule, 422 when DynamicFields refuses the content, 503 when DynamicFields or Organization cannot be reached.

### Who assigns work

The setting `Content:Newsroom:WorkflowOwnsAssignment` (default `false`) decides who accepts and assigns:

- `false`: the shift's manager and Desk, as in the table above.
- `true`: on the **workflow's work** (a post with a running NewsRoom project, and its contents), post accept, assign, transfer and content assign need **`content.unit.assign`** instead, which only the workflow's service identity holds. People get 403. Other posts are still assigned by hand.
- **Return is the exception**: on the workflow's post, its assigned reviewer (while holding `content.review`) and anyone holding `content.return` may return it too.
- With `true`, `POST /contents` with a first assignee needs `content.unit.assign`.

The deployment turns it on, together with Elsa's `Elsa:Newsroom:ReviewerRole`, once NewsRoom bindings exist; installing NewsRoom does not flip it.

**What the caller may do.** A single post answers with `actions` (`accept`, `assign`, `return`, `saveCategories`, `editValues`, `submit`, `approve`, `publish`, `schedule`, `unschedule`, `translate`, `addContent`, `unpublish`), and a content with `actions`, `canEdit` and `canAssign`. Each is true when the state allows the step **and** the caller holds the right now. The pages show a button only then; every step is still checked when taken.

**Due posts and handover.** The module's clock (every `Content:ClockInterval`, 15 s, one replica per tenant under a database lock) publishes scheduled posts when they are due, under the URL prefix kept at scheduling, without asking DynamicFields. It also hands a post in review back to the queue (Accepted, no assignee) once its reviewer has had no `content.review` on it for `Content:Newsroom:ReviewHandoverGrace` (10 minutes). Posts scheduled before E3 have no kept prefix: publish or schedule them again by hand.

| Operation | Owner | Expected caller |
| --- | --- | --- |
| Create/edit/submit/get/list Post | Contents | Author, assignee, Desk, or authorized reader, checked per scope and state. |
| Accept, assign, approve, return | Contents | Shift Manager, active Editor, or Desk as appropriate. |
| Schedule/publish/unschedule/unpublish | Contents | Desk (`content.publish`). Due posts are published by Contents' own clock. |
| Plan/publish rota, check in/out, read effective shift timers | Shifts | Unit manager (`shifts.manage` on the unit) or the shift lead; Elsa reads running shifts with `shifts.view`. |
| Assignment where the workflow owns it | Contents | Elsa's service identity (`content.unit.assign`); all commands revalidate. Review handover is Contents' own clock. |

The API exposes stable module contracts rather than sharing internal application assemblies. Contents publishes tenant-scoped [integration events](/backend/integration-events/) through the outbox in the same save as each change (`content.post-created.v1`, `work-item-state-changed`, `validation-failed`, ...; records in `Content.Contracts`), and subscribes to `shifts.section-moved.v1` and `org.unit-*.v1`. Events complement commands and do not replace validation at the Contents boundary.

## Post document and cross-module communication

Most of this is built: Contents reads its kinds from Dynamic Fields, asks it to validate contents and posts (422 on refusal, 503 when it is unreachable) and reads units from Organization, all over HTTP with the caller's token. Keyword and Media checks are still the **target** design.

Contents owns the Post envelope, the document JSON, revisions, and all editorial decisions. Dynamic Fields owns reusable definitions and immutable form versions. Keyword owns canonical concepts; Contents owns the tag assignments on each Post. A future Media module owns binary assets, while Contents owns their editorial use. These boundaries apply whether modules run in one process or separate pools.

```mermaid
sequenceDiagram
    participant UI as Frontend
    participant C as Contents
    participant DF as Dynamic Fields
    participant K as Keyword
    participant M as Media (optional)
    UI->>C: Request allowed form for PostKind and category
    C-->>UI: Schema ID/version and Post envelope contract
    UI->>DF: Fetch published schema version
    DF-->>UI: Schema and presentation metadata
    UI->>C: Save Post envelope, document, Keyword IDs, asset IDs
    C->>C: Authenticate, authorize scope, check state/version
    C->>DF: Validate document content against server-selected schema version
    DF-->>C: Valid or JSON Pointer errors
    C->>K: Resolve submitted concept IDs (or use verified cache)
    K-->>C: Active tenant-visible concepts
    opt Post references media assets
        C->>M: Verify tenant ownership and asset readiness
        M-->>C: Asset status
    end
    C->>C: Persist Post, payload, tags, revision, and outbox atomically
    C-->>UI: Post and pinned form version
    C-->>K: Post link/tag/publication event after commit
```

The frontend may fetch schema and display metadata, but its validation is only a usability aid. On every write, Contents independently selects the permitted form mapping, checks the caller and Post state, validates the payload against that exact immutable version, validates Keyword and asset references, then saves the Post and an outbox event in its own transaction. A client cannot submit a different `schemaId` or `schemaVersion` to change the allowed shape. No cross-module transaction or database join is assumed.

If Dynamic Fields is unavailable, Contents may validate using a previously verified, retained schema snapshot for that exact version. Otherwise it rejects the write with a retriable service-unavailable response; it never silently skips validation. If Keyword or Media is optional and unavailable, existing IDs remain readable from saved snapshots, but new or changed references require a successful authoritative check. Events update Keyword backlinks and search projections after the Contents transaction; the source Post remains authoritative.

Dynamic Forms define data shape and field-level validation only. They cannot grant press/category access, change Post lifecycle, approve publication, or define Shifts/Elsa policy. Elsa and Shifts communicate with Contents through the same command/query APIs and cannot write Post or payload rows directly.

## Elsa's role and deployment choices

Elsa is optional orchestration infrastructure. Its workflow definitions can change timer behavior, reminders, reassignment/escalation paths, and scheduling policy, but Content remains the authority for valid state transitions. Shifts remains the authority for rota and shift clocks.

| Mode | Placement | Trade-off |
| --- | --- | --- |
| One-machine modular deployment | Enable Contents, Shifts, and Elsa in the same WebApi process/pool, with their own module services and database schemas. | Simpler operations and low network overhead; optional modules are still independently enableable. |
| Dedicated workflow pool | Separate Elsa into its own WebApi pool, with `Modules:Enabled=elsa`, its own durable database/schema, and calls to Contents/Shifts through the gateway. Keep `HotUnload=false` and upgrade by rolling restart. | Independent resource scaling and process isolation; adds service routing, secret distribution, shared package/catalog storage, and network/retry concerns. |
| ERP profile | Do not install/activate Contents, Shifts, or Elsa. | Newsroom features disappear while core Identity, Tenancy, and other ERP modules remain independent. |

In distributed deployments, all replicas must see durable workflow storage and consistent module packages/configuration. Use an outbox or equivalent delivery pattern for cross-module events. Never make an Elsa database outage corrupt Content state; queue/retry workflow commands and let the owning module validate them when retried.

## Delivery sequence

1. Agree the Post payload model, taxonomy ownership, revision/media approach, and invariants before expanding the starter entity.
2. Finalize the Content API and database migrations for every supported provider; keep tenant filters and audit/version semantics consistent.
3. Complete shift-aware authorization and tests for both direct user actions and Elsa client commands.
4. Define Elsa workflows for acceptance reminders, assignment delay, scheduled publish, and shift grace/handover. Persist timer state in Elsa, while retaining the source timestamps and transition checks in Contents/Shifts for recovery and correctness.
5. Add retries, idempotency keys, observability, operator recovery views, and an explicit policy for no eligible reviewer or failed publication.
6. Verify the same module package in all-in-one and dedicated-pool layouts, then verify that disabling/uninstalling optional newsroom modules leaves ERP modules operational.

Since the wave 5 cutover (Elsa E3 and Content #16), an approved NewsRoom project starts the Elsa workflow bound to its post kind and Section (see [Elsa](/modules/elsa/#default-workflows)). The old `NewsroomAutomationService` poller and Contents' `/automation/*` endpoints are gone: Contents publishes its own due posts and hands reviews back with its clock, and the workflow assigns. See [NewsRoom workflows](/modules/newsroom/workflows-and-assignment/) and [Authentication and authorization](/backend/auth-design/) for the original policy and shift decisions.
