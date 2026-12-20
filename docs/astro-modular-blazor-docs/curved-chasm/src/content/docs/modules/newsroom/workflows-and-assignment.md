---
title: Workflows and assignment
description: How NewsRoom binds Elsa workflows to post kinds and units, routes contents to Sections, enforces the Section categories rule, and assigns work to the people on shift.
sidebar:
  order: 3
---

:::note[Status: built]
NewsRoom's bindings, routing rules, workload read model and live boards are merged (N3, PR #3), and so are the Elsa
activities and default workflows (E1, E2, E3). `Elsa:Newsroom:ProjectWorkflow` no longer exists: bindings decide.

This page describes what is built. The approved design that replaces bindings with workflows chosen at approval is
[Content-type workflows](/modules/newsroom/content-type-workflows/) (planned, not shipped).
:::

## Workflow bindings

A **WorkflowBinding** maps a kind and a unit to an Elsa workflow definition and version:

| Key | Workflow |
| --- | --- |
| (post kind, unit) | The **main** workflow for posts of that kind produced by that unit |
| (content kind, unit) | The **sub-workflow** for each content of that kind inside the post |

Bindings are **inherited up the tree**: a binding on a Department applies to its Sections unless a Section has its own.
A kind is a DynamicFields field key, matched exactly; there is no binding for "every kind". NewsRoom does not check that
the definition exists. A binding without a version runs the **latest published** version of the definition.

A post kind with no binding anywhere up the path is a **setup error**: `setupError` on the project says so, and
`GET /projects/{id}/workflow` answers 409. When such a project gains a binding, NewsRoom publishes
`newsroom.project-binding-available.v1` and the workflow starts then.

| Method and route (under `/api/newsroom`) | Permission | What it does |
| --- | --- | --- |
| `GET /bindings?kindType=&kind=&unitId=` | `newsroom.manage` | The bindings of the units the caller manages |
| `POST /bindings` `{ kindType, kind, unitId, definitionId, definitionVersion }` | `newsroom.manage` on the unit | Bind |
| `PUT /bindings/{id}`, `DELETE /bindings/{id}?version=` | `newsroom.manage` on the unit | Change what runs, unbind |
| `GET /bindings/resolve?kindType=&kind=&unitId=` | `newsroom.workflow` or `newsroom.manage` | What applies on a unit; 409 when nothing |
| `GET /projects/{id}/workflow` | whoever may see the project | Its main workflow; 409 when nothing |

### Ask for the workflow again

The approval event that starts a workflow is published once. If Elsa could not handle it (for example, its setup was
incomplete), the project stays **Approved** with no workflow. Fix the setup, then use **Ask for the workflow again** on
the project, or `POST /api/newsroom/projects/{id}/workflow/ask` (no body).

| Answer | When |
| --- | --- |
| 200, the project | NewsRoom published `newsroom.project-binding-available.v1` again |
| 401 / 403 | Not signed in / no `newsroom.manage` on the unit of the binding that applies |
| 404 | The caller may not see the project |
| 409 | No binding applies, the project has no draft, or it is not Approved |

From reading Elsa's code, a second ask starts no second workflow. See
[Workflow troubleshooting](/reference/workflow-troubleshooting/#starting-workflows).

### Post workflows

Since step 4b, a post's main workflow comes from a list per **post kind**, for every press or for one press, and the
moderator chooses it at approval. Bindings still apply to projects approved earlier and to content kinds. See
[Which workflow a post runs](/backend/workflow-settings/#which-workflow-a-post-runs). For a project with a chosen
workflow, asking again needs `newsroom.manage` over the list it came from.

## Routing rules

A **RoutingRule** says which unit produces a content kind (`*` for any kind), for example "videos go to the unit
tagged `multimedia`". A rule targets a specific unit or a unit tag; linked tenants are not supported yet. The kind's own
rules are tried before the `*` ones, each group by `order`. A tag rule takes the first tagged unit, by path, that serves
one of the content's categories. Rules are the tenant's as a whole (`newsroom.manage` tenant-wide), and with no rule a
content stays with the post's Section.

| Method and route | Permission | What it does |
| --- | --- | --- |
| `GET`, `POST /routing-rules`, `PUT`, `DELETE /routing-rules/{id}` | `newsroom.manage` tenant-wide | `{ contentKind, unitId or unitTag, order }` |
| `POST /routing/route` `{ contentKind, categories }` | `newsroom.workflow` or `newsroom.manage` | `{ unitId, unitPath, ruleId }`, all null when no rule leads to a unit |
| `GET /sections/suggestions?categories=&postKind=&sectionId=` | `newsroom.moderate` | The Sections that could produce a post, best match first |

## The Section categories rule

A Section unit in Organization holds a list of post category ids (or `*`, meaning all). The rule:

> A post can be assigned to a unit only when at least one of the post's categories belongs to that unit.

- The Elsa activity **`EnsurePostInUnitCategories(postId, unitId)`** checks it when the moderator approves, before the
  project enters InProduction. It runs again whenever Contents reports that the post's categories or unit changed
  (`content.post-categories-changed.v1`, `content.post-unit-changed.v1`).
- On failure the workflow **returns the post to the moderator** (state NeedsModeration). It does not fail.
- **No bypass:** only the workflow's service identity holds `content.unit.assign`, so an ordinary user cannot set a
  post's unit directly and skip the check.
- Routing uses the same data to **suggest** the Section whose categories match.

## Assignment in the shift

Work goes to the people **on duty** in the target unit:

1. The workflow finds the **running shift** of the unit.
2. The shift's manager has a short delay to assign the item by hand.
3. Otherwise it is assigned automatically to the **least-loaded** person on the shift who holds the required role.
   NewsRoom keeps a read model of who is checked in and how many open items each person has, built from
   `shifts.checked-in.v1`, `shifts.checked-out.v1` and the work-item events.
4. At **handover**, `WorkInShift` gives a content whose assignee's shift ended to someone on a running shift. A review
   is handed back by Content (after `ReviewHandoverGrace`) and assigned again by the workflow.

**What counts as open work.** A work item counts for its assignee while it has not been removed
(`*.work-item-removed.v1`), its type is work and its state is not closed. Each item counts as one.

- Each module's declared **closed states** (the same list [My work](/backend/my-work/) uses) are read from the host's
  work-item type catalog, so an answered Elsa decision or a done Media reminder stops counting.
- `NewsRoom:ClosedWorkItemStates` adds `module:state` values on top (default
  `content:accepted,newsroom:Published,newsroom:Killed`): a tenant pipeline's final stages, a module that declares none,
  or one in another pool. Without the catalog it is used alone.
- `NewsRoom:NotWorkItemTypes` lists `module:type` values that never count (default `impersonation:notice`; empty:
  every type counts).
- A post's review counts for its reviewer while the post is in review.

An installed NewsRoom may need an upgrade or reinstall to receive the removal events. This was not run against a live
host.

**The workload read model.** Events have no versions and may arrive late, twice or in any order, so each change is
applied with the time it happened. A shift whose end never arrives stops counting `NewsRoom:StaleAttendanceHours` after
its planned end.

| Method and route | Permission | What it does |
| --- | --- | --- |
| `POST /workload/query { userIds }` | `newsroom.workflow` or `newsroom.manage` | Open items of up to 200 people |
| `GET /workload?unitId=` | `newsroom.workflow`, `newsroom.manage` or `newsroom.moderate` on the unit | Who is checked in, least loaded first |
| `POST /workload/reconcile?prune=` | `newsroom.manage` tenant-wide | Rebuild from Shifts and Content as the caller. Use `prune=true` only as a user who sees every shift and content |

Rights follow attendance. A shift member gets their role's permissions only from **check-in** until **check-out** (or
the scheduled end plus the grace period). Nobody on a shift has rights without checking in, and check-out revokes their
live subscriptions at once.

## Elsa activities

Built in E1 and E2 (`SoftSquare.Newsroom.*`). Elsa subscribes to integration events through the platform inbox:
`newsroom.project-approved.v1` (or `project-binding-available.v1`) starts the bound workflow, one instance per tenant
and project, a kill cancels it and its sub-workflows, and the other NewsRoom, Content and Shifts events tell waiting
activities to look again. **No wait trusts an event's content or order**: each reads the current state, so an early,
repeated or lost event changes when the workflow goes on, not what it does.

| Activity | Does |
| --- | --- |
| RouteToUnit | Applies the routing rules to a content kind |
| EnsurePostInUnitCategories | The categories rule above (treats `*` as a match); on failure, back to the moderator |
| WaitForRefiling | Waits for the moderator's fix after NeedsModeration |
| ProduceContents | Starts one sub-workflow per content (also for contents added later) and waits for the post |
| FileContentInUnit | Puts a content in the unit its kind is routed to |
| AssignInShift | Manager delay, then least-loaded role holder in the running shift |
| WorkInShift | As AssignInShift, and gives the work to the next shift when the assignee's shift ends |
| WaitForStage | Waits for a content work item to reach a stage |
| Deadline | Timers on a stage, escalating to the shift lead or the unit manager (uses `Elsa.Scheduling`) |
| DeskReview | Moves the project to ReadyForDesk; with a reviewer role, accepts and assigns a reviewer; waits for approval or return |
| PublishPost | Publishes or schedules an approved post (`newsroom-post` 1) |
| WaitForPublication | Waits until the desk publishes the post (`newsroom-post` 2); never publishes |
| Notify | Sends a live notification to a user or a unit |

A post that is published, by the workflow or by hand, ends the waits above with `ProjectEnded`.

## Events

| Event | When |
| --- | --- |
| `newsroom.proposal-submitted.v1` | A proposal is submitted |
| `newsroom.proposal-decided.v1` | A moderator approves, cancels or returns it |
| `newsroom.project-approved.v1` | A project has its draft post (once per project); Elsa starts its workflow |
| `newsroom.project-reapproved.v1` | A moderator fixed a project in NeedsModeration |
| `newsroom.project-state-changed.v1` | A PostProject changes state |
| `newsroom.project-binding-available.v1` | An approved project that had no binding has one now |
| `newsroom.project-details-changed.v1` | Its kind, Section or categories changed while its state did not |
| `newsroom.work-item-assigned.v1` | A project got its Section, or another one (the shared work-item contract) |
| `newsroom.work-item-state-changed.v1` | A project's state changed; `Sequence` is the project's version |

They use the platform [integration events](/backend/integration-events/) envelope: type, org, tenant, unit path,
subject and data, written to the outbox in the same save as the change.

## Live updates

Boards are told that something changed, without content: `newsroom.proposal.changed` and `newsroom.project.changed`
with `{ id, state, version, unitId }`, on `newsroom:board:{unit}` for the unit and every unit above it, and on the
platform's `unit:{id}` topics. Drafts send nothing. A board is open to `newsroom.moderate`, `newsroom.projects`,
`newsroom.workflow` or `newsroom.manage` on its unit or above. Delivery is best effort: a page reloads through the API.

[My work](/backend/my-work/) combines the work-item events of NewsRoom, Contents and the other modules into one list per
person.
