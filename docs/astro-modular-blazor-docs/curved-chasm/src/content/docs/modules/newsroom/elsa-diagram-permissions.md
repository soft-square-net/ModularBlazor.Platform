---
title: Elsa diagram permissions
description: For each way of looking at a workflow or a run (Studio's designer, a read-only definition, Elsa's run viewer, the timeline and project facts in the ContentDesigner Workflow panel), the rights, scopes and press rules it needs, who has them by default and what happens without them.
sidebar:
  order: 6
---

:::note[State on 2026-11-30]
Everything here is merged, including step 4c (Module.Elsa #19, ContentDesigner #20, docs Platform #84). Merged does not
mean released or deployed. The press filter is **off by default**.
:::

Related pages: [Elsa press filter: on vs off](/modules/newsroom/elsa-press-filter/),
[Elsa Integrations](/backend/elsa-integrations/), [Workflow scopes and permissions](/backend/workflow-scopes/),
[Decision tasks](/backend/decision-tasks/) and [Workflow troubleshooting](/reference/workflow-troubleshooting/).

## The views

| View | What it shows | Where |
| --- | --- | --- |
| [Studio definition designer](#studio-definition-designer) | A workflow's diagram, editable | Elsa Studio, `/studio/elsa/workflows/definitions` |
| [Read-only definition](#read-only-definitions) | A workflow's diagram that cannot be saved | The same designer, for a shipped workflow or a user without the right to change it |
| [Elsa's run viewer](#elsas-run-viewer-the-diagram) (the **Diagram**) | One run drawn on its workflow, with the run's data | A window opened from the ContentDesigner Workflow panel |
| [Run timeline](#the-run-timeline) | A trimmed list of a run's steps. No diagram | ContentDesigner's Workflow panel |
| [Project facts](#the-project-facts) | The NewsRoom project behind the post. No diagram | The same panel |
| [Workflow status pane](#newsrooms-workflow-status-pane) | The project's state and workflow. No diagram | A NewsRoom pane in the studio |

There is **no separate read-only definition viewer** in step 4c. Step 4c added the timeline's new fields, the panel and
the Diagram button. The trial's viewer was never merged.

In the tables below, `view`, `run` and `design` mean `workflow.view`, `workflow.run` and `workflow.design`.
**Tenant** means granted for the whole tenant, and **press** means granted for `press:{id}`. A category or section grant
opens nothing in Elsa's API. What each filter setting changes in full is on
[the press filter page](/modules/newsroom/elsa-press-filter/).

## Studio definition designer

| To do this | Filter off | Filter on |
| --- | --- | --- |
| Open a definition | `view`, tenant | `view`: tenant for all; press for that press's and the shipped ones |
| Save, publish, delete | `design`, tenant | `design`: tenant, or press for that press's own |
| Run it | `run`, tenant | `run`: tenant, or press for that press's own |

- **The press rule (filter on):** a definition labelled for a press accepts only the
  [listed activities](/backend/workflow-scopes/#who-may-do-what-with-the-filter-on), whoever edits it. A definition's
  label cannot be changed.
- `design` alone opens nothing: reading needs `view`.
- Studio signs in as `elsa-studio` with the `api` scope. It must be served at `/studio/elsa/`.

**Without the right:** filter off, Elsa answers 403. Filter on, a definition the user may not read answers 404, and a
change they may not make answers 403. Studio shows its own error text; some of it stays English in Arabic.

## Read-only definitions

| Case | Needs | What happens on a change |
| --- | --- | --- |
| A shipped workflow (`newsroom-run-post`, `newsroom-run-content`) | The same right as opening any definition | Imported as read-only. With the filter on, every change is refused with 403, for tenant admins too. Copy it under a new name |
| A user with `view` and no `design` | `view` | Saving is refused with 403 |
| A press user opening a tenant-made `system` workflow | | Not readable: 404 |

## Elsa's run viewer (the Diagram)

The viewer returns **the whole run and the whole definition**: inputs, outputs, expressions, variables and the journal.
Read only does not mean limited. It signs in by itself as `elsa-viewer` with the `elsa.view` scope. That token is
accepted **only** under `/api/elsa/elsa/api`, may call only the routes that draw a run, and adds no right. It is **not
limited to one run**.

### What it needs

| Filter | Rights |
| --- | --- |
| Off | `view` **and** `run` **and** `design`, each **tenant** |
| On | To read the run: tenant `view` or `run`; or press `view` or `run` for the **run's press** (never `system`). **And** to read its workflow: tenant `view`; or press `view` for the workflow's press; or, for a shipped workflow, `view` on any press |

**Why `design` with the filter off:** the viewer reads activity executions with `POST activity-executions/report`.
Without the filter, a `POST` that is not a run call counts as a change. Before step 4c a user with `view` and `run` got a
viewer that said they had no permission. On 2026-11-30 the user decided to **keep it as built**: such a user gets no
button. See [the future option](#future-option-widen-access).

### When the Diagram button shows

All of these must be true:

1. The user may see the post (the button is part of the post's timeline).
2. The user holds the rights above for **this** run and its workflow.
3. The deployment serves Elsa Studio. Elsa asks the gateway for Studio's settings file and keeps the answer for a
   minute. Any failure means no button.

**The button is only a hint.** Hiding it restricts nothing: Elsa's API decides what the user can read, with or without
the button.

**Without it:** no button; the timeline is all. An open window is closed when the button goes away. Typical cases are no
Studio, missing rights, and a press user on a tenant-made `system` workflow they cannot read, also when the run is for
their own press's post.

## The run timeline

`GET /api/elsa/runs/{runId}/timeline?record=content:post:{id}`

| Needs | Details |
| --- | --- |
| **No workflow right** | In either filter setting. Press grants for workflows play no part |
| The right to see the post, as **Content** decides it | The post's owner, its assignee, or a holder of `content.accept`, `content.assign`, `content.return`, `content.publish`, `content.editor`, `content.manage` or `content.unit.assign` on one of the post's scopes (its press, a category, its unit or a unit above) |
| The run must be the post's stored run | Content answers both questions together, on `run-records/post/{id}/runs/{runId}` |
| Deployment | The record's module is listed in `Elsa:Timeline:RecordModules` (default `content`), and `Runs:RecordCheckBaseUrl` or `Lookups:RemoteBaseUrl` is set |

**What it shows:** the run's status, start and finish and the post's due time; each step's name, type, kind, status,
start and completion; the due time of a step that waits for an answer; at most 500 steps. **Not shown:** the diagram,
who or what a step waits for, past answers, typed notes or fields, the contents' own tasks, variables, inputs, outputs,
and why a run faulted.

:::caution
A name that a workflow's author gives a step is read by **everyone who may see the post**. The shipped workflows'
internal step names are not shown.
:::

**Without it:** the route answers **404** for every reason, so it does not tell whether a run exists. The panel then
says the history is not available, or that Content does not show the post. A post with no run (an older workflow, or
none) says that no run is recorded. A wait on a timer has no due time. The panel reads again every 10 seconds while the
page is visible.

The panel only reads, with the user's own token. ContentDesigner adds no route and no right for it, and the pane works
for someone who may see the post but not arrange its design.

## The project facts

The panel also shows the NewsRoom project, to **whoever can already open that project**:

| Who | Scope |
| --- | --- |
| The proposal's author | |
| `newsroom.moderate` | The proposal's unit or a unit above |
| `newsroom.workflow` (the workflow service) | The project's Section or a unit above |
| `newsroom.projects` | The project's Section or proposal unit, or a unit above |

It shows the state and its reason, post kind, Section, approval, last update, the chosen workflow's name, definition,
version and end time (or, for an older project, the unit's binding), and setup and draft problems. A press grant for a
workflow right gives nothing here.

**Without it:** the part is simply absent. The panel does not say whether there is no project or no access. For such a
user each refresh makes one project request that NewsRoom refuses.

## NewsRoom's Workflow status pane

It shows the project's state and the bound or chosen workflow, not the run's progress. It follows NewsRoom's rule for
opening a project, above. Step 4c did not change it.

## Who gets which by default

**Nobody gets a `workflow.*` right by default.** Module.Elsa only registers the three permissions. No role, membership or
seed in the platform or the module grants them:

| Who | `workflow.*` by default | Note |
| --- | --- | --- |
| Platform admin | No | The role holds only the three platform permissions, unless the deployment adds more under `Access:Roles` |
| Tenant admin | No | The membership gives none. A holder of `access.grants.manage` (an organisation seed's admins) can grant them |
| The workflow service account | No | Its [tenant-wide list](/reference/roles-and-permissions/) has no `workflow.*` |
| Editors, desk, writers, moderators, reviewers | No | Their Content and NewsRoom rights give the **timeline** for posts they may see, and the project facts where NewsRoom shows the project |

Where these pages say "tenant admins see all workflows", they mean a tenant admin who **has been granted** the rights for
the whole tenant. A development or demo script may grant them to its test accounts; that is not a product default.

So by default, a person who works on a post sees its timeline, and **nobody sees Elsa's diagram or the designer** until
someone grants the rights.

## Examples

| User | Designer | Diagram of a post's run | Timeline | Project facts |
| --- | --- | --- | --- | --- |
| Writer of the post, no workflow right, no NewsRoom right | No | No | Yes | No |
| Moderator of the unit, no workflow right | No | No | If Content shows them the post | Yes |
| Tenant `view` + `run`, filter off | Opens, cannot save | No | If Content shows them the post | By NewsRoom's rule |
| Tenant `view` + `run` + `design`, filter off | Yes | Yes, if they may see the post and Studio is served | The same | By NewsRoom's rule |
| Press `view` + `run`, filter off | No | No | If Content shows them the post | By NewsRoom's rule |
| Press `view` + `run`, filter on, shipped run workflow, own press's post | Opens shipped and own, cannot save | Yes, if they may see the post | If Content shows them the post | By NewsRoom's rule |
| The same user, tenant-made `system` copy of that workflow | Cannot open the copy | No | If Content shows them the post | By NewsRoom's rule |

The panel's rows were checked for step 4c in English and Arabic in a browser, or through the API. The press user's own
post right is checked by Content for the panel, but **Elsa's API does not check it** for the viewer: see
[the post access check](/modules/newsroom/elsa-press-filter/#the-post-access-check).

## Future option: widen access

:::note[Not decided and not built]
**The option:** with the press filter **off**, treat the viewer's `POST activity-executions/report` as a **read**, so
that a user with tenant `view` and `run` can open the diagram **without `design`**. The user was asked on 2026-11-30 and
chose to **keep it as built**. This note records the option for later. Adopting it widens access to Elsa's API and needs
a new yes.
:::

| Pros | Cons |
| --- | --- |
| A support or monitoring person can see diagrams **without `design`**. Today, giving them the diagram also lets them create, publish and delete **any** workflow of the tenant | **Widens Elsa's API:** users get a call they are refused today, whether or not they use the button |
| The same rights then open the diagram with the filter on or off | It is an exception to the simple rule "every other method is a change". It must match that method and exact path, nothing more |
| With the filter off, `view` already reads activity executions through `GET` calls, so the extra data is expected to be small. This comes from the permission rule in code; the two answers were **not compared** | An Elsa upgrade could change what the route does or returns, so the exception must be checked at each upgrade |
| The change is small | The viewer is not limited to one run, so the report is readable for **every** run of the tenant that the user can name |

**What would have to change**

1. **Module.Elsa, the permission middleware** (`ElsaWorkflowPermissionMiddleware`): with the filter off, count that one
   `POST` as a read. Decide whether it takes `view` alone, or `view` or `run`, as with the filter on. The viewer still
   needs `run` to read the run itself.
2. **The button rule** (`RunViewerRights.MayDraw`): drop `design` from the filter-off case, so the button matches the API.
3. **Tests:** the test that holds the button to Elsa's real answers, over `view`, `run` and `design`, with the filter off
   and on; and tests that no other `POST` became a read.
4. **Docs:** these pages, [Workflow scopes](/backend/workflow-scopes/), [Elsa Integrations](/backend/elsa-integrations/),
   [Decision tasks](/backend/decision-tasks/), and the READMEs of Module.Elsa and ContentDesigner, in English and Arabic.

No data, setting or migration changes.

### Other ways of widening access

These are **different** options, listed so that they are not confused with the one above. Neither is decided, built or
proposed.

| Idea | Pros | Cons | What it would take |
| --- | --- | --- | --- |
| **Everyone who may see the post gets Elsa's diagram** | One rich view for all | **Decided against on 2026-11-29** in favour of the trimmed timeline: the viewer returns the whole run and definition, and is not limited to one run | A viewer limited to one run and to chosen fields, with Content's check on every call. That does not exist |
| **Let press grants open Elsa's API with the filter off** | Press users get in without the filter | It would reopen a closed gap: without the filter nothing limits a call to a press, so one press grant would reach **every** workflow and run of the tenant | Not advised. Switching the press filter on is the supported way, after [its checklist](/modules/newsroom/elsa-press-filter/#turning-things-on-and-off) |

If a view is missing that you expected, see
[Elsa's API and Studio](/reference/workflow-troubleshooting/#elsas-api-and-studio) and
[Decision tasks and the timeline](/reference/workflow-troubleshooting/#decision-tasks-and-the-timeline).
