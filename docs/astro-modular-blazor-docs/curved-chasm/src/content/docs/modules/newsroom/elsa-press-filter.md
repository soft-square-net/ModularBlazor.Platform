---
title: "Elsa press filter: on vs off, and the post check"
description: What each kind of user sees and can do in Elsa's definitions, runs, Studio and API with the press filter off and on, and the still undecided question of whether Elsa should also check that a press user may see the post.
sidebar:
  order: 5
---

:::note[State on 2026-11-30]
- **The press filter** is merged (Module.Elsa #15 and #16), behind `Elsa:PressFilter`. It is **off by default**.
- **The post check** is **not decided and not built**.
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
| List and read runs, journals, variables, execution state, activity executions | `view` or `run` | Runs whose **run's press** is theirs, also runs of `system` workflows for their posts. A `system` run with no post is hidden. Totals count only what they see |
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
| Press user | Studio may open, but Elsa's API answers 403 to everything | The definitions and runs lists show their press only (see the tables above) |
| The run viewer's token (`elsa-viewer`) | Reads only the routes that draw a run, and only with the user's own rights | The same, plus the filter's press limits |

Studio's address and sign-in do not change with the filter. The filter stands in front of Elsa's API only.

### What the filter does not change

- The **run timeline** and the **Workflow panel**: they follow who may see the post.
- **Decision tasks** and My work: they follow the assignee, or the role holder on a running shift.
- What **Content** and **NewsRoom** check, including NewsRoom's choice of workflows per press, and which definitions a
  post run may start with (`system` or the post's own press).
- Labels: definitions keep their labels with the filter off, and switching it off changes no data.

## The post access check

**The question:** with the filter on, should Elsa also check that a press user **may see the post** before it shows that
post's run?

**Today:** no. A press `workflow.view` or `workflow.run` right reaches **every** run of that press through Elsa's API.
Content may not show the same user some of those posts: Content shows a post to its owner, its assignee and holders of a
Content right that sees posts in its press, categories or unit. A workflow grant is not a Content grant. A run holds
variables, activity inputs and outputs and a journal. Whether it holds more than the post's own pages show has **not
been checked**.

### The options

| Option | What it means |
| --- | --- |
| **(a) Elsa asks the record's module** | Described below |
| **(b) Accept and document** | A press right covers all of that press's runs. No code change |
| **(c) Keep the filter off** | Press users stay out of Elsa's API. This is today's default |

### What option (a) would do, and where

It would run **in Module.Elsa's press filter**, in the one place every read of a single run goes through
(`ElsaPressFilter.AllowInstanceAsync`). For a **press user's** read of a run that is bound to a post, Elsa would ask
Content, through the platform's `IRunRecordAccess`, whether the caller may see `content:post:{id}` and whether the post's
stored run is the run's root run:

```http
GET /api/content/run-records/post/{id}/runs/{runId}
```

The check would **only narrow**: a press user would need the press right **and** the right to see the post. Tenant-wide
users would not be asked.

Two points were settled with the user on 2026-11-30, **as design only**:

- **Lists:** post runs would be **left out** of press users' Elsa run lists and totals. A press user would open such a
  run from the post's Workflow panel. This is a choice about the design, not a go-ahead to build, and it does not approve
  option (a) as a whole.
- **The viewer's token:** Elsa asks Content with the caller's own token, and the run viewer's token
  (`modular-elsa-viewer`) is accepted on Elsa's API only. Without a change, every press user's viewer would be refused
  on post runs. The approved design change is to accept that token on Content's run check **and nowhere else in
  Content**. The platform's rule today matches a path prefix and not a method, so a build must hold it to that method
  and exact path pattern, with tests that every other Content request still refuses the token.

### What it would close, and what it would not

| Closes | Does not close |
| --- | --- |
| A press user reading, through Elsa's API or viewer, the run of a post in their press that Content does not show them | Anything for tenant-wide users |
| | Runs bound to no post, and what such runs carry. Runs made before the filter was switched on without a binding have not been looked at |
| | Reading definitions |
| | The viewer is still not limited to one run: it reads every run that passes both checks |

### What it would cost

- **A call to Content on each read of a single run** by a press user. The viewer polls while it is open. The cost per
  viewer call has **not been measured**.
- **Press users lose post runs from run lists and totals.**
- **Press users lose post runs that Content does not know yet:** Content says no for a run that is not stored on the
  post, for example before filing succeeds, or for an extra run.
- **It fails closed:** if Content cannot be reached, or `Runs:RecordCheckBaseUrl` (or `Lookups:RemoteBaseUrl`) is not
  set, press users see no post run.
- **A platform change** for the viewer's token, which widens where that token is accepted by one route.
- Whether Content needs anything else to accept that token has **not been tested**.

:::note[State: undecided]
Option (a) is **not approved as a whole and not built**. Nothing of it is in Module.Elsa #19, ContentDesigner #20 or
Platform #84. The analysis comes from reading the code; nothing was tested. One of (a), (b) or (c) needs a decision
**before the press filter is switched on**.
:::

## Turning things on and off

**The post check has no switch**, because it does not exist yet.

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

- the post check question above is undecided;
- the extra access of tenant-wide `view` and `run` holders has no recorded approval;
- saved definitions with web request activities stop running, so find them first;
- every existing workflow grant for a single press starts working at once, so list them first;
- use a Module.Elsa build with #16, or press users also see the tenant's own `system` workflows.

See [How to change these choices](/backend/workflow-settings/#the-press-filter).
:::

If something is refused that you expected to work, see
[Elsa's API and Studio](/reference/workflow-troubleshooting/#elsas-api-and-studio).
