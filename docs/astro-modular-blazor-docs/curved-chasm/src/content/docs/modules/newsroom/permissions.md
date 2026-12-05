---
title: NewsRoom permissions, roles and scopes
description: NewsRoom's five permissions (propose, moderate, projects, manage, workflow), who holds them (reporters, moderators, section heads, admins, the workflow service), the unit scopes they are checked on, the screens and routes that need them, and what NewsRoom users need from other modules.
sidebar:
  label: Permissions, roles and scopes
---

:::note[Source]
Read from `ModularBlazor.Module.NewsRoom` `main` (`e748aba`): `NewsRoomPermissions.cs`, `NewsRoomModule.cs`,
`ProposalAccess.cs`, `ProjectAccess.cs`, the endpoint classes, the client `ModuleInfo.cs` and `script/demo/AppHost.cs`.
:::

A grant is tenant-wide or on a unit (`unit:{id}`), which covers that unit and every unit below it. On `newsroom.manage`
a press scope (`press:{id}`) also counts, for that press's post workflows. The endpoints only require the permission in
some scope; the use cases check it on the proposal's or project's unit.

## The permissions

| Permission | Allows | Who needs it, and why | Checked when |
| --- | --- | --- | --- |
| `newsroom.propose` | Write, edit, delete and submit proposals in the units it is granted on and below | **Reporters / writers**, standing on their Section | `POST/PUT/DELETE /proposals`, `POST /proposals/{id}/submit`, `GET /proposals/mine`; reading their own proposals and the projects they became |
| `newsroom.moderate` | Approve, return and cancel submitted proposals; draft, fix and kill the post projects they became; choose a project's workflow | **Moderators** (planning desk), usually the `moderator` shift role on the unit | `GET /proposals/queue`, `POST /proposals/{id}/approve`, `/return`, `/cancel`; `POST /projects/{id}/draft`, `/fix`, `/kill`, `/workflow/choose`; `GET /post-workflows/choices` (or `.manage`), `GET /sections/suggestions`, `GET /workload` by unit (or `.manage`, `.workflow`) |
| `newsroom.projects` | Follow the post projects of the units it is granted on | **Section heads, editors** who track work; ContentDesigner's **service client** (publish gate) | `GET /projects`, `/projects/{id}`, `/projects/{id}/proposal`, `/projects/{id}/workflow`; `GET /access/mine` (what the caller may do; any NewsRoom permission) |
| `newsroom.manage` | Set up the newsroom: workflow bindings of its units; on a press, that press's post workflows and default; tenant-wide also every press's post workflows, the system default, routing rules and rebuilding the workload | **Newsroom admins** (managing editor) | `/bindings` (all), `/post-workflows` (all), `/routing-rules` (all), `POST /workload/reconcile`, `POST /projects/{id}/workflow/ask`; with `.workflow`: `GET /bindings/resolve`, `POST /routing/route`, `POST /workload/query` |
| `newsroom.workflow` | For the workflow service: read projects and proposals, report each project's state, ask which workflow, unit and workload apply | The workflow's **service client** (`elsa-workflows`), **tenant-wide** | `POST /projects/{id}/state` (only this one); reading projects and proposals; bindings resolve, routing, workload |

The live board topic admits any of `newsroom.moderate`, `.projects`, `.workflow`, `.manage`.

## Screens

| Menu entry | Route | Needs any of |
| --- | --- | --- |
| My proposals | `/newsroom/proposals` | `newsroom.propose` |
| Moderation queue, Moderation board | `/newsroom/queue`, `/newsroom/moderation-board` | `newsroom.moderate` |
| Post projects, Project board; the studio's **Workflow status** panel | `/newsroom/projects`, `/newsroom/project-board` | `newsroom.moderate`, `.projects`, `.workflow`, `.propose` |
| Post workflows, Workflow bindings, Routing rules | `/newsroom/admin/workflows`, `/bindings`, `/routing` | `newsroom.manage` |
| Workload | `/newsroom/admin/workload` | `newsroom.manage`, `.moderate`, `.workflow` |

## Roles

NewsRoom seeds no roles. In the newsroom setup ([tutorial 1](/tutorials/newsroom-setup/)):

| Role | Kind | NewsRoom permission |
| --- | --- | --- |
| Writer / reporter | standing on their units | `newsroom.propose` |
| `moderator` | shift role (or a `planning-desk` position) | `newsroom.moderate` |
| Managing editor | standing, tenant-wide | `newsroom.manage` |
| `elsa-workflows` | service client, tenant-wide | `newsroom.workflow` |
| `contentdesigner-service` | service client, tenant-wide | `newsroom.projects` |

## What NewsRoom users need from other modules

NewsRoom has no service client: it calls DynamicFields, Organization, Content and Shifts through the gateway
(`NewsRoom:ApiBaseUrl`) **with the caller's token**.

| Who | Needs | Why |
| --- | --- | --- |
| Reporters | `dynamicfields.read` | the proposal form and the post kinds come from DynamicFields |
| Moderators | `content.author` on the categories | approving a proposal makes the draft post in Content as the moderator |
| Everyone using unit pickers | `org.read` | Organization's units and people |
| The workflow | `newsroom.workflow` plus its Content, Shifts and Organization grants | see [Elsa](/modules/elsa/permissions/) |

The demo (`script/demo/AppHost.cs`) gives its accounts these as dev grants, along with `keywords.read`,
`storage.access` and the `workflow.*` permissions for the admin.
