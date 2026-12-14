---
title: Elsa permissions, roles and scopes
description: Elsa's three workflow permissions and how its API gate maps requests to them, the press filter, problems and decision tasks, the elsa-workflows service client and the grants it needs in each tenant, Elsa Studio's clients and the elsa.view scope.
sidebar:
  label: Permissions, roles and scopes
---

:::note[Source]
Read from `ModularBlazor.Module.Elsa` `main` (`1b780dc`): `ElsaModule.cs`, `ElsaWorkflowPermissionMiddleware.cs`,
`PressAccess.cs` (the four admin list routes were read later, at `97a464d`), `RunViewerRights.cs`, `ElsaViewerGate.cs`, `ProblemService.cs`, `DecisionEndpoints.cs`,
`Providers/ProviderSettings.cs`, `Newsroom/Platform/PlatformApi.cs`, `PublishChecks.cs`, the playground's `AppHost.cs`;
the identity service's `TokenIssuer.cs`.
:::

## The permissions

Elsa's own API (`/elsa/api/...`, `/workflows/...`) is checked by `ElsaWorkflowPermissionMiddleware` against the host's
tenant grants, not Elsa's user store. **Tenant-wide only**, unless the [press filter](/modules/newsroom/elsa-press-filter/)
is on: then a grant on `press:{id}` reaches that press's runs.

| Permission | Allows | Who needs it, and why | Checked when |
| --- | --- | --- | --- |
| `workflow.view` | View tenant workflows and executions | **Workflow admins and supervisors** who read definitions | Any read of definitions on Elsa's API; reading runs also accepts `workflow.run` |
| `workflow.design` | Design and publish tenant workflows | **Workflow designers** | Any change on Elsa's API; the newsroom **dry run** (`POST /newsroom/dry-run`) and **test start** (`POST /newsroom/test-start`, tenant-wide); the run viewer's activity-executions POST counts as a change without the filter |
| `workflow.run` | Start, resume and manage runs | **Workflow operators**; tenant-wide holders also manage **problems** | Instances and anything that starts or resumes a workflow (whatever the method); the **Workflow problems** page (`/workflow-problems`) and `GET/POST /problems...`, `/problem-contacts` |

The module's own [admin pages](/modules/elsa/#workflow-admin-pages) read four routes, which answer **404** to anyone
without the right:

| Route | Right |
| --- | --- |
| `GET /definitions`, `GET /runs` | `workflow.view` on the tenant, or on a press (only that press's workflows or runs; shipped workflows too in the definition list) |
| `GET /decisions`, `GET /providers` | `workflow.run` on the whole tenant |

A single decision task is **not** opened by `workflow.run`: `GET /decisions/{id}` and `POST /decisions/{id}/answer` need a
signed-in caller who is the task's assignee or holds its role on a running shift of its unit now
([Decision tasks](/backend/decision-tasks/)). A run's timeline (`GET /runs/{id}/timeline`) needs a signed-in caller who
may see the run (**to confirm**: the exact rule is in `RunTimeline.cs`).

Problem contacts named by a `workflow.run` holder see that a workflow exists, the record's reference and why it is
stuck; nothing of the record or the run.

## The workflow service client: `elsa-workflows`

The engine signs in with client credentials, scope `api` (`Identity:ElsaClient:ClientId`, default `elsa-workflows`).
Content accepts workflow commands only from `Content:Workflow:ServiceSubject`. Elsa's manifest declares **no**
`ServiceClient`, so give it, **in each tenant, tenant-wide**:

| Permission | Module | Why the workflow needs it |
| --- | --- | --- |
| `content.unit.assign` | Content | file posts and contents in their unit; accept and assign where the workflow owns assignment; see posts |
| `content.publish` | Content | **Publish post** and schedule; unschedule the post of a killed project |
| `shifts.view` | Shifts | the running shifts and their rotas |
| `newsroom.workflow` | NewsRoom | read projects, report their states; bindings, routing, workload |
| `org.read` | Organization | a unit's managers when a deadline passes |
| `dynamicfields.read` | DynamicFields | Content's publish checks run as the caller; without it, 503 |

Keep `content.assign` only where `WorkflowOwnsAssignment` is off and the workflow assigns contents. Earlier versions
needed `content.transfer` and `shifts.manage`: revoke them. Content describes `content.events` (the change feed) and
`content.pipeline` (publishing the pipeline) as "for workflow services"; the Elsa module's current code calls neither
route, so whether the engine needs them is **to confirm**.

When a publish check blocks, Elsa asks a person who holds `content.publish-override` on the post (the decider); Content
checks that person's grant, not the engine's.

## Other clients and scopes

| Client | Scope | Used for |
| --- | --- | --- |
| `elsa-studio` | `api` | Elsa Studio signed in as the user; the gate above applies |
| `elsa-viewer` | `elsa.view` (audience `modular-elsa-viewer`) | Elsa Studio's **run viewer**: for signed-in users only; reads a run on Elsa's API and nothing else. `elsa.view` and `api` are never in one token |
| `workflow-{domain}` | `api` | one identity per business domain (`Workflows:Domains:{domain}:ClientId`), granted the command permission of the domain's modules ([identities per domain](/backend/workflow-providers/#identities-per-domain)) |
| `workflow-catalog` | `api` | reads the provider catalog; no grant |

## Roles

Elsa seeds no roles. The playground gives each tenant admin (`acme-admin`, `globex-admin`) these dev grants:
`access.grants.manage`, `workflow.view`, `workflow.design`, `workflow.run`, `content.*`, `shifts.*`,
`dynamicfields.*`, `newsroom.*`. The service subject has no email, so `seed-grants.ps1` grants it through the API.

See also [Elsa diagram permissions](/modules/newsroom/elsa-diagram-permissions/) for each way of looking at a run.
