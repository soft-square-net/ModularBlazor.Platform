---
title: Elsa
description: Elsa 3 integration in the dedicated workflow pool, including the chosen runtime-module strategy, tenant boundaries, authorization, and tradeoffs against a standalone Elsa Server.
sidebar:
  order: 1
---

:::note[Status]
The Elsa runtime module (repository `ModularBlazor.Module.Elsa`, module `elsa`) runs in the `workflow` pool. See [Current implementation](#current-implementation).

**Merged:** the whole of wave 5. Step 5-0 (playground and checks; PR #6), **E1** (workflows started from integration events; PR #7), **E2** (the default workflows `newsroom-post` and `newsroom-content`, handover and a dry run; PR #8), **E3** (the cutover: the old poller is gone; PR #9), and **`newsroom-post` version 2**, which leaves publishing to the desk (PR #10). See [Wave 5](#wave-5-plan).
:::

:::note[Content-type workflows: merged, switched off]
Since 2026-11-29 the module also has Ask user, the run timeline, an Elsa Studio host with Arabic, one engine per tenant,
the press filter, guarded run activities and two run workflows. See
[Added for content-type workflows](#added-for-content-type-workflows). The rest of this page describes the behaviour with
the new settings off.
:::

## Recommendation

Run Elsa in a **dedicated `workflow` pool**: separate WebApi processes that load only the trusted Elsa runtime module. Set `HotUnload = false`; upgrade by rolling the pool. This is the selected strategy. Treat Elsa as a workflow engine and timer coordinator, not as the owner of newsroom business data or authorization.

- The **identity service** authenticates people and issues a token for one tenant.
- The **WebApi host** resolves and verifies the tenant, then enforces permissions and scoped grants.
- The **Organization module** owns the unit tree (Org → Sector → Department → Section) and which categories each Section serves.
- The **shifts module** owns the shifts of each unit, rotas, check-in/check-out, the shift clock, and the grants produced by the rota between check-in and check-out.
- The **Contents module** owns Posts; the post kind is a DynamicFields root post field key (`post.news`, `post.article`, ...). Contents validates every Post state transition, assignment, edit, return, and publication.
- The **NewsRoom module** owns proposals and post projects; its `newsroom.project-approved.v1` event starts a workflow.
- **Elsa** coordinates durable steps and timers, then asks the owning module to perform a transition through an authenticated API or message.

```mermaid
flowchart LR
    User["Editor, Desk, Shift Manager"] -->|"login: subject + tenant"| Identity["OpenIddict Identity"]
    User -->|"bearer token"| Host["WebApi host: resolve tenant, validate token and grants"]
    Host --> Shifts["Shifts module: rota and shift grants"]
    Host --> Content["Contents module: Post state and policy checks"]
    Shifts -->|"rota and shift events"| Elsa["Dedicated workflow pool: Elsa module"]
    Content -->|"submission and Post events"| Elsa
    Elsa -->|"tenant-bound, idempotent command"| Host
    Host --> Shifts
    Host --> Content
    Elsa --> Store["Workflow store: tenant-aware, separate from content data"]
```

This keeps domain ownership clear and prevents a timer or an Elsa outage from becoming the security boundary. Access is granted only by the host after it checks the current tenant, current time window, and resource scope.

## Deployment decision: dedicated workflow pool

The selected deployment follows the original runtime-module strategy: Aspire starts a separate set of WebApi processes for the `workflow` pool, and those processes load only the trusted Elsa module. Do not load Elsa into the core, sales, or worker pools. Disable hot unload; publish an Elsa module upgrade by rolling the workflow replicas.

This is **process isolation from the other WebApi pools**, not an independent Elsa executable. Elsa runs inside the WebApi host process for each workflow replica, using the host's runtime-module loader and a private pipeline for the Elsa API/Studio endpoints. User requests and delayed operations still cross service boundaries to the content and shifts pools; the workflow pool does not reach into their in-memory services or databases.

### What this choice gives up versus a standalone Elsa Server

| Concern | Dedicated workflow pool with Elsa module — selected | Standalone Elsa Server project/process |
| --- | --- | --- |
| Process isolation | Isolated from core, sales, and worker processes because it has its own pool. | Also isolated. It does not add more pool-to-pool failure isolation than the selected design. |
| Deployment and versioning | Uses the WebApi host image, module contract, and release pipeline. `HotUnload = false` means module upgrades require rolling workflow-pool restarts. | Elsa host and WebApi can release and upgrade independently, with separate build and deployment pipelines. |
| Elsa hosting pipeline | Must fit Elsa hosted services and routes into the runtime module lifecycle and a private sub-pipeline. This is the main technical cost and needs an integration spike. | Uses Elsa's own ASP.NET Core host and native middleware/endpoint setup; no WebApi module sub-pipeline is needed. |
| Dependency/version coupling | Elsa packages share the workflow process's WebApi host dependency graph and must remain compatible with its .NET/ASP.NET Core and module contracts. Other pools are unaffected, but the workflow host and Elsa module are coupled. | Elsa dependencies and upgrade cadence are independent of WebApi host packages. |
| Infrastructure and operations | Reuses Aspire pool conventions, health/telemetry setup, tenant-aware host adapters, and the existing runtime-module deployment model. | Adds another application, image, configuration surface, deployment pipeline, health/telemetry setup, routing, and secret/service identity configuration. |
| Cross-process integration | Still required: Elsa calls the content/shifts APIs or uses messages because those modules live in other pools. | Also required, and applies to all WebApi interactions. |
| Scaling | Scale workflow replicas independently from API pools. | Also scales independently. |
| Tenant and authorization model | Same tenant-bound workflow records and host-checked commands described on this page. | No security shortcut: it needs the same tenant propagation, service identity, permission mapping, and host enforcement. |

**Accepted tradeoffs:** we give up an independently versioned Elsa host and Elsa's native top-level ASP.NET Core pipeline. In return, we keep the existing runtime-module packaging and deployment model, while retaining process isolation and independent scaling from the other pools. We do **not** accept mixing Elsa with the public API pools or allowing live unload.

Choose a standalone Elsa Server later only if the module-hosting spike shows the private pipeline or hosted-service lifecycle is unreliable, Elsa's dependencies cannot be kept compatible with the workflow host, or Elsa needs a release cadence independent of the WebApi host. The tenant, message, authorization, and domain-ownership contracts should stay the same either way.

## Current implementation

There are two architectures in the repository; do not conflate them.

| Area | State |
| --- | --- |
| `src/WebApi` runtime host (`ModularBlazor.Platform`) | Elsa 3.9 runs as the custom runtime module `elsa` (`WebApi.Modules.Elsa.Infrastructure`, a single project). |
| Old `src/api/ModularBlazor.Host` (obsolete `ModularBlazor` repo only) | Elsa is embedded as `ElsaHostModule`, with Finbuckle tenancy and the older permission adapter. Treat it as reference only. |

### What the `elsa` module does

| Piece | Implementation |
| --- | --- |
| Manifest | Id and route prefix `elsa`; `HotUnload = false`; permissions `workflow.view`, `workflow.design`, `workflow.run`; settings `Elsa:Schema` (`elsa`), `Elsa:RunMigrations` (`true`), and the `Elsa:Newsroom:*` settings (see [Settings](#newsroom-settings)). `Elsa:PollInterval`, `Elsa:HandoverLookback` and `Elsa:Newsroom:ProjectWorkflow` no longer exist: NewsRoom's bindings say which workflow runs |
| Hosting | Elsa runs in **its own service container** (`ElsaEngine`), because Elsa registers keyed services, which runtime modules do not support yet; the host lends it a fixed list of services. `IModulePipeline` runs Elsa's middleware and API (`UseEndpoints(e => e.MapWorkflowsApi())`) in a private pipeline behind `/api/elsa/{**path}`. Tenant activation enters the module's load context, so Elsa's EF migrations assembly is found |
| Persistence | Elsa workflow management and runtime stores on EF Core PostgreSQL, from `ConnectionStrings:elsa`, schema `elsa`; Elsa runs its own migrations. The event inbox uses schema `elsa_events` (PostgreSQL only) |
| Tenancy | The platform's tenant is pushed into Elsa for each request; no tenant means no request. Code outside a request goes in through `ElsaEngine.RunInTenantAsync`, which refuses an empty, unknown or inactive tenant (otherwise Elsa would silently store the instance under an empty tenant id). `ElsaPlatformTenantsProvider` lists active tenants from `ITenantDirectory` |
| Authorization | An anonymous request gets **401** from the module's middleware. `ElsaWorkflowPermissionMiddleware` maps Elsa API calls to host grants, and Elsa's own permissions pass only behind that check. `execute`, `dispatch`, `bulk-dispatch`, `events`, `bookmarks`, `resume` and `tasks` need `workflow.run`; other reads `workflow.view`; other writes `workflow.design`. The full table is in the repository's `src/README.md` |
| Events | Elsa subscribes through the platform inbox. `newsroom.project-approved.v1` and `project-binding-available.v1` start the **bound** workflow, one instance per tenant and project (a deterministic instance id); `project-reapproved.v1` starts it if the project has none, else wakes the waits; a kill cancels the project's workflows and sub-workflows, then unschedules its post. Other NewsRoom, Content and Shifts events wake waiting activities, which then read the current state |
| Which workflow | NewsRoom's bindings, per post kind and unit (`GET /api/newsroom/projects/{id}/workflow`), with an optional version. Without a binding nothing starts and NewsRoom reports a setup error; no default is assumed |
| Default workflows (E2) | `newsroom-post` and `newsroom-content`, in code, under the same id in every tenant. See [Default workflows](#default-workflows) |
| Activities | `SoftSquare.Newsroom.*`: RouteToUnit, EnsurePostInUnitCategories, WaitForRefiling, ProduceContents, FileContentInUnit, AssignInShift, WorkInShift, WaitForStage, Deadline, DeskReview, PublishPost, WaitForPublication, Notify. See [NewsRoom workflows](/modules/newsroom/workflows-and-assignment/#elsa-activities). A module that is down or refuses the service never faults the workflow: the activity logs a warning and tries again |
| Dry run (E2) | `POST /api/elsa/newsroom/dry-run { postId, unitId?, definitionId?, definitionVersion? }` (`workflow.design`) lists the steps a workflow would take with the post as things are now, with `problems`. It creates nothing and changes nothing |
| Replicas | Elsa's distributed runtime with PostgreSQL locks, deterministic instance ids, and a per-tenant sweep of overdue timers. It also works around Elsa 3.9.0: a cancel leaves bookmarks and takes no instance lock, timers outlive the disposed container, and a loop through a waiting activity could end a run early (the newsroom activities keep the mark Elsa loses) |
| No poller (E3) | The `NewsroomAutomationService` poller and every `/automation/*` call are gone. Content publishes its own due posts and hands reviews back to the queue; Shifts checks shifts out with its clock. Elsa never checks a shift out |

### Playground

The repository has its own Aspire playground: identity, gateway, Blazor client, PostgreSQL, RabbitMQ, a `core` pool
(Organization, Shifts, DynamicFields, Content) and the `workflow` pool (Elsa). `seed-grants.ps1` grants `elsa-workflows`
in `acme` and `globex`. Two checks run against it:

- `playground/check.ps1`: a tenant's workflow (write, wait for an event, write) runs and suspends; the other tenant cannot
  list, read, run, delete or resume it, and a token of one tenant with the other's tenant header gets 403; after every
  process and container restarts on the same volume, the event finishes the instance.
- Since Shifts refuses overlapping shifts of one unit, `check-newsroom.ps1` checks the first shift out once Content has returned the review, before it plans the next one (the administrator checks in to the next, so the same people are on duty). Its clean-up also checks out every open shift the administrator leads as `lead-editor`. Only these shift calls were run against a demo; the whole check was **not** run again.
- `playground/check-newsroom.ps1`: with `Module.NewsRoom` built, it approves a proposal with no binding (no workflow
  starts, NewsRoom reports the setup error, the dry run says why), binds the kind to `newsroom-post`, and follows the
  post through filing, its content's sub-workflow, a return by the desk and publication. A reviewer's approval publishes
  nothing, and neither does a schedule taken back: the desk publishes. It also kills a project (its sub-workflow is
  cancelled), and checks that Content publishes a due post by itself and that a kill unschedules a post.

The playground is not in the solution, and CI does not run it.

### Default workflows

| Definition id | What it does |
| --- | --- |
| `newsroom-post` **2** (latest) | Files the post in its Section (a post the Section cannot take waits for the moderator), produces its contents, runs the desk review (a returned post is produced again), then **waits until the desk publishes the post** in Content, now or on a schedule, and tells the author. It never publishes by itself |
| `newsroom-post` 1 | The same up to the desk review, then **publishes the approved post itself** (a refusal tells the author and goes back to the desk) |
| `newsroom-content` | Gives a content to the unit its kind is routed to, then has the people on shift there produce it until it is accepted |

- **Which version.** A binding without a version runs the latest published one, so after the upgrade to version 2 a
  reviewer's approval no longer publishes. Pin the binding to version 1 *before* upgrading to keep the old behaviour. A
  running instance stays on the version it started with.
- **Sub-workflows.** **Produce contents** starts one per content, also for contents added later. A content runs the
  definition bound to its content kind in the unit that produces it, else `newsroom-content`.
- **A schedule taken back is the desk's.** After an unschedule, `DeskReview` and `PublishPost` neither publish nor
  schedule the post until a reviewer approves it again (version 1 too).
- **A released version of a code workflow never changes.** A change is a new class with the next version, registered
  beside the old ones, because Elsa 3.9.0 resumes a suspended instance on whatever the code builds now.

### Before deploying

- Bind each post kind in NewsRoom (`/newsroom/admin/bindings`). Upgrade Content together with Elsa: Elsa needs a Content
  that publishes its own due posts, hands reviews back and has `POST /posts/{id}/unschedule`.
- Let only the engine sign in as `elsa-workflows`. Other connectors get
  [clients of their own](/backend/auth-implementation/#service-clients).
- Give `elsa-workflows`, **in each tenant**, these tenant-wide grants:

  | Permission | Used for |
  | --- | --- |
  | `content.unit.assign` | filing a post in its Section and a content in its unit; accepting and assigning where the workflow owns assignment; it also lets the service see posts |
  | `content.publish` | **Publish post** (version 1, or a `PublishAt`), and unscheduling the post of a killed project |
  | `shifts.view` | the running shifts and their rotas |
  | `newsroom.workflow` | reading projects and reporting their states; bindings, routing and workload |
  | `org.read` | finding a unit's managers when a deadline passes |
  | `dynamicfields.read` | Content's publish checks the post as the caller; without it, 503 |

  Earlier versions also needed `content.assign`, `content.transfer` and `shifts.manage`: revoke them. Keep
  `content.assign` only where Content's `WorkflowOwnsAssignment` is off and the workflow assigns contents.
- **Who assigns.** Turn on Content's `Content:Newsroom:WorkflowOwnsAssignment` and set `Elsa:Newsroom:ReviewerRole` (a
  shift role that grants `content.review`, such as `editor`) **together**. With only Content's setting on, NewsRoom posts
  get no reviewer; with only `ReviewerRole`, Content refuses the workflow's accept and assign.
- **The desk publishes** (version 2): give the desk's shift role `content.publish` and `content.return`; the desk also
  needs `dynamicfields.read`.

### Newsroom settings

| Setting | Default |
| --- | --- |
| `Elsa:Newsroom:ContentRole` (the shift role that produces contents) | `writer` |
| `Elsa:Newsroom:ManagerDelay` (time for the manager to assign a content by hand) | `00:05:00` |
| `Elsa:Newsroom:ReviewerRole` | empty |
| `Elsa:Newsroom:ReviewerDelay` | `00:05:00` |
| `Elsa:Newsroom:RecheckInterval` (a lost event delays a workflow at most this long) | `00:05:00` |
| `Elsa:Newsroom:SettleDelay`, `RetryDelay`, `TimerSweepInterval`, `TimerSweepGrace` | 2 s, 30 s, 1 min, 30 s |

### Secrets and settings

The module needs values that only the host decides. The runtime injects them from the host's own configuration into this
module's private settings, over anything in the module catalog:

| Key (environment variable) | What it is | Required |
| --- | --- | --- |
| `ConnectionStrings:elsa` (`ConnectionStrings__elsa`) | Elsa's database | yes |
| `Identity:ElsaClient:ClientId` (`Identity__ElsaClient__ClientId`) | The workflows' OAuth client | no: `elsa-workflows` |
| `Identity:ElsaClient:ClientSecret` (`Identity__ElsaClient__ClientSecret`) | Its secret, the same as the identity service's | yes |
| `Elsa:IdentityAuthority` (`Elsa__IdentityAuthority`) | The identity service's address. The module sends the client secret here for a token | yes |
| `Elsa:PlatformApiBaseUrl` (`Elsa__PlatformApiBaseUrl`) | The gateway's address. The module sends its token here | yes |
| `Workflows:Domains:{domain}:ClientId`, `…:ClientSecret` | The client of another [business domain](/backend/workflow-providers/#identities-per-domain), not the newsroom | only for such a domain; not read before step 5c |
| `Workflows:CatalogReader:ClientId`, `…:ClientSecret` | The client that reads the [provider catalog](/backend/workflow-providers/#the-catalog-reader) | only with such a domain; not read before step 5c |

Set them on **every host that runs `elsa`** (the workflow pool, or the one host of an all-in-one deployment), as
environment variables or in that host's configuration, then restart it. The two addresses must be absolute `http` or
`https` addresses. The Hybird AppHost sets all of them on the `workflow` pool, in the lab and in what `aspire publish`
generates: there the two addresses are the identity service's issuer and the gateway's URL.

**They are not module settings.** The addresses are host-controlled because the secret and the token go to them: an
address that could be edited through the module settings API could send either one somewhere else.

- `PUT /api/admin/modules/elsa/settings` never stores these keys. A blank one is left out, and so is an address equal to
  the one the answering host has, so a script that repeats the host's addresses keeps working. Anything else answers
  `400`, names the host key to set, and changes nothing. The two secrets (the client secret and the connection string)
  and the client id are refused without being compared. A pool without the two addresses, such as a core pool that does
  not run `elsa`, refuses any address.
- Every name under `Workflows:Domains` and `Workflows:CatalogReader` is the host's too: a value that is not blank
  answers `400`, even when it equals the host's. The module gets such a pair only when it is complete and, for a domain,
  when the host's [rules](/backend/workflow-providers/#identities-per-domain) give that client to the domain. A pair that
  is half set, or a client the domain may not use, is a setup error.
- A line saved before this check stays in the catalog and is not used. Remove it: until you do, a save that still has
  it with a value other than the host's is refused.

**Setup errors.** A pool that runs `elsa` writes what is wrong with its configuration into the module catalog: a required
key that is missing, an address that is not absolute `http` or `https`, or a saved setting that is not used. The **Host
modules** page shows them under **Setup errors** whichever pool answers, including the core pool, and the module's row
says *setup error*. The API has them in `setupProblems` of the module record, and the pool logs them as errors. No value
is shown. Activation still succeeds, because Elsa's own API works without these addresses; the newsroom workflows do
not. The report goes away once a restarted host is set up, or the module is deactivated. NewsRoom's own **setup error**
is only about a missing workflow binding, and does not show this. A project approved while Elsa was not set up may not
start after the fix: check it, and if it did not start, remove its post kind's binding and add it again.

In the Hybird lab the client secret is the Aspire parameter `elsa-client-secret`; set it once with user-secrets:

```bash
dotnet user-secrets set "Parameters:elsa-client-secret" "<dev-secret>" --project src/Aspire/Hybird
```

### Open issues

| Issue | Why it matters | Suggested fix |
| --- | --- | --- |
| Definition ids in a shared database | With one database for all tenants, Elsa's unique index on definition id and version has no tenant column. Since #21 the engine widens it to include the tenant at each start (not with `Elsa:RunMigrations=false`: then run the SQL in the module's README yourself) | Check the index at every Elsa upgrade: the module changes something Elsa owns. An engine per tenant (`Elsa:PerTenantDatabases`) avoids it |
| Elsa's own waiting activities in loops | A delay or an event activity reached by a backward connection can end a run as Finished without an error (Elsa 3.9.0). The newsroom activities are fixed; authored definitions are not | Test every loop of an authored definition twice |
| A run that was already waiting after a backward step before the upgrade | It has lost the mark and can still end early later | Not repaired; restart such projects by hand if they stop |
| Activations Elsa gives up on | Elsa swallows a tenant activation that fails (for example, the database drops mid-start) and does not repeat it. Since #21 only a cancelled start is handled | Restart the pool if a tenant's workflows answer errors after a failed start |
| Not run live | Two pool replicas, a second tenant with NewsRoom, a workflow waiting on its own schedule, posts scheduled before the upgrade | Add them to `check-newsroom.ps1` |
| The secret injection is hard-coded for the module id `elsa` in `ModuleRuntime` | Any other module that needs a host secret needs a host change, and any package that claims the id `elsa` receives these secrets | A manifest-declared list of required host keys, allowlisted per module id by the operator |
| Without `Elsa:PlatformApiBaseUrl` the module calls `http://localhost:5080` | On a host without the key, the workflows' token goes to whatever listens on that port | Module.Elsa: send nothing when the key is missing |
| Typed `HttpClient` held by a singleton hosted service | `HttpClient` handlers are never rotated, so DNS changes are missed | Use `IHttpClientFactory.CreateClient` per cycle |

Relevant code: `src/WebApi.Modules.Elsa.Infrastructure/ElsaModule.cs` and the module's `src/README.md` (activities, grants, upgrading) in `ModularBlazor.Module.Elsa`; `src/WebApi/WebApi/Modularity/ModuleRuntime.cs` (secret injection) and `src/Aspire/Hybird/AppHost.cs` (workflow pool) in `ModularBlazor.Platform`.

## Added for content-type workflows

All three new settings are off by default. Step by step: [Workflow changes](/backend/workflow-changes/).

| Piece | What it does | Merged in |
| --- | --- | --- |
| Whole-tenant check | A grant for one press or category no longer opens Elsa's API | #12 |
| Ask user | A [decision task](/backend/decision-tasks/) in My work; `decision_tasks` (migration `DecisionTasks`); `GET /api/elsa/decisions/{id}` and `.../answer`; a delivery sweeper. Tasks are also withdrawn when a cancelled run is saved as finished | #13 |
| Run timeline | `GET /api/elsa/runs/{runId}/timeline?record=`: step names, kinds, statuses and times only | #13 |
| Run viewer gate | An `elsa-viewer` token may call only the routes that draw a run | #13 |
| Studio host | `studio/ElsaStudio.Host`, outside the solution and bundle; Arabic and right to left | #13, #14 |
| One engine per tenant | `Elsa:PerTenantDatabases`; PostgreSQL only | #15 |
| Press labels and filter | `Elsa:PressFilter`; see [Workflow scopes](/backend/workflow-scopes/) | #15 |
| Shipped-only `system` reads for a press | Narrows the filter | #16 |
| Run activities and questions | The activities take no IDs; the engine's own run record supplies post and press. Asking and acting is one activity | #15 |
| Default run workflows | `newsroom-run-post`, `newsroom-run-content`, JSON files, read-only; migration `RunBindingsAndAuthorizations` | #15 |
| Test start | `Elsa:Newsroom:TestStart`, for trials | #15 |
| Exactly the chosen workflow | Runs the version NewsRoom chose, with the post's end time; refuses another press's, an unpublished or a missing version | #17 |
| Timeline details | The run timeline also gives due times, step kinds, step names and whether a diagram can be drawn, for the ContentDesigner [Workflow panel](/modules/content-designer/) | #19 |
| A press user must see the post | With the press filter on, a press user opens a post's run only if Content says, with the caller's own token, that they may see the post and that it stores that run; otherwise 404. Post runs are left out of press users' run lists. Fails closed when Content cannot be asked. Needs Platform #86 for the diagram viewer | #20 |
| A safe first start | The engine starts in the background; until it has started, Elsa's routes answer **503** and other work waits. A failed start shows as a fault of `ElsaEngineService`. In a shared database the definition index includes the tenant (see [Open issues](#open-issues)) | #21 |
| The real person in Ask user | An answer given while [acting as another member](/backend/impersonation/) records who really answered: `decision_tasks.AnsweredByActor` (migration `DecisionAnsweredByActor`), the output **Answered on behalf by**, the journal key `AnsweredByActor` and the log line. The answer stays the member's | #22 |
| Shared workflows are read-only | In a shared database (`Elsa:PerTenantDatabases=false`) no tenant can save, publish, retract, import over or delete a workflow written in code, or reuse its definition or row id: **403**, with the press filter on or off. Copy it under a new id instead. With an engine per tenant nothing changes | #23 |
| Answered Ask user fields fill a provider action | A provider action takes each input its schema declares, and the step does not write itself, from the field of the same name that the person answered in the Ask user step it carries out (a typed reason reaches the module as `input.reason`). A value written in the step wins; a required input may stay empty at publish when the named Ask step asks for that field; a required field the person left out refuses the command before sending. No contract change | #42 |
| Own service clients in the playground | The Organization connector, Shifts and ContentDesigner sign in as their own clients, not as `elsa-workflows` (Platform #90) | #24 |

**The API needs the workflow permission tenant-wide** (#12). A `workflow.view`, `workflow.design` or `workflow.run`
grant limited to a press or a category reaches nothing; with the press filter on, press holders pass only through the
filter's own rules ([Workflow scopes](/backend/workflow-scopes/)).

The run workflows need a Content with the step 3 and 4a changes. Upgrade Content first. The workflows written in code
described below stay registered and are not changed.

## Workflow admin pages

The module's client part adds a **Workflows** menu group (English and Arabic). Each page reads one route of the module and
shows only what that route lets the caller see; a caller without the right gets 404 and the page says there is nothing to
see.

| Page | Path | Right | Reads |
| --- | --- | --- | --- |
| **Workflows** | `/workflows` | `workflow.view`, tenant or press | `GET /api/elsa/definitions` |
| **Workflow runs** | `/workflows/runs` | `workflow.view`, tenant or press | `GET /api/elsa/runs` |
| **Pending decisions** | `/workflows/decisions` | `workflow.run`, whole tenant | `GET /api/elsa/decisions` |
| **Workflow providers** | `/workflows/providers` | `workflow.run`, whole tenant | `GET /api/elsa/providers` |
| **Workflow problems** | `/workflow-problems` | `workflow.run` | `GET /api/elsa/problems` |

- **Workflows** lists the latest version of each workflow the caller may see: name, press label, version, published or
  draft, and whether it ships with the module. A press's `workflow.view` reaches its own workflows and the shipped ones.
  Where the deployment serves Elsa Studio, **Open Elsa Studio** opens its workflow definitions in a new tab, on the
  gateway's address, with the signed-in tenant and the user's language.
- **Workflow runs** lists the tenant's **post** runs, newest first (content runs are not listed). Filters combine: the post
  project's state in NewsRoom, the run status (`running`, `waiting`, `completed`, `cancelled`, `faulted`) and a shift that
  is running now (the runs of posts in that shift's unit; left out where Shifts is not available to the caller). A project
  NewsRoom does not answer for has no state, and the page says so.
  `GET /api/elsa/runs?state=&status=&shiftId=&skip=&take=` answers `{ items, total, truncated, statesKnown }`, `take` at
  most 100. Only the newest 200 runs left by the shift and press filters are looked at; `truncated` says there were more.
- **Pending decisions** lists the open questions of [Ask user](/backend/decision-tasks/) steps: the question's title, the
  workflow, when it was asked and when it is due (overdue ones are marked and can be filtered). It says whom it waits for
  **by kind only** (a person, a unit, a permission, a record's approvers, or nobody): no user, unit or approver is named
  and no answer is shown. Answering stays with the assignee, in **My work**.
  `GET /api/elsa/decisions?overdue=&skip=&take=` answers `{ items, total }`, `take` at most 100.
- **Workflow providers** lists the listed, active [providers](/backend/workflow-providers/) (domain, module, version) and
  the problems with that listing.

## Tenant propagation and data isolation

There are two tenant contexts to handle:

1. **HTTP request:** the WebApi host resolves the tenant from its trusted request context and confirms it matches the signed token's `tenant` claim. Elsa API requests need equivalent authentication and tenant resolution.
2. **Delayed workflow execution:** there may be no original HTTP request. Persist the tenant ID with the workflow instance and its business identifiers. When Elsa resumes the workflow, validate that tenant against the platform directory and create an explicit tenant-bound service scope before executing the next step.

Do not trust a tenant ID supplied only in a message body or caller-controlled header. Authenticate the Elsa workload and constrain it to an explicit set of tenants or a tenant-bound service identity. Preserve the initiating user's ID for audit, but do not treat a stale user token as authority for a timer that fires later.

Use a dedicated Elsa workflow database and schema, separate from tenant content databases. It can live on the same PostgreSQL server as other platform databases. This tightens the original “own PostgreSQL schema” guidance by isolating Elsa's migrations and backups at the database boundary. A shared workflow database can serve the SaaS deployment if every Elsa persistence and auxiliary store is tenant-aware and that isolation is verified for the Elsa version in use. This also avoids coupling workflow persistence to the multiple database engines supported by tenant business data. Dedicated customer deployments can use their own Elsa database.

Elsa's multitenancy documentation explicitly distinguishes tenant resolution from storage isolation and calls out stores that may not apply tenant filtering. Verify every store used by Elsa and any custom activity before enabling a tenant. [Elsa multitenancy setup](https://docs.elsaworkflows.io/multitenancy/setup.md)

## Authentication and authorization

- Keep **OpenIddict Identity** as the only user identity authority. Do not create a second Elsa user database or copy press, category, or shift roles into Elsa.
- User tokens stay tenant-bound and contain stable identity claims such as `sub` and `tenant`. Press/category scopes and shift grants remain server-side and are checked by the host at request time.
- Authenticate the Elsa process as a workload. Its delayed commands must be tenant-bound, narrowly authorized, and auditable. The lab uses the confidential client `elsa-workflows` (client credentials, scope `api`); its tokens carry no tenant, so each call names the tenant with `X-Tenant` and the host checks the client's grants in that tenant.
- Protect Elsa's own management API separately with least-privilege workflow administration permissions. Elsa API permissions do not replace application permissions, and Elsa API permissions do not secure HTTP-triggered workflow routes. [Elsa authentication and authorization](https://docs.elsaworkflows.io/guides/authentication.md)
- Never use a broad `*` permission mapping for ordinary editors or Desk users. In the legacy host, `ElsaPermissionTransformation` gives generic workflow permissions based on a simple role check; that is too broad for the new scoped newsroom policy.

### Unit and category scope

Shift grants are written on the shift's Organization **unit**: `unit:{id}` for the unit and every ancestor (`UnitScopes.For(path)`), plus `category:{id}` for each category the unit serves. Contents authorizes a post against its `press:`, `category:` and `unit:` scopes, so both sides use the same scope names. A Section serves categories from any press; category ids are unique within the tenant. Tenant remains the outer boundary.

## Workflow boundaries

For the newsroom process:

- **Contents.** `AssignInShift` and `WorkInShift` give the shift manager `ManagerDelay` (five minutes) to assign a content by hand, then assign the least-loaded holder of the role checked in to a running shift of the unit. When the assignee's shift has ended, `WorkInShift` gives the content to someone on a running shift.
- **Reviews.** With [both assignment settings on](#before-deploying), `DeskReview` waits `ReviewerDelay` after a submission, then accepts the post and assigns the least-loaded checked-in holder of `ReviewerRole`, never the post's owner. With them off, people accept and assign.
- The shift module remains authoritative for the rota and checkout. Its own clock checks members out at end + grace (15 minutes by default) and ends the shift, so grants end even if Elsa is unavailable. Content then returns a review whose reviewer has had no `content.review` for `ReviewHandoverGrace` (10 minutes) to the queue, and the workflow assigns it again.
- A Desk user or Shift Manager can return work according to the active tenant/shift/category grants. The content module performs the return and records the state transition.
- Publishing, scheduled publication, edits after publication, and re-approval remain content-module rules. Any later edit cancels a pending publication schedule, keeps the current live version available, and sends the edited version back for Desk re-approval. Elsa can orchestrate a scheduled action, but cannot bypass the content module's authorization or state checks.

Every command must be **idempotent** and safe under retries and races. For example, an automatic assignment must not replace an assignment made by the manager seconds earlier. Use a transactional outbox for domain events sent to Elsa, and make the receiving side deduplicate them. Keep Post payloads out of workflow variables; store only identifiers and the minimum state needed to resume.

## Integration shape

1. Add a dedicated `workflow` pool to Aspire and load the trusted Elsa runtime module there only. Keep other modules out of that pool, disable hot unload, and upgrade it by rolling restart.
2. Give the module its own health checks, tenant-aware workflow persistence, and a private API sub-pipeline. Add a thin integration adapter for tenant-bearing events and authenticated, typed commands.
3. Include `TenantId`, shift/Post IDs, correlation/idempotency keys, workflow version, and initiating actor in durable workflow context.
4. Route every delayed action back through the owning shifts/content module API or command handler. The host rechecks tenant status, current grants, and domain state at execution time. Map narrowly scoped workflow design/run permissions into Elsa's API permission claims; never grant every newsroom user a wildcard Elsa permission.
5. Test tenant crossing, suspended tenants, checkout while a workflow is waiting, duplicate delivery, manager/automatic assignment races, and Elsa restart/replay before production.

## Wave 5 plan

Approved on 2026-11-28. Every step is merged.

| Step | Content |
| --- | --- |
| 5-0 | Platform preview.8 and a playground (PostgreSQL, RabbitMQ, the `workflow` pool, Organization, Shifts, DynamicFields and Content). Done when a trivial workflow runs for one tenant, survives a restart, and another tenant cannot see it. **Merged** (PR #6) |
| E1 | An integration-event subscriber that starts workflows and resumes bookmarks. Activities: route to unit, `EnsurePostInUnitCategories` (treats `*` as a match), assign in shift, wait for stage, deadline and escalate, Desk review, publish, notify. **Merged** (PR #7) |
| E2 | A default main workflow per post kind and a sub-workflow per content kind, in code in this module; handover to the next shift; a dry run that lists the steps without side effects. **Merged** (PR #8) |
| E3 | Cutover: remove the poller; a paired Content PR (#16) removes `/automation/*`, shift-based accept and assign, and `AssignedShiftId`. **Merged** (PR #9) |
| Desk publishes | `newsroom-post` 2: the desk publishes or schedules; an unscheduled post stays unpublished until it is approved again; the loop fix. **Merged** (PR #10) |

NewsRoom starts a workflow with the integration event `newsroom.project-approved.v1`, not a direct call, so a stopped workflow pool only delays work. Elsa stays on PostgreSQL only for wave 5. See [NewsRoom](/modules/newsroom/).

### Decision in one sentence

**Elsa owns orchestration and timers; the platform identity service owns users and tenant memberships; the WebApi host owns authorization; Shifts owns the rota; Contents owns Posts and their state.**
