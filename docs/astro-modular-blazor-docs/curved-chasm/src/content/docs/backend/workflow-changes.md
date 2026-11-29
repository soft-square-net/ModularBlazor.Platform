---
title: Workflow changes, step by step
description: What changed for the content-type workflows in each step, by repository. It covers the trial, steps 2, 3 and 4a, Elsa Studio in Arabic, the NewsRoom fix, and the work still in progress.
sidebar:
  order: 24
---

:::note[State on 2026-11-29]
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
| 4b | NewsRoom chooses the workflow per post kind and press; Elsa starts exactly that one | NewsRoom #10, Module.Elsa #17 | **Open** |
| 4c | ContentDesigner Workflow panel | ContentDesigner | Not started |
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
- The `elsa.view` scope with the audience `modular-elsa-viewer`, accepted on Elsa's API only.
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

## What is next

**4b (pull requests open: NewsRoom #10, Module.Elsa #17).** NewsRoom lists the workflows for the post kind and press, with a default; each approval line
chooses one; the project stores the definition, its exact version, the press and the end time; Elsa starts that one
and binds the run. NewsRoom #10 says who gains and who loses access, and asks for the install order Content,
then Module.Elsa, then NewsRoom, after a drain. Until 4b is merged, **NewsRoom does not choose or start the new run workflows**.

**4c.** The Workflow panel in ContentDesigner. Before it is built, the user sees every field it would show.
