---
title: "Elsa press filter: on vs off, and the post check"
description: What each kind of user sees and can do in Elsa's definitions, runs, Studio and API with the press filter off and on, and the check that a press user may see a post before Elsa shows its run.
sidebar:
  order: 5
---

:::note[State on 2026-11-30]
- **The press filter** is merged (Module.Elsa #15 and #16), behind `Elsa:PressFilter`. It is **off by default**.
- **The post check** was approved and built on 2026-11-30. It is part of the filter, and needs a Module.Elsa build that
  has it and a platform host with the [viewer-token rule](#the-viewers-token).
:::

Related pages: [Elsa diagram permissions](/modules/newsroom/elsa-diagram-permissions/),
[Elsa Integrations](/backend/elsa-integrations/), [Workflow scopes and permissions](/backend/workflow-scopes/) and
[Workflow troubleshooting](/reference/workflow-troubleshooting/).

## Words used here

| Word | Means |
| --- | --- |
| Tenant-wide right | `workflow.view`, `workflow.design` or `workflow.run` granted for the whole tenant |
| Press right | The same right granted for `press:{id}` |
| Label | The owner of a definition: a press, or `system` (also when it has none). It is the `softsquare.press` property |
| Run's press | The press of the run's post, stored by the engine when the run starts. Without one, a run takes its definition's label |
| Shipped | A `system` workflow that comes with the module, such as `newsroom-run-post` |

A grant for a category or a section opens nothing in Elsa's API, with the filter off or on. No role and no tenant
membership gives a `workflow.*` right by itself: see [who gets which by default](/modules/newsroom/elsa-diagram-permissions/#who-gets-which-by-default).

## By kind of user

| User | Filter **off** (default) | Filter **on** |
| --- | --- | --- |
| No workflow right | Nothing in Elsa's API (403) | The same |
| Category or section grant only | Nothing (403) | The same |
| Press right only | Nothing (403), whatever the press | Limited to that press. See [the next table](#a-press-user-with-the-filter-on) |
| Tenant-wide rights | Every definition and run, by the [method rule](#tenant-wide-rights) | Every definition and run, on listed routes only. Reading runs gets wider |

## Definitions, runs, Studio and the API

### Tenant-wide rights

| What | Right needed, filter off | Right needed, filter on |
| --- | --- | --- |
| List and read definitions | `view` | `view` |
| Create, save, publish, delete definitions | `design` | `design` |
| Run a definition (`execute`, `dispatch`) | `run` | `run` |
| Change a shipped workflow | Shipped workflows are imported as read-only | Refused with 403 for everyone |
| List runs; read a run, its journal, variables and execution state | `run` | `view` **or** `run` |
| Read activity executions and their summaries (`GET`) | `view` | `view` **or** `run` |
| The activity execution report (`POST activity-executions/report`) | `design` | `view` **or** `run` |
| Export a run | `run` | `run` **and** `view` |
| Delete one run (`DELETE workflow-instances/{id}`) | `run` | `run` |
| Cancel runs, or delete them in bulk (the `cancel/...` and `bulk-actions/...` routes) | `design` | `design` **and** `run` |
| Send an event, resume a bookmark, complete a task | `run` | `run` |
| Web request activities | Available | Removed for every author. Saved definitions that use them stop running |
| Routes the filter does not list, such as importing a zip or running a single activity | Available by the method rule | Refused for everyone, tenant admins too |
| HTTP workflow triggers (`/workflows/...`) | `run` | Not mounted |

**The method rule (filter off).** Calls on `workflow-instances`, `events`, `bookmarks`, `resume`, `tasks`, `execute` and
`dispatch` need `run`. Any other `GET` or `HEAD` needs `view`. Any other method needs `design`, including a `POST` that
only reads.

:::caution
With the filter on, tenant-wide `view` and `run` holders read **more** of runs than before. This was reported after step
4a, and **no approval of it is recorded**.
:::

### A press user, with the filter on

With the filter off a press user gets nothing, so this table is the filter-on side only. "Own" means labelled with a
press the user holds the right for.

| What | With which press right | What they get |
| --- | --- | --- |
| List, read, export definitions | `view` | Own definitions and the **shipped** `system` ones. The tenant's own `system` definitions, definitions without a label and other presses' answer 404 |
| Create, import, publish, delete | `design` | Own definitions only. A `system` one answers 403 if they can read it, else 404 |
| Run a definition | `run` | Own definitions only. `POST` only; only the input and the version choice are taken |
| List and read runs, journals, variables, execution state, activity executions | `view` or `run` | Runs whose **run's press** is theirs, also runs of `system` workflows for their posts. **A post's run only if they may see the post**, and it is [not listed](#the-post-access-check). A `system` run with no post is hidden. Totals count only what they see |
| Cancel, delete or export runs; send events; resume bookmarks; complete tasks | none | Refused: these reach the whole tenant |
| Activities they may author | | Only the newsroom run activities, the run questions, and Elsa's flow and timing steps. **A definition labelled for a press keeps to this list even when a tenant-wide holder edits it** |

Two cases that surprise people:

- **Mixed rights.** If a user lacks the needed right for the whole tenant but holds any workflow right for a press, the
  call is treated as a press user's call: their other tenant-wide rights do not count in it.
- **`run` without `view`.** Such a press user reads their runs but not the definitions behind them, so Elsa's viewer
  cannot draw them.

### Studio

| | Filter off | Filter on |
| --- | --- | --- |
| Tenant-wide user | Studio works as far as their rights go (see the method rule). Opening a run's diagram needs `view`, `run` and `design` | Diagrams of runs need less: see [the run viewer](/modules/newsroom/elsa-diagram-permissions/#elsas-run-viewer-the-diagram) |
| Press user | Studio may open, but Elsa's API answers 403 to everything | The definitions and runs lists show their press only, and the runs list has no post runs (see the tables above) |
| The run viewer's token (`elsa-viewer`) | Reads only the routes that draw a run, and only with the user's own rights | The same, plus the filter's press limits |

Studio's address and sign-in do not change with the filter. The filter stands in front of Elsa's API only.

### What the filter does not change

- The **run timeline** and the **Workflow panel**: they follow who may see the post.
- **Decision tasks** and My work: they follow the assignee, or the role holder on a running shift.
- What **Content** and **NewsRoom** check, including NewsRoom's choice of workflows per press, and which definitions a
  post run may start with (`system` or the post's own press).
- Labels: definitions keep their labels with the filter off, and switching it off changes no data.

## The post access check

With the filter on, a press right alone opens **no post's run**. For a press user's read of a run that is bound to a
post, Elsa asks Content, with the caller's own token, whether the caller may see the post and whether the post stores
that run:

```http
GET /api/content/run-records/post/{id}/runs/{runId}
```

Only a 204 opens the run; everything else answers 404. The rules are in
[A press and a post's run](/backend/workflow-scopes/#a-press-and-a-posts-run).

- It **only narrows**: a press user needs the press right **and** the right to see the post. Seeing a post gives nothing
  in Elsa without a workflow right. Tenant-wide users are not asked.
- Post runs are **left out** of press users' Elsa run lists and totals. A press user opens one from the post's Workflow
  panel.

### The viewer's token

The run viewer's token (`modular-elsa-viewer`) is accepted on Elsa's API and, besides, on `GET` of the run check above
**and nowhere else in Content**. The platform's rule names that method and every part of the path. Tests refuse every
other method, longer, shorter and look-alike paths. Without this rule a press user's diagram of a post's run does not
open.

### What it closes, and what it does not

| Closes | Does not close |
| --- | --- |
| A press user reading, through Elsa's API or viewer, the run of a post in their press that Content does not show them | Anything for tenant-wide users |
| | Runs bound to no post: see [below](#runs-with-no-post) |
| | Reading definitions |
| | The viewer is still not limited to one run: it reads every run that passes both checks |

### What a passing user reads

The check decides **whether** a run opens, not what of it. On a live post run, after one answer, a press user who passed
could read through Elsa's API what the Workflow panel leaves out:

- the answer to a step's question, and the account id of who gave it;
- the due times the run keeps, and which alerts it already sent, as a code and a count;
- internal ids: the question's task, the NewsRoom project (also without access to that project), the post and the unit;
- the whole workflow definition and the path the run took.

Content's own post, which the same user may read, already shows who handed it in and when. The code also stores a
send-back reason in the post's history. **Not seen on a live run, only in the code:** the lock-holder steps keep the
holder's account id and shift id, and the run's log can keep Content's reason for refusing a command.

### Runs with no post

Only a post's run (and a content's run under it) is bound to a post. Runs of the older project workflows, and older
content runs started on their own, have no binding: they keep their definition's label. A `system` one stays hidden from
press users. One of a press's own definition is read **on the press right alone**, without asking Content. Definitions
saved with the filter off could hold older newsroom activities whose input names a project, a post or a unit. Such
definitions and their runs have **not** been looked for in any real data. Look before switching the filter on.

### What it costs

Measured on one development machine, with one post and one open viewer, so treat the numbers as a first idea only:

- one read of a run took about 18 ms for a press user and 10 ms for a tenant-wide user (median of 20);
- Content's answer itself took about 6 ms (median) and 14 ms (95th percentile) over about 260 calls;
- an open viewer keeps polling: Content was asked about three times a second for it;
- with Content unreachable, a press user got 404 after about 4 seconds. A call waits 10 seconds at most.

Nothing is cached, so ended access closes the run at the next call. It **fails closed**: if Content cannot be reached, or
`Runs:RecordCheckBaseUrl` (or `Lookups:RemoteBaseUrl`) is not set, press users see no post run. A press user also does
not see a run that the post does not store, for example before filing succeeds, or an extra run of the same post.

## Turning things on and off

**The post check has no switch of its own**: it works whenever the press filter is on.

**The press filter** is the module setting `Elsa:PressFilter` (default `false`). A module does not read a plain
environment variable such as `Elsa__PressFilter`. Use one of these, the same on every host of the pool, then **restart
the pool that runs Elsa**:

| Way | How |
| --- | --- |
| Saved module setting | `PUT /api/admin/modules/elsa/settings`, or the module admin page. The request **replaces the whole set**, so send every setting |
| Host override | The environment variable `Modules__Settings__elsa__Elsa__PressFilter=true` |

To switch it off, set `false` (or remove the override) and restart. Press users lose their access; no data changes.

:::caution[Before switching it on in production]
It is **not ready for production** yet:

- it needs a Module.Elsa build and a platform host that have the [post check](#the-post-access-check);
- look for [runs with no post](#runs-with-no-post) of press-labelled definitions;
- the extra access of tenant-wide `view` and `run` holders has no recorded approval;
- saved definitions with web request activities stop running, so find them first;
- every existing workflow grant for a single press starts working at once, so list them first;
- use a Module.Elsa build with #16, or press users also see the tenant's own `system` workflows.

See [How to change these choices](/backend/workflow-settings/#the-press-filter).
:::

If something is refused that you expected to work, see
[Elsa's API and Studio](/reference/workflow-troubleshooting/#elsas-api-and-studio).
