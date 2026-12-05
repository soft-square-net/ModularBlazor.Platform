---
title: Workflow changes, step by step
description: What changed for the content-type workflows in each step, by repository. It covers the trial, steps 2, 3 and 4a, Elsa Studio in Arabic, the NewsRoom fix, steps 4b and 4c and what comes next.
sidebar:
  order: 24
---

:::note[State on 2026-11-30]
**Merged** means the pull request is on `main`. It does not mean released or deployed. For this work only the platform
packages were released, as `1.0.0-preview.11`, which contains step 2's platform part. No module release was made for it.
All new switches are **off**.
:::

Related pages: [Problems and decisions](/backend/workflow-decisions/),
[How to change these choices](/backend/workflow-settings/) and
[Workflow troubleshooting](/reference/workflow-troubleshooting/).

## Summary

| Step | What | Repositories and pull requests | State |
| --- | --- | --- | --- |
| Before | Elsa's API needs the workflow permission for the whole tenant | Module.Elsa #12 | Merged |
| 1, trial | Per-tenant Elsa, Studio in a tab, scope filter, run viewer | Module.Elsa #11, Platform #73, ContentDesigner #18 | Drafts, **never to be merged** |
| 2 | Ask user, decision dialog, run timeline, Studio hosting | Platform #75, Module.Elsa #13 | Merged; Platform `1.0.0-preview.11` published |
| Studio language | Elsa Studio in Arabic and right to left | Module.Elsa #14 | Merged |
| 3 | Content: run on the post, commands, locks, processing times | Content #23, ContentDesigner #19 | Merged |
| 4a | Per-tenant engines, press filter, guarded activities, default workflows; draft takeover closed | Content #24, Module.Elsa #15 | Merged |
| 4a follow-up | A press reads only the shipped `system` workflows | Module.Elsa #16 | Merged |
| NewsRoom fix | "Ready for desk" link; an approved project whose workflow never started | NewsRoom #9 | Merged |
| 4b | NewsRoom chooses the workflow per post kind and press; Elsa starts exactly that one | NewsRoom #10, Module.Elsa #17 | Merged |
| 4c | ContentDesigner Workflow panel | Module.Elsa #19, ContentDesigner #20 | Merged |
| 5 | Other modules provide steps and events | Design document first | Not started |

## Step 1: the trial

The trial built prototypes to prove or disprove four risky pieces. Its pull requests are not merged; later steps ported
what was useful.

| Piece | Result |
| --- | --- |
| Elsa in each tenant's database | Works, PostgreSQL only. **One engine per tenant** was chosen over one shared engine |
| Elsa Studio in a Studio document tab | Sign-in, tenant and editing work. Arabic and right to left did **not** |
| Press filter in front of Elsa's API | Works, with two changes to the plan: runs need their own press label, and press authors may not use newsroom activities before Content checks them |
| Read-only run viewer in a ContentDesigner window | Works, but nothing limited it to one run |

Measured in the trial (a test process, PostgreSQL 17 in a container, one workflow per tenant): one engine per tenant
cost about 2.9 MB managed and 4 MB private memory, 3 idle database connections per replica and about 0.75 s to add a
tenant. A shared engine cost less, but it needed a connection swap that Elsa does not support, and Elsa asked for a
connection four times with no tenant. More than 20 tenants, load and other database engines were not tried.

## Step 2: asking people, and seeing a run

**Platform (#75)**

- A generic [decision task](/backend/decision-tasks/) contract with a JSON Schema subset, and `DecisionAccess`.
- "My work" items of type `decision` with a live notice, and the dialog `platform/decision` in English and Arabic.
- `IRunRecordAccess`: asks the record's module whether the caller may see a run's record.
- The `elsa.view` scope with the audience `modular-elsa-viewer`, accepted on Elsa's API only (since the
  [post check for press users](/backend/workflow-scopes/#a-press-and-a-posts-run), also on Content's run check).
- Studio's two sign-in clients, registered only when their redirect URIs are set; the app host route `/studio/elsa/`
  with `frame-ancestors`.

**Module.Elsa (#13)**

- The **Ask user** activity, the `decision_tasks` table (migration `DecisionTasks`), the answer routes and a sweeper that
  delivers stored answers.
- The trimmed run timeline, `GET /api/elsa/runs/{runId}/timeline?record=`.
- `ElsaViewerGate`: a viewer token may only read what draws a run.
- The Studio host app, with its sign-in fallback fixed.

## Studio in Arabic (Module.Elsa #14)

- Elsa Studio 3.9.0's packages carry no translation. The host now has its own provider and `ar.json`, and
  MudBlazor's right-to-left provider. 637 fixed texts are translated, and a test fails on a new one.
- Whoever frames Studio must add `culture=ar` or `culture=en` to the address.
- Arabic uses the Gregorian calendar (`ar`, not `ar-SA`).
- **Still English** (approximate counts): about 135 texts built at run time (some may be caught), about 55 texts that
  skip the translator, and what the server sends, such as 53 activity names. The diagram and the code editor stay left
  to right. No native speaker reviewed the Arabic.

## Step 3: Content keeps the record (Content #23, ContentDesigner #19)

- The post stores its **run ID**, bound once.
- One **command route**, `POST /api/content/posts/{id}/workflow/commands`, for the engine only.
- A visible **Processed** state.
- **Content locks** with expiry and a forced release.
- **Processing times** on the press and the section.
- The **run-record** route that the timeline asks.
- A per-tenant switch, `commandsOnly`, off by default. While it is off every post keeps the manual rules, commands are
  refused and there are no locks.
- Migrations for the four database engines, including `RunSchedules`.
- ContentDesigner shows who holds a lock, is read-only while someone else holds it, and refreshes your own lock while
  you edit.

The command table, the manual rules that stop and the lock rules are in Content's `docs/workflow-runs.md` (and `.ar.md`).

## Step 4a: engine, guards and default workflows

**Module.Elsa (#15)**

- **One engine per tenant**, with the `elsa` schema in the tenant's database (`Elsa:PerTenantDatabases`).
- **Press labels** on definitions and on runs, and the fail-closed **press filter** (`Elsa:PressFilter`).
- **Guarded run activities.** They take no post, press or run ID: the engine's own record of the run supplies them. In a
  run, the older newsroom activities fail.
- **Ask-and-act questions.** Asking and doing what was answered is one activity. The module writes the question, the
  answer is used once, and a workflow author cannot rewire it.
- Two **default workflows** as JSON files, `newsroom-run-post` and `newsroom-run-content`, read-only in each tenant. The
  workflows written in code stay registered.
- A **test start** route for trying them (`Elsa:Newsroom:TestStart`). The module migration is
  `RunBindingsAndAuthorizations`.

**Content (#24):** the engine can no longer take a draft from its owner without the owner's own decision.

The module's guide is `docs/content-workflows.md` (and `.ar.md`).

**Not tried for 4a:** no browser check in either language, never run against a real Content, NewsRoom or Platform (its
tests use stand-ins on a real PostgreSQL), and the move to per-tenant engines was not rehearsed.

## The NewsRoom fix (NewsRoom #9)

- A project page that refuses the reader (403 or 404) now explains where post work is and links to Contents. It shows
  nothing of the project and adds no right.
- **Ask for the workflow again:** `POST /api/newsroom/projects/{id}/workflow/ask`, and a button on an approved project
  that has a draft. It needs `newsroom.manage` on the unit of the binding that applies.
- Deploy both the server and the client part. There is no migration and no platform package change.
- 344 tests passed. When this page was written the browser check was **not finished**: the link had passed for the desk
  in English and Arabic and for the reviewer in English; the stuck project had not been checked.

## Step 4b: choosing the workflow (NewsRoom #10, Module.Elsa #17)

**NewsRoom**

- A list of **post workflows** per post kind, for every press or for one press. Each entry names a definition, its
  **exact version** and names in English and Arabic; each list has at most one default. Page:
  `/newsroom/admin/workflows`.
- Each approval line chooses one. The preselected entry is the press's default, else the system's.
- The project stores the press, the workflow, its version and the **end time** (approval time plus Content's processing
  time).
- **No switching.** Two exceptions apply before anything can run: a correction of kind or press on a project without its
  draft post chooses again, and a project approved while nothing was listed can be given a workflow.
- A draft post belongs to one project only. Migration `PostWorkflows` (four database engines).

**Module.Elsa:** it passed no end time to a run, checked the press label only for run workflows, and could start an
unpublished latest version. Now it runs exactly the chosen version and refuses another press's definition. It only adds
refusals.

**Who gains and who loses**

| | Change |
| --- | --- |
| Gains | `newsroom.manage` on a press now manages that press's list and default, reads the system's entries, and may ask again for projects of its press's entries |
| Gains | Anyone with `newsroom.moderate` or `newsroom.manage`, in any scope, can read the names and definition IDs offered for any press and kind |
| Loses | `newsroom.manage` on a unit only no longer decides which workflow new approvals run, and cannot read the new list (404) |
| New need | Approving needs Content to answer the processing-time request for the moderator, else 503 |
| After the upgrade | New projects get **no workflow** until a tenant admin checks the converted entries |

**Install order:** Content, then Module.Elsa, then NewsRoom, after a drain. The steps are in NewsRoom's README,
"Upgrading to post workflows" (and `.ar.md`).

**Checked:** the automated tests, and a browser check in English and Arabic with real modules and Elsa's three settings
off. **Not tried:** among others, a run to publication, approval as a moderator who is not an admin, upgrading a running
system with data, and the press filter or per-tenant engines on. Neither pull request had an independent review.

:::caution
A run workflow such as `newsroom-run-post` moves on only while Content's `commandsOnly` switch is **on**. With it off the
instance is created, its first step keeps retrying and the project stays **Approved**. The switch stays off until all of
step 4 is installed, so **do not list a run workflow in a real tenant before then**. NewsRoom's and Module.Elsa's READMEs
say this too (NewsRoom #11, Module.Elsa #18).
:::

## Step 4c: the Workflow panel (Module.Elsa #19, ContentDesigner #20)

ContentDesigner's studio has a **Workflow** pane. It only reads, with the signed-in user's own token, so Content, Elsa and
NewsRoom each decide what that user gets. ContentDesigner has no route for it and adds no right.

| Part | Who sees it |
| --- | --- |
| The run's status and times, the time the whole post is due, each step's name, kind, status and times, and the due time of a step that waits for an answer | Whoever may see the post |
| The NewsRoom project: state and reason, post kind, section, approval, last update, the chosen workflow (or, for an older project, the binding), setup and draft problems | Whoever can already open the project |
| **Diagram**: Elsa Studio's read-only viewer in a window | Whoever may see the post, has a Studio to open, and holds the workflow rights with which Elsa gives them the run and its workflow. With the press filter off that is `workflow.view`, `workflow.run` and `workflow.design`, each for the whole tenant |

**Not shown:** who or what a step waits for, past answers, typed notes or fields, the contents' own tasks, and why a run
faulted.

**Module.Elsa:** the [run timeline](/backend/decision-tasks/) now also gives the post's end time, each waiting question's
due time, each step's type, and whether to offer the diagram. It leaves out the shipped workflows' internal step names
and the names Studio makes up.

:::caution
A name that a workflow's author gives a step is read by **everyone who may see the post**. Elsa Studio says so on the
workflow definition pages. The diagram button restricts nothing: what its user can read is what Elsa's API gives them,
and the viewer is not limited to one run.
:::

- **No timeline** for a post without a run: Content names a run only for the run workflows.
- **No due time** for a wait on a timer.
- **No diagram** without Studio, or for a press's user on a tenant-made `system` workflow they cannot read. The timeline
  shows.
- Whether Elsa itself must check that a press's user may see the post is **still open**. It is needed before the press
  filter is switched on. Step 4c does not change the filter.

The panel is described in ContentDesigner's README, "The Workflow panel" (and `README.ar.md`).

## What is next

**5.** Other modules provide steps and events. A design document comes first.
