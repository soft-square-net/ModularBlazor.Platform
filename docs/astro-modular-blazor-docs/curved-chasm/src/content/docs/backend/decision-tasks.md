---
title: Decision tasks (Ask user)
description: For module authors. How a workflow asks a person to decide, through a task in My work and a MudTail dialog, how the answer is checked, and what the answer may not do.
sidebar:
  order: 22
---

:::caution[Planned: step 2]
This page describes **step 2** of the approved [Elsa Integrations](/backend/elsa-integrations/) design. Step 2 waits for
the user's approval of its phase plan, and none of it is built yet.

**Today:** a person decides by calling the owning module's endpoint, such as Approve on the post page, and the workflow
picks up the change through an event.
:::

A decision task is how a workflow asks a person to choose: approve or return, pick a section, choose a workflow. The
activity is generic: it has no newsroom words and does not depend on any module, so HR, finance and the other modules
can use it as it is.

## The activity

**Ask user** takes:

| Input | What it is |
| --- | --- |
| Title and message | In English and Arabic |
| Choices | Each has a stable key (`approve`, `return`) and a label in English and Arabic |
| Fields (optional) | A subset of JSON Schema in DynamicFields' dialect: a note, a date, a pick from a list |
| Assignee | A user, or a role on a running shift of a unit |
| Due time | Optional. The task's deadline (see [deadlines](/backend/elsa-integrations/#deadlines)) |

The activity waits on a bookmark, and the run continues down the branch of the chosen key, with the fields as its output.
The run's history records who answered, when, and what.

## What the person sees

1. The task appears in [My work](/backend/my-work/), as a work item with its due time, and a notification arrives
   through the [live hub](/backend/live-updates/).
2. Opening the task shows a **MudTail dialog**, in English or Arabic (right to left). It can be used with the keyboard
   and fits a phone screen.
3. The dialog shows the message, the fields and one button per choice. The server validates the answer again.

The dialog draws the field subset itself and does not need DynamicFields. A field type the dialog cannot draw is refused
when the **workflow is published**, so a person never meets a broken dialog.

## Who may answer

- **The check is per task.** The caller must be the assignee, or hold the assigned role on a running shift of that unit
  **now**.
- **The first answer wins.** A second answer is refused.
- **Cancelling the run removes its tasks.**
- **`workflow.run` is not used to answer.** The general resume, bookmark and event APIs keep needing the tenant-wide
  `workflow.run`, which no newsroom role holds.

## What an answer may not do

**An answer grants nothing.** When the workflow carries out the decision, for example publishing after a person chose
"publish", the owning module checks that **person's** permission, as if they had called it themselves. So a workflow that
sends a task to the wrong person cannot publish through them: the module refuses the command. See
[Workflows add no rights](/backend/elsa-integrations/#workflows-add-no-rights).

## Writing a module that uses it

- **Your module owns its tasks,** and the platform's contract stays generic.
- **Every command your module accepts from a workflow checks:**
  - the run ID stored on the record;
  - the scope;
  - your data rules;
  - the deciding person's rights.
- **Give your records the "may see" answer,** so that the per-run viewer can be allowed.

The newsroom's decisions (approve, review, publish) are listed in
[Content-type workflows](/modules/newsroom/content-type-workflows/).
