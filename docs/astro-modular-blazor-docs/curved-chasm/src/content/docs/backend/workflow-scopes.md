---
title: Workflow scopes and permissions
description: How workflow definitions are labelled with the scope that owns them (a press, or system), what scope admins and tenant admins may do in Elsa Studio, and how a run is bound to one record.
sidebar:
  order: 23
---

:::caution[Approved design: step 1 trial, then steps 2 and 4]
The scope filter is being tried in **step 1** (running now). Production code comes in **step 4**, which waits for its
phase plan to be approved. Part of the [Elsa Integrations](/backend/elsa-integrations/) design.

**Today:** Elsa has no labels. Anyone with `workflow.view` sees every definition in the tenant, and anyone with
`workflow.design` can change any of them.
:::

## Why a scope

The tenant is not enough. One tenant can run **several presses**, and each press's admin designs that press's
workflows. Per-tenant storage keeps tenants apart, but not the presses inside a tenant, so every definition carries the
label of the scope that owns it.

| Label | Who owns it | Example |
| --- | --- | --- |
| `system` | The module that shipped it, as a file in its module folder | The newsroom's default post workflow |
| A scope id | That scope's admins | A press id |

Other modules choose their own scope: a company, a branch, a department.

## Who may do what in Studio

| Action | Scope admin | Tenant admin |
| --- | --- | --- |
| List, read, export | Own scope, plus the `system` defaults | All |
| Create, import, publish, delete | Own scope | All |
| Change a `system` default | No: make a copy in the scope, which records its base | No: a default changes only with a new module version |
| Run, and see the instances and logs | Own scope's workflows | All |
| Relabel a definition | Refused | Refused |

The check stands in front of **the whole Elsa API**, and it fails closed: a route that is not on the allow list is
refused. So a new Elsa route is not reachable until someone lists it.

## Binding a run to a record

1. **The run starts** for a record, such as the post of an approved project, with an exact definition version.
2. **The engine records** the scope, the record and the version, and gives the owning module the run ID.
3. **The module stores the run ID on the record.** The binding is accepted once, and only for the record the run was
   started for.
4. **On every command, the module requires** the command's run ID to equal the stored one (for a part of the record, such
   as a content item, that part must belong to it), and the scope to match.

The engine attaches the run ID and the scope itself. A workflow author cannot set them as activity inputs.

## The three checks

| Check | Asked when | Passes if |
| --- | --- | --- |
| **Scope** | Studio and the Elsa API are used | The definition's label is the caller's scope (or `system` for reading), or the caller is a tenant admin |
| **Per task** | A decision task is answered | The caller is the assignee, or holds the role on a running shift of the unit now |
| **Per run** | A run is viewed | The caller may see the record, the run belongs to it, and the call is read-only |

Behind all three, the owning module checks **the deciding person's own permission** for what the decision leads to. See
[Workflows add no rights](/backend/elsa-integrations/#workflows-add-no-rights) and
[Decision tasks](/backend/decision-tasks/).

## Today's Elsa permissions

| Request | Permission |
| --- | --- |
| `/workflows/...`; `workflow-instances`, `events`, `bookmarks`, `resume`, `tasks` | `workflow.run` |
| `execute`, `dispatch`, `bulk-dispatch` | `workflow.run` |
| Any other `GET` or `HEAD` | `workflow.view` |
| Any other method | `workflow.design` |

The whole permission catalog is in [Roles and permissions](/reference/roles-and-permissions/).
