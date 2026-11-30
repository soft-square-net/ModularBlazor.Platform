---
title: Elsa Integrations
description: The rules every business module follows when it runs its process on Elsa 3. Elsa decides the process and the module keeps the record. The rules cover Elsa Studio as the designer, per-tenant workflow storage, decision tasks, scopes, locks, deadlines and viewing a run.
sidebar:
  order: 21
---

:::note[State on 2026-11-29: steps 2, 3 and 4a are merged and switched off]
The user approved the plan and steps 2 to 5 on **2026-11-29**.

- **Merged:** step 4b (NewsRoom chooses each post's workflow), step 2 (Ask user, the decision dialog, the run timeline, Studio hosting), Studio in Arabic, step 3
  (Content's commands, locks and processing times) and step 4a (per-tenant engines, the press filter, guarded activities,
  default workflows).
- **Off by default:** Content's per-tenant switch and Elsa's three new settings. 4a was not checked in a browser or
  against real modules.
- **Merged since:** step 4c, the [Workflow panel](/backend/workflow-changes/).
- **Not started:** step 5.

See [what changed](/backend/workflow-changes/), [problems and decisions](/backend/workflow-decisions/),
[how to change these choices](/backend/workflow-settings/) and [troubleshooting](/reference/workflow-troubleshooting/).
Where behaviour differs with the switches off, the page says so under **Today**.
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

**Today:** while Content's `commandsOnly` switch is off (the default), the module decides: Content validates every
transition itself, and the workflows written in code call the same Content endpoints a person would call. With the switch
on, a post whose run is **live** changes state only through the run's commands. When the run is over, the manual rules
apply again. See [Elsa](/modules/elsa/).

## Elsa Studio is the designer

- Workflows are designed in **Elsa Studio**, not in an editor of our own. Studio opens as a **document tab in the
  Studio**, with the platform's sign-in (no second password) and the tab's tenant.
- Who sees which definitions in Studio is set by [scopes](/backend/workflow-scopes/).
- **Built (steps 2 and Studio language):** Module.Elsa has a Studio app (`studio/ElsaStudio.Host`) that a deployment
  publishes itself. The Aspire app host serves it through the gateway under `/studio/elsa/` when `Studio:Elsa:Address`
  is set. Only then does the identity service register Studio's sign-in clients. It has Arabic and right to left
  (add `culture=ar` to the address); some texts stay English.
- **Not built:** opening it as a Studio document tab, which only the trial did.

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
- **Built in 4a:** one engine per tenant behind `Elsa:PerTenantDatabases` (off by default). The two run workflows,
  `newsroom-run-post` and `newsroom-run-content`, ship as files. The older workflows written in code stay registered.
- **Today:** with the setting off, one database serves all tenants (`ConnectionStrings:elsa`), and definition IDs are
  unique across tenants, so creating one with an ID another tenant uses fails.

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
- **Custom workflows may not call outside web addresses.** This is a default (O2). It is enforced **while the press
  filter is on**: the web request activities are not registered, and definitions that use them are refused. With the
  filter off they are available.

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

Content serves its side of the check since step 3. ContentDesigner's Workflow panel shows both views
(step 4c).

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

| Permission | With the press filter off (default) | With the filter on |
| --- | --- | --- |
| `workflow.view` | Any `GET` or `HEAD` on Elsa's API, whole tenant only | Whole tenant: also reads runs. A press: its definitions, the shipped `system` ones (see [scopes](/backend/workflow-scopes/)) and its runs; a [post's run](/backend/workflow-scopes/#a-press-and-a-posts-run) only if it may see the post |
| `workflow.design` | Any other method that is not a run call, whole tenant only | A press creates, changes, publishes and deletes its own definitions |
| `workflow.run` | `workflow-instances`, `events`, `bookmarks`, `resume`, `tasks`, `execute` and `dispatch`, whole tenant only | Whole tenant: also reads activity executions. A press starts its definitions and reads its runs, with the same rule for a post's run |
| Per-task answer | The assignee, or the role holder on a running shift of the unit. No workflow permission | The same |
| Per-run timeline | May see the record, and the run belongs to it | The same |

[Workflow scopes and permissions](/backend/workflow-scopes/) explains the check in front of Elsa's API.

## The steps

| Step | What | State |
| --- | --- | --- |
| 1 | Trial: Elsa in each tenant's database, Studio in a Studio tab, the scope filter, the read-only viewer | Done; draft pull requests, never to be merged |
| 2 | Platform: Ask user, the decision dialog, per-task and per-run permissions, Studio hosting | Merged; Platform `1.0.0-preview.11` published |
| Studio language | Arabic and right to left | Merged |
| 3 | Content: commands, the run ID on the post, locks, processing times | Merged, switch off |
| 4a | Per-tenant engines, press filter, guarded activities, default workflows | Merged, settings off |
| 4b | NewsRoom: choosing the workflow at approval, end times, deadlines | Merged |
| 4c | The ContentDesigner Workflow panel | Merged |
| 5 | Other modules provide steps, events and actions | Not started; design first |

## Choices and open items

The defaults for the plan's questions (no outside web requests, 30-minute locks, one task per content item, a visible
**Processed** state) are in use. What is still undecided is listed in
[Open items](/backend/workflow-decisions/#open-items), and the way to change each choice in
[How to change these choices](/backend/workflow-settings/).
