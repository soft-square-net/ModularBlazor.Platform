---
title: Content-type workflows
description: The approved newsroom rules on Elsa. A post type can have several workflows per press, and the moderator chooses one at approval. The rules also cover parallel section tasks, processing times, content locks, the ContentDesigner Workflow panel and which module keeps what.
sidebar:
  order: 4
---

:::note[State on 2026-11-29]
The user approved this design and its steps. It applies the general rules in
[Elsa Integrations](/backend/elsa-integrations/) to the newsroom.

- **Merged:** NewsRoom's choice at approval (step 4b). Run workflows wait while Content's switch is off.
- **Merged, switched off:** Content's part (step 3) and Elsa's engine, guards and default run workflows (step 4a).
- **Merged:** the ContentDesigner [Workflow panel](/backend/workflow-changes/) (step 4c). Who sees what is in
  [Elsa diagram permissions](/modules/newsroom/elsa-diagram-permissions/).

What NewsRoom does today is in [Workflows and assignment](/modules/newsroom/workflows-and-assignment/) and
[Proposals and projects](/modules/newsroom/proposals-and-projects/). Each section below ends with what is true today.
See also [problems and decisions](/backend/workflow-decisions/) and
[troubleshooting](/reference/workflow-troubleshooting/).
:::

## Workflows per type and press

- **A root content type (a post kind such as `post.news`) can have several workflows.**
  - The workflow the module ships is the **system** default, a versioned file in the module folder.
  - **Each press admin keeps their own versions** in Elsa Studio. A press copy records the default it was based on.
  - Press admins see and edit only their own press's workflows, and tenant admins see all of them. One tenant can run
    several presses. See [Workflow scopes](/backend/workflow-scopes/).
- **The post decides the press,** not the workflow.

**Today:** since step 4b, NewsRoom lists post workflows per post kind, for every press or one press, with an exact
version and a default. See [Which workflow a post runs](/backend/workflow-settings/#which-workflow-a-post-runs). Older
projects still follow their unit's [binding](/modules/newsroom/workflows-and-assignment/#workflow-bindings), and the
workflows written in code stay registered.

## Choose at approval

1. The moderator approving a proposal sees, on each approval line, **the published workflows for that post kind and
   press**, with the default preselected. The moderator may pick another one.
2. **Approve** stores the chosen definition and its exact version on the project. It then starts a run of that workflow
   and attaches the run to the post: the post stores the run ID.
3. **There is no switching mid-run.** If the wrong workflow was chosen, kill the project with a reason and propose
   again.

Who sets the default: the tenant admin for `system`, and the press admin for their own press. Existing unit bindings
are converted to the new list, and the upgrade notes list them for the admin to check.

**Today:** built in step 4b. Each approval line chooses a workflow. Converted bindings become entries that a tenant
admin must check first; until then new projects get no workflow.

## Fan-out and fan-in

```mermaid
flowchart LR
    A["Approved"] --> F["File the post<br/>in its Section"]
    F --> S1["Task: content 1<br/>Section A, on shift"]
    F --> S2["Task: content 2<br/>Section B, on shift"]
    F --> S3["Task: content 3<br/>Section A, on shift"]
    S1 --> W["Wait for every<br/>required content"]
    S2 --> W
    S3 --> W
    W --> P["Processed"]
    P --> D["Desk review,<br/>then publication"]
```

- The workflow reads the post's content items and sends **each one to its section as a separate task**, to the people
  on shift there.
- **It waits for all the required ones.**
  - Optional items are not waited for.
  - A required item added later joins the wait.
  - A task that faults or is cancelled is shown to the moderator.
  - If nobody is on shift, the manager is alerted at once.
- Then the post becomes **processed** and follows the main steps (the desk review, then publication), with a
  [decision task](/backend/decision-tasks/) for every decision.
- **For posts with a run, only the workflow moves the state.** The owner cannot submit by hand before the post is
  processed.

**Today:** the default run workflows `newsroom-run-post` and `newsroom-run-content` (step 4a) do this, and Content has
the **Processed** state. NewsRoom starts the one chosen at approval, but it moves on only while Content's `commandsOnly` switch is on, so do
not list it in a real tenant yet. Older projects, and a chosen workflow written in code, work the old way: where the `newsroom-content` sub-workflow runs per content and the owner submits the post.

## Processing time

- **The value is configured on the press** (the default) **and on the section** (an override). It resolves to the
  section's value, else the press's, else a system default.
- **The post's end time is fixed at approval.** Each task's deadline is its section's value, and never later than the
  post's end time.
- **When a deadline expires, the workflow alerts:** first the task holder, then the shift lead, then the manager. The
  alert timers are in the workflow and can be edited in Studio.
- **Nothing else happens on expiry.** Nothing is reassigned, cancelled or published automatically.
- **Who sets the values:**
  - the press value needs `content.manage` on the press;
  - a section override needs the unit's manager.

**Today:** Content stores processing times for presses and sections (step 3), with a system default of 24 hours, and the
run workflows set task due times from them. Since step 4b the project stores the post's end time at approval, and no task of a run workflow is due after it.
Projects approved earlier have none. A late question alerts its holder, then the shift lead after 1 hour and the manager after 4 hours (defaults,
editable in a copy of the workflow).

## Content lock

- **Opening a task locks its content item** for the task holder, with an expiry that the holder's activity refreshes.
- **Content enforces it.** While the item is locked, other people and other workflows get "locked by X until …". A
  second post's workflow that needs the same item waits.
- **The lock is released** when the holder submits, when it expires, at the holder's check-out or shift end, when the
  run is killed, or when the content is archived.
- **The unit manager or a tenant admin can force it open,** with a reason.
- **ContentDesigner shows the lock:** the holder and the expiry. The studio is read-only while someone else holds the
  lock, and it refreshes the lock while you edit.

**Today:** Content has the locks (30 minutes without activity) and ContentDesigner shows them (step 3). They apply
only while Content's `commandsOnly` switch is on and a run using the content is live. Otherwise edits are checked by
version, so the second save gets a 409.

## After a run is over

When the run's project is killed or finished, the post follows the **manual rules again**, so a published post can be
corrected and published again. The run may then only unschedule, unpublish and release locks. A schedule made by a
killed run is not published on its own.

## Manual posts keep today's rules

**A post without a run keeps today's manual rules:**

- one made in Contents Management without NewsRoom;
- one made before the upgrade;
- one in a tenant without Elsa.

The rules for such posts are in [the life of a post](/tutorials/post-lifecycle/#without-newsroom). Posts already in
progress finish on their current workflow: running projects are **drained** before the upgrade to per-tenant Elsa.

## The ContentDesigner Workflow panel

- A **Workflow** panel opens as a popup window or as a docked tab in the studio. It shows Elsa Studio's **read-only
  instance viewer** for the post's run, found by the run ID stored on the post. The panel shows:
  - the diagram with the current step and the completed steps;
  - the parallel section tasks;
  - the history, with the answers to decisions;
  - the timers and deadlines.
- **It refreshes live, and nothing in it can be edited.** Workflows are designed in the admin Studio tab.
- **The permission is checked per run:** you must be able to see the post, and the run must belong to it.
- **If Studio is unavailable,** the panel falls back to a timeline from the run's history. NewsRoom's Workflow status
  pane can grow into it.
- **Before it is built,** the user sees which fields the viewer shows: everyone who can see the post would see the
  decision notes and names.

**Today:** step 4c built the panel. It differs from the plan above: people who may see the post get a trimmed timeline,
and Elsa's diagram only opens for people with workflow rights. See
[Elsa diagram permissions](/modules/newsroom/elsa-diagram-permissions/). NewsRoom's **Workflow status** pane stays.

## What stays in which module

| Module | Keeps |
| --- | --- |
| **Content** | The post's stored state (searchable), including "processed"; the run ID; data rules (required values, DynamicFields); content locks; processing-time settings; the workflow commands. It checks the run ID, the press, the data rules and the deciding person's rights |
| **NewsRoom** | Proposals, moderation and post projects; the list of workflows per post kind and press, with the default; the chosen workflow, its version and the end time on each project |
| **Elsa** | The process: transitions and their order, routing to sections and people on shift, the parallel tasks, deadlines and escalation, decision tasks, scheduled publishing and unpublishing, and when to notify |
| **Shifts** | Who is on shift and when; check-in and check-out; grants from the rota |
| Platform | Permissions and grants; the decision dialog; My work and the live hub |

No change is expected in Shifts, Organization or DynamicFields.

## Open questions

The plan's questions use their defaults: no outside web requests (enforced while the press filter is on), locks end after
30 minutes without activity, one task per content item, and **Processed** is a visible state. One tenant can hold several
presses (2026-11-29). What is still undecided is in [Open items](/backend/workflow-decisions/#open-items).
