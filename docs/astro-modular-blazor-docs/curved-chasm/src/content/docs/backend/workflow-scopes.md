---
title: Workflow scopes and permissions
description: How workflow definitions are labelled with the scope that owns them (a press, or system), what scope admins and tenant admins may do in Elsa Studio, and how a run is bound to one record.
sidebar:
  order: 23
---

:::note[Built in step 4a, off by default]
The press filter is merged in Module.Elsa behind `Elsa:PressFilter`. Part of the
[Elsa Integrations](/backend/elsa-integrations/) design.

**With the filter off (default):** Elsa's API needs `workflow.view`, `workflow.design` or `workflow.run` **for the whole
tenant**. A grant for one press or category opens nothing.
:::

## Why a scope

The tenant is not enough. One tenant can run **several presses**, and each press's admin designs that press's
workflows. Per-tenant storage keeps tenants apart, but not the presses inside a tenant, so every definition carries the
label of the scope that owns it.

| Label | Who owns it | Example |
| --- | --- | --- |
| `system` | The whole tenant. It covers the workflows shipped with the module **and** the tenant's own ones. A definition with **no label** counts as `system` | The default `newsroom-run-post` |
| A scope ID | That scope's admins | A press ID |

A definition keeps the label it was made with. The label is the `softsquare.press` custom property. Without it, a
whole-tenant author gets `system`, an author of exactly one press gets that press, and an author of several must give it.
**Every run also has its own press:** the press of its post. A run's label is that press, else its definition's label.

Other modules will choose their own scope: a company, a branch, a department.

## Who may do what, with the filter on

| Action | Press holder | Whole-tenant holder |
| --- | --- | --- |
| List, read, export definitions | Its press's, and the **shipped** `system` ones (Module.Elsa #16) | All |
| Create, import, publish, delete | Its press's | All |
| Change a shipped default | No: copy it | No: a default changes only with a new module version |
| Run a definition | Its press's | All |
| See runs, instances and logs | Runs of its press, also of `system` workflows. A `system` run with no post stays hidden | All |
| Relabel a definition | Refused | Refused |

A press needs the matching right: reading takes `workflow.view` (runs also `workflow.run`), changing takes
`workflow.design`, running takes `workflow.run`.

The check stands in front of **the whole Elsa API**, and it fails closed: a route that is not on its list is refused for
everyone, tenant admins included. What a caller may not read answers 404; what they may read but not change answers 403.

**What a press's author may use:** the newsroom run activities and run questions, and Elsa's flow and timing steps.
Everything else is refused: the generic Ask user, the older newsroom activities, starting other workflows, publishing
events and tasks. Web request activities are refused for every author while the filter is on. The full list is in the
module's `docs/content-workflows.md`.

**Known limits:** a press workflow's `Event` hears tenant-wide event names; the activity catalog is the same for
everyone; a check for a unique name tells whether a name is taken; a press user reads its press's runs with no check
that they may see the post.

## Who gains and who loses

With the filter **off**, nobody gains or loses a right in Elsa's API. With it **on**:

- Whole-tenant `workflow.view` holders also read runs: the instance list, instances, journals, variables and execution
  state (these needed `workflow.run`), and the activity execution report (it needed `workflow.design`).
- Whole-tenant `workflow.run` holders also read activity executions, their summaries and report (these needed
  `workflow.view` or `workflow.design`).
- Press holders gain the access above; before, they had none. Grants for a press that already exist start working.
- A call also needs the right that fits its route: `workflow.design` alone can no longer export a definition.
- Someone without the needed whole-tenant right who holds a workflow right for a press is treated as a press holder for
  that call.

:::caution
The extra access of **whole-tenant** holders was reported after step 4a. No approval of it is recorded. Get one before
switching the filter on.
:::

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

## Elsa permissions by request

| Request | Permission |
| --- | --- |
| `/workflows/...`; `workflow-instances`, `events`, `bookmarks`, `resume`, `tasks` | `workflow.run` |
| `execute`, `dispatch`, `bulk-dispatch` | `workflow.run` |
| Any other `GET` or `HEAD` | `workflow.view` |
| Any other method | `workflow.design` |

With the filter on, the routes that only read runs take `workflow.view` **or** `workflow.run`, and HTTP workflow
triggers (`/workflows/...`) are not mounted. The whole permission catalog is in
[Roles and permissions](/reference/roles-and-permissions/).
