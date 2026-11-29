---
title: Elsa Integrations
description: The rules every business module follows when it runs its process on Elsa 3. Elsa decides the process and the module keeps the record. The rules cover Elsa Studio as the designer, per-tenant workflow storage, decision tasks, scopes, locks, deadlines and viewing a run.
sidebar:
  order: 21
---

:::caution[Approved design, not shipped]
The user approved this design on **2026-11-29**. Nothing on this page is current behaviour unless it says **Today**.

- **Step 1, the trial, is running now.** It tries per-tenant Elsa storage, Elsa Studio in a Studio tab, the scope filter
  and a read-only run viewer. Its pull requests are drafts that will not be merged.
- **Step 2 is built and not released yet:** Ask user, the decision dialog, the permissions per task and per run, and
  Studio hosting. It needs the platform release after `1.0.0-preview.10` and a Module.Elsa built on it.
- **Steps 3 to 5 are not built.**

Where today's code differs, the page says what it does today. The current module is described on the
[Elsa module page](/modules/elsa/).
:::

Elsa is the platform's **workflow engine for every business module**, not only the newsroom. The same rules will apply
to ERP, CRM, HR and finance modules later. The [newsroom](/modules/newsroom/content-type-workflows/) is the first module
to use them.

## Elsa decides, the module records

```mermaid
flowchart LR
    Studio["Elsa Studio<br/>(Studio tab)"] -->|"designs and publishes"| Elsa["Elsa 3<br/>(tenant module)"]
    Elsa -->|"Ask user"| Task["Decision task<br/>My work + dialog"]
    Task -->|"answer"| Elsa
    Elsa -->|"command with its run ID"| Module["Owning module<br/>(Content, HR, ...)"]
    Module -->|"checks run, scope,<br/>data rules, the decider's rights"| Record[("The record<br/>state, data, lock")]
    Module -->|"events"| Elsa
```

| Elsa 3 owns the **process** | The owning module keeps the **record** |
| --- | --- |
| Which transitions exist, and in what order | The stored current state, which stays searchable and does not depend on Elsa |
| Routing and assignment | Its data rules and validation (required values, DynamicFields) |
| Deadlines, reminders and escalation | Locks |
| Decisions (approve, return, choose) | Permissions, which stay with the Platform's grants |
| Scheduled actions | |
| When to notify (the live hub delivers the notifications) | |

- **A record's state changes only through commands from its workflow run.** The module still validates every command.
- **A record without a run keeps today's manual rules.** A module may still have records that no workflow runs.
- **If Elsa is down, state does not change.** The only exception: people who may take a published item down by hand
  today can still do so.

**Today:** the module decides. Content validates every transition itself, and Elsa's activities call the same Content
endpoints a person would call. See [Elsa](/modules/elsa/).

## Elsa Studio is the designer

- Workflows are designed in **Elsa Studio**, not in an editor of our own. Studio opens as a **document tab in the
  Studio**, with the platform's sign-in (no second password) and the tab's tenant.
- Who sees which definitions in Studio is set by [scopes](/backend/workflow-scopes/).
- **Today:** Elsa's API is hosted at `/api/elsa`, and no Studio app is hosted.
- **Step 2:** Module.Elsa has a Studio app (`studio/ElsaStudio.Host`) that a deployment publishes itself. The Aspire app
  host serves it through the gateway under `/studio/elsa/` when `Studio:Elsa:Address` is set. Only then does the
  identity service register Studio's two sign-in clients. Opening it as a Studio tab is not built yet, and neither are
  Studio's Arabic labels and right-to-left layout, which are separate work.

## Where workflows live

- **One `elsa` schema in each tenant's database,** PostgreSQL first. Elsa runs as a tenant module, so tenants are
  isolated, and the same definition id can exist in every tenant without a clash. A tenant on another database engine
  sees a clear setup problem for Elsa.
- **Default workflows are files.** Each module ships its default workflows as **versioned definition files in its module
  folder**, and they load when the module loads.
  - A released version never changes. A change is a new version.
  - Old versions stay for the runs that started on them.
  - A scope's own copy records the default it was based on.
- **Moving to per-tenant storage drains first.** New approvals stop, and the running workflows finish or are killed
  before the upgrade. Only if a live deployment cannot drain does the old central store run beside the new ones until it
  is empty.
- **Today:** one database for all tenants (`ConnectionStrings:elsa`, schema `elsa`). Definition ids are unique across
  tenants, so creating one with an id that another tenant uses fails. The default workflows are registered in code.

## Decision tasks (Ask user)

A generic **Ask user** activity asks a person to decide. It has a title, a message, the choices and, optionally, fields
in DynamicFields' JSON Schema format.

- The activity creates a task in [My work](/backend/my-work/) and notifies the person through the
  [live hub](/backend/live-updates/).
- The task opens a MudTail dialog, in English and Arabic.
- The answer resumes the workflow down the chosen branch. Only one answer counts.
- **The permission is checked per task:** the caller must be the assignee, or hold the role on a running shift of that
  unit now. The tenant-wide `workflow.run` permission is not used for answering.

The details for module authors are in [Decision tasks](/backend/decision-tasks/).

## Labels and scope

- **Each workflow version is labelled with the scope that owns it.** For the newsroom, the scope is the press, or
  **system** for the defaults.
- **Scope admins see and edit only their own definitions** in Studio, and tenant admins see all of them.
- **The filter is required inside a tenant.** One tenant can hold several scopes (several presses), and per-tenant
  storage does not separate them.

## A run stays on its own record

- **When a run starts,** it records its scope, its record and the exact workflow version. It gives the module its
  **run ID**, which the module stores on the record. The binding is made once, for the record the run was started for.
- **On every command,** the module checks that the command comes from the run ID stored on that record and stays in the
  same scope.
  - The engine attaches the run ID and the scope itself. They are never inputs a workflow author can set.
  - A scope check alone is not enough, because it would let a run reach any record of the same scope.

## Workflows add no rights

- **A command that follows a decision** is checked against the permissions of the **person who decided**, as if they
  had made the call themselves.
  - An answer to a decision task grants nothing by itself.
  - A scheduled action uses the rights of whoever scheduled it, checked when it was scheduled.
- **Editing a workflow cannot grant rights.** A scope admin can change the order and routing of a process, but not who
  may approve or publish.
- **The shared service account cannot widen anyone's rights.** Commands with no person behind them are limited to a
  short list: filing, assigning and reporting progress.
- **Custom workflows may not call outside web addresses.** The web request activities are removed, and definitions that
  use them are refused. This is the default; the question is still open (see [Open questions](#open-questions)).

## Deadlines

- Deadlines come from configuration on the owning scope and unit. A record's whole process has an end time, and no
  deadline is later than it.
- **When a deadline expires, people are alerted, and nothing else happens.** Nothing is reassigned, cancelled or
  published automatically. The escalation timers are part of the workflow and can be edited in Studio.

## Locks

- **Opening a task locks the item it works on,** for the person who holds the task. Another person viewing the item does
  not lock it.
- **The module enforces the lock** in the same save as the change.
  - While the item is locked, edits, assignments and stage actions by anyone else are refused, workflows included.
  - The answer says "locked by X until …".
- **The lock has an expiry,** which the holder's activity refreshes.
- **The lock is released** when the holder submits, when it expires, at the holder's check-out, or when the run is
  killed.
- **A manager or an admin can force the lock open,** with a reason that is kept in the history.
- **Another run that needs the item waits** and shows that it is waiting.

## Viewing a run

There are two views, for two kinds of people:

- **People who may see the record** get **our timeline** of its run: each step's name, kind, status, start and end. It
  has no definition, no workflow state, no step inputs or outputs, no names of people and no choices.
- **Holders of a workflow permission** may also open **Elsa's read-only instance viewer**, with the diagram and the run's
  data. Today that permission must be held for the whole tenant. The viewer signs in as a client of its own, whose
  token is good for reading runs through Elsa's API only.

**The timeline is checked per run:** the person must be able to see the record, and the run must belong to that record,
both as the record's own module says. See [Decision tasks](/backend/decision-tasks/#showing-a-run-to-people-who-may-see-its-record).

Showing either view inside a module's pages comes with step 4. Content's side of the check comes with step 3.

## Other modules (step 5)

Step 5 adds a **Platform way for modules to provide their own workflow steps, events and actions**, beyond loading
definition files. A module will declare:

- the events that start or wake runs;
- the actions it offers, each with the permission it needs;
- its default workflow files;
- who may see its records, and who may send them commands.

Each module domain gets its own service account. A design document comes first and needs approval before any code.
The newsroom moves to the same contract last.

## Permissions

| Permission | Today | Planned |
| --- | --- | --- |
| `workflow.view` | Any `GET` or `HEAD` on Elsa's API | Also narrowed by [scope](/backend/workflow-scopes/): you see only your scope's definitions |
| `workflow.design` | Any other method that is not a run call: create, change and publish definitions, and the dry run | Narrowed by scope; system defaults are read-only to scope admins; relabelling is refused |
| `workflow.run` | `workflow-instances`, `events`, `bookmarks`, `resume`, `tasks`, `execute` and `dispatch` | Stays the permission for the general run APIs, but answering a decision task no longer uses it |
| Per-task answer | | New: the assignee, or the role holder on a running shift of the unit |
| Per-run view | | New: may see the record, and the run belongs to it |

[Workflow scopes and permissions](/backend/workflow-scopes/) explains the checks in front of Studio.

## The steps

| Step | What | State |
| --- | --- | --- |
| 1 | Trial: Elsa in each tenant's database, Studio in a Studio tab, the scope filter, the read-only viewer in a ContentDesigner window | **Running** (draft PRs, not to be merged) |
| 2 | Platform: the Ask user activity, the decision dialog, per-task and per-run permissions, Studio hosting | Built, not released |
| 3 | Content: commands only, the run ID on the post, locks, processing times | Planned, awaits approval |
| 4 | NewsRoom and Elsa: default workflows as files, the choice at approval, parallel section tasks, deadlines, the ContentDesigner Workflow panel | Planned, awaits approval |
| 5 | Other modules provide steps, events and actions | Planned, design first |

## Open questions

The user still has to decide these. The pages use the defaults until then.

| Question | Default |
| --- | --- |
| May workflows call outside web addresses? | No: the web request activities are removed |
| How long until an unused lock expires? | 30 minutes without activity, as a setting |
| Newsroom-specific questions | See [Content-type workflows](/modules/newsroom/content-type-workflows/#open-questions) |
