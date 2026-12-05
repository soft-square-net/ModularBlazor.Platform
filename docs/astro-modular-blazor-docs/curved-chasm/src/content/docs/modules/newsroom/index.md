---
title: NewsRoom
description: The NewsRoom module turns a member's story proposal into one or more post projects, routes each one to an Organization Section, and lets an Elsa workflow drive the work through Shifts and Contents.
sidebar:
  order: 1
---

:::note[Status: built]
NewsRoom is phase **P4** of the newsroom plan, built in waves 5 and 6 in the repository
[`ModularBlazor.Module.NewsRoom`](https://github.com/soft-square-net/ModularBlazor.Module.NewsRoom) (Platform
1.0.0-preview.9).

- **Merged:** N1, proposals (PR #1); N2, moderation and post projects (PR #2); N3, workflow bindings, routing rules,
  the workload read model and live boards (PR #3); N4, the client pages (PR #4); Content's create-post key and the
  studio's **Workflow status** pane (PR #5); a project that follows a scheduled post, and "My proposals" only for
  proposers (PR #6); the **moderation and project boards** and [My work](/backend/my-work/) support (PR #7).
- The Elsa side is merged too: the default workflows run the projects. See [Elsa](/modules/elsa/#default-workflows).
- **Not verified:** the boards in the light theme, and a whole run with Elsa and the boards together in a browser.
:::

:::caution[Next: content-type workflows]
An approved design (2026-11-29, not shipped) moves the newsroom's process into Elsa. It adds workflows per post kind
and press, chosen at approval, parallel section tasks, processing times and content locks. Step 1, the trial, is
running; the rest awaits approval. See [Content-type workflows](/modules/newsroom/content-type-workflows/) and
[Elsa Integrations](/backend/elsa-integrations/).
:::

The **NewsRoom** module owns the editorial *planning* of a story: the **proposal** a member sends, the **moderation**
decision, and the **post project** that follows each approved post from production to publication. It does not own
posts, contents, shifts or units. It drives them through the owning modules' contracts:

- **Organization** owns the unit tree (Org → Sector → Department → Section) and its members.
- **Shifts** owns who is on duty in each unit, and grants their rights between check-in and check-out.
- **Contents** owns posts and contents, their stages and their checks against DynamicFields.
- **DynamicFields** owns the field definitions: the proposal form, and the root post fields that *are* the post kinds.
- **Elsa** runs the workflow bound to each post kind, and a sub-workflow per content kind.

The module's id, route prefix and database schema are `newsroom`. Shifts and NewsRoom **require** the Organization
module. It runs on PostgreSQL, SQL Server, MySQL and Oracle, in English and Arabic.

## The flow

```mermaid
flowchart LR
    Member["Member"] -->|"proposal: title, image, body, suggested categories"| Proposal["Proposal (NewsRoom)"]
    Proposal -->|"submit"| Moderator["Moderator: planning desk or shift role"]
    Moderator -->|"approve: kind + Section, one or more"| Project["PostProject (NewsRoom)"]
    Moderator -->|"cancel or return"| Proposal
    Project -->|"create draft post"| Content["Contents: post + contents"]
    Project -->|"start bound workflow"| Elsa["Elsa: workflow per post kind"]
    Elsa -->|"category check, then set unit"| Content
    Elsa -->|"assign in the running shift"| Shifts["Shifts: who is on duty"]
    Content -->|"stage and validation events"| Elsa
    Elsa -->|"desk review, schedule, publish"| Content
```

1. A **member** (a person linked to an identity, usually an employee) writes a **proposal**: a title, an optional
   image and body, and suggested categories.
2. The **moderator** approves or cancels it, or returns it for changes. On approval they set, for **each post** the
   proposal becomes, the **post kind** and the **Section** that will produce it. One proposal can become several posts.
3. For each post, NewsRoom asks Contents to create the draft post (seeded from the proposal), creates a
   **PostProject**, and starts the Elsa workflow **bound** to that kind and Section.
4. The workflow checks that the post's categories belong to the Section, sets the post's unit, splits the work into
   contents, and assigns each to someone **on shift** in the right unit.
5. Contents check every content against its DynamicFields definition before review, and the whole post before it is
   approved, scheduled or published.

## Pages

- [Proposals and projects](/modules/newsroom/proposals-and-projects/): the two entities, their states, and moderation.
- [Workflows and assignment](/modules/newsroom/workflows-and-assignment/): bindings, routing, the Section categories
  rule, shift assignment, events and live updates.

## What it builds on

| Module | What NewsRoom uses |
| --- | --- |
| Organization | `IUnitDirectory` (units, ancestors, `CategoriesOf`, `MembersOf`), `UnitScopes.For(path)`, `org.*.v1` events. A Section's categories may be `*` (all). |
| Shifts | `Shifts.Contracts` events (`shifts.checked-in.v1`, `checked-out`, `handover`, `ended`, ...), the running shift of a unit and its rota roles. Rights exist only between check-in and check-out. |
| Contents | `Content.Contracts`: `content.post-created.v1`, `work-item-assigned`, `work-item-state-changed`, `validation-failed`, `post-unit-changed`, `post-categories-changed`. Content stages are the work-item states. |
| DynamicFields | The proposal field `proposal.default` (each tenant creates it once from `docs/proposal.default.json` in the repository; DynamicFields has no starter for it), and the published root post fields (`post.article`, `post.news`, `post.video`, ...) with their URL prefixes. |
| Platform | [Integration events](/backend/integration-events/), [live updates](/backend/live-updates/), the work-item contract (`WorkItemRef`, `WorkItemSnapshot`) and grants on unit scopes. |

## Permissions

| Permission | Lets you |
| --- | --- |
| `newsroom.propose` | Write and submit proposals. Authors also need `dynamicfields.read`, because NewsRoom checks the form as them. |
| `newsroom.moderate` | Approve, cancel or return proposals, and fix or kill post projects. Held on a unit scope: either standing (a planning-desk position) or from a shift role (only while checked in). The moderator also needs Content's author permission in the post's categories, because Content makes the draft post as them. |
| `newsroom.projects` | Follow post projects on your Section or proposal unit |
| `newsroom.workflow` | The workflow service: read projects and their proposals (never drafts) and report project states. Grant it to `elsa-workflows` tenant-wide. |
| `newsroom.manage` | Workflow bindings on its units; tenant-wide, also routing rules and reconciling the workload |

A grant is tenant-wide or on a unit scope (`unit:{id}`), which covers the unit and every unit below it. When
Organization moves a unit (`org.unit-moved.v1`), the stored unit paths follow.

## Settings

| Key | What it is |
| --- | --- |
| `NewsRoom:ApiBaseUrl` | Where NewsRoom calls DynamicFields and Content. Empty by default, so create, submit and approve answer 503 until it is set. |
| `NewsRoom:MaxProjectsPerApproval` | How many post projects one approval may make (10) |
| `NewsRoom:DraftLeaseSeconds` | How long a draft-post request holds its project before another may retry (90) |

## Pages in the client

The **NewsRoom** menu shows only the entries the caller's permissions allow, in English and Arabic, light and dark.

| Page | What it does |
| --- | --- |
| `/newsroom/proposals` | **My proposals**, with states and the moderator's note. Only for holders of `newsroom.propose` |
| `/newsroom/proposals/new`, `/newsroom/proposals/{id}` | The proposal form (`proposal.default`), save draft, submit, delete a draft; problems by field |
| `/newsroom/queue`, `/newsroom/queue/{id}` | **Moderation queue**, and a proposal as its moderator reads it: approve (1 to 10 posts), return with a note, cancel |
| `/newsroom/projects`, `/newsroom/projects/{id}` | **Post projects**: state, setup error, draft retry, fix, kill, the link to the post |
| `/newsroom/moderation-board` | Columns Submitted, Returned, Approved, Cancelled (`newsroom.moderate`) |
| `/newsroom/project-board` | Columns Approved, In production, Needs moderation, Ready for desk, Scheduled, Published, Killed |
| `/newsroom/admin/bindings`, `/routing`, `/workload` | Bindings, routing rules and a unit's workload (`newsroom.manage`) |

The **boards** only read: each column is the queue or project list with a state filter, so a board shows exactly what
that list would show you, 20 cards at a time with **Show more**. A card links to the page where the actions are. Nothing
is dragged, and no card shows a deadline (neither entity has one). People are named through the platform's user-name
service, else "Unknown user", never an id.

A project is a [My work](/backend/my-work/) item of type `project` (page `newsroom/projects/{id}`, closed states
`Published` and `Killed`). It is assigned to its Section, so it shows for the Section's current members when
Organization provides unit memberships (Platform preview.10).

In the ContentDesigner studio, NewsRoom adds the **Workflow status** pane: the project's state and reason, setup and
draft errors, the bound workflow and a link to the project. It shows the binding that applies now, not a running
workflow's progress. A layout saved before the pane existed hides it: use **Reset layout**.

The temporary pieces the workflows replaced (Elsa's poller, Content's `/automation/*` and shift-based accept and
assign) are gone since Elsa E3 and Content #16.
