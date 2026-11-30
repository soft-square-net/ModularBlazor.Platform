---
title: Decision tasks (Ask user)
description: For module authors. How a workflow asks a person to decide, through a task in My work and a MudTail dialog, who may answer, what the answer may not do, and how a run is shown to people who may see its record.
sidebar:
  order: 22
---

:::note[Merged]
This page describes **step 2** of the [Elsa Integrations](/backend/elsa-integrations/) design. The platform's part is in
`1.0.0-preview.11`; **Ask user** is in Module.Elsa (merged, no module release made for this work).
:::

A decision task is how a workflow asks a person to choose: approve or return, pick a section, choose a workflow. The
contract is generic: it has no newsroom words and depends on no module, so HR, finance and the other modules can use it
as it is.

## The activity

**Ask user** is in the *Platform / Human tasks* group of Elsa's activities. It takes:

| Input | What it is |
| --- | --- |
| User id | The one person to ask. Or leave it empty and give the two inputs below |
| Unit id and Role permission | A role on a running shift of an organization unit: a permission that the role grants on its shifts, such as `content.review` |
| Title (English), Title (Arabic) | The English title is required |
| Message (English), Message (Arabic) | Optional |
| Choices | 1 to 8 keys such as `approve` and `send-back`. Each key is an outcome of the activity |
| Choice labels | Optional JSON: `{"reject":{"en":"Reject","ar":"رفض","destructive":true}}` |
| Fields (JSON Schema) | Optional: the [supported subset](#fields) |
| Due after | Optional, such as `04:00:00`. The person sees it. **It does not end the wait**: put a timer beside the activity for that |

The activity waits on a bookmark, and the run goes on through the outcome named after the chosen key. Its outputs are
**Choice**, **Answers** (the fields), **Answered by** and **Answered at**. The run's history records who answered, when,
and what.

An answer given while [acting as another member](/backend/impersonation/) stays the member's answer, and also records
the person really acting: the output **Answered on behalf by** (empty when the member answered), the journal key
`AnsweredByActor` and the column `decision_tasks.AnsweredByActor` (Module.Elsa #22). The newsroom run's questions
record it too.

**Publishing refuses** a workflow whose Ask user could not ask: no assignee or two kinds of assignee, no English title,
bad choices, a bad due time or an unsupported field. Choices, labels, fields and the due time must be **written in the
activity**, not computed, because a computed value cannot be checked when the workflow is published. The assignee,
titles and messages may be computed.

## What the person sees

1. The task appears in [My work](/backend/my-work/), with its due time, and a notification arrives through the
   [live hub](/backend/live-updates/) on whatever page they are on.
2. Opening the task shows a **MudTail dialog**, in English or Arabic (right to left). It works with the keyboard and
   fits a phone screen. Clicking outside it does not close it.
3. The dialog shows the message, the fields and one button per choice. The server validates the answer again.

The dialog draws the fields itself and does not need DynamicFields.

### Fields

An object schema of simple fields, in DynamicFields' dialect: text (also multi-line), `date`, `date-time`, `uri`,
`integer`, `number`, `boolean`, and a choice from a list of texts. `required`, lengths, `minimum`, `maximum` and
`pattern` are checked. Titles and descriptions may have translations (`x-titles`, `x-descriptions`, `x-enumTitles`).
At most 20 fields, 50 options in a list and 4000 characters in a text. Lists, nested objects and references are not
supported.

## Who may answer

- **The check is per task, on every call.** The caller must be the assigned user, or hold the assigned role on a running
  shift of that unit **now**: a grant that a shift wrote (source `shift:{id}`), in the scope `unit:{unitId}`, for the
  role's permission, active now. A standing grant of the same permission is not a shift and does not count.
- **The first answer wins.** A later one gets 409.
- **Others get 404**, as if there were no task. So does another tenant.
- **Cancelling the run withdraws its tasks.**
- **No workflow permission lets anyone answer,** and none is needed to answer. Elsa's general resume, bookmark and event
  APIs still need the tenant-wide `workflow.run`. Resuming an Ask user bookmark through them does **not** answer the
  task: the workflow reads the answer from the stored task only.
- Whoever answered may still read the task and their answer after their shift ends.

## A record's approvers

:::caution[Platform part only]
The platform can list, announce and check such a task. **Ask user cannot create one yet**: Module.Elsa needs its own
change, and no platform release contains this part.
:::

A task may be for **whoever may approve a record** (`DecisionAssignee.RecordApprovers(rule)`) in place of one person or
one shift role. The rules above stay as they were for the other two.

An `ApproverRule` has a **permission**, **levels** of scopes nearest first (a unit, the unit above it, and so on), an
optional **named** person and up to 8 **excluded** users.

**May answer:** whoever holds the permission **now** in a scope of any level and is not excluded, however they hold it:

| How it is held | When it counts |
| --- | --- |
| An Organization position | While the membership lasts |
| A shift role | While checked in (and the check-out grace) |
| A grant an administrator gave in that scope | While it is valid |

A grant for the **whole tenant** and platform roles do not count. An excluded person cannot answer, neither as themselves
nor while [acting as another member](/backend/impersonation/). Naming a person gives them no right: they must qualify.

**Is told:** the named person when they qualify; otherwise everyone who qualifies at the nearest level that has anyone
(at most 200). The others find the task in [My work](/backend/my-work/) under **I can also decide**, without a message,
and may answer it. The first answer wins. When nobody qualifies, nobody is told and the task waits.

People are told once per task. "My work" looks again, for at most the 500 newest waiting approvals, at each check-in,
check-out and membership change. A grant that starts or ends by the clock or by hand raises no event: the task appears in
the list without a message.

**Who can see more:** compared with a task for one person, everyone who qualifies sees the task's title in "My work" and
may open and answer it. Keep private details out of the title and message.

A module that creates such a task:

1. gives the work item the assignee `assignee.ToWorkItemAssignee()` **and** `Approvers = assignee.Approvers`. Without a
   valid rule that agrees with the assignee, the item is listed for nobody;
2. checks every read and answer with `DecisionAccess.MayAnswerActingAsync`, passing `IAccessScopes.ActorId`;
3. publishes the item again when the rule changes (the record moved, say). Until then the list follows the old rule, so
   check with a fresh rule before accepting an answer.

It needs a host that has this part. An older host cannot read the assignee kind `approvers`.

## Questions of newsroom runs

The newsroom's run workflows (step 4a) do **not** use the generic Ask user. Asking and doing what was answered is one
activity (`AskToHandIn`, `AskToReview`, `AskToHandOver`, `AskToPublish`, `AskToTakeDown`):

- the module writes the question in both languages and picks who is asked;
- it stores with the task what the answer allows: the kind, the post, the press and the run;
- the answer is used **once**: the command carries the task's ID;
- if the post changed after the person opened the question, Content refuses and the person is asked again;
- a workflow author places the question and sets its alert timers, and cannot change anything else.

With the press filter on, a press author may not use the generic Ask user at all.

## What an answer may not do

**An answer grants nothing.** When the workflow carries out the decision, for example publishing after a person chose
"publish", the owning module checks that **person's** permission, as if they had called it themselves. So a workflow that
sends a task to the wrong person cannot publish through them: the module refuses the command. See
[Workflows add no rights](/backend/elsa-integrations/#workflows-add-no-rights). Step 2 stores who answered and gives it
to the workflow; Content's workflow commands check that person (step 3).

The question and the answer are also in the run's own state and history, which holders of a workflow permission can
read. Do not put into a question or a field what they must not see.

## The contract

A module that asks people things owns its tasks and serves two routes under its API prefix:

| Route | Answers |
| --- | --- |
| `GET decisions/{id}` | `DecisionTaskView`, to a caller who may answer now or who answered. Else 404 |
| `POST decisions/{id}/answer` | Body `DecisionAnswerRequest`. 200 with the answered task; 400 `invalid-answer` with the fields at fault; 409 `closed` with the task's state; else 404 |

It publishes each task as a [work item](/backend/work-items/) of type `decision`, declares that type in its manifest
with `PagePattern = DecisionTasks.PagePattern("{prefix}")`, and gives a role assignee with
`DecisionAssignee.ShiftRole(unitId, permission)` plus the item's unit. The client opens
`my-work/decisions/{prefix}/{id}` in the platform's dialog. Check each call with `DecisionAccess.MayAnswerAsync`, and
check the fields with `DecisionSchema`, both in `WebApi.Contracts`. In Module.Elsa, the `elsa` module does all of this
for Ask user.

## Showing a run to people who may see its record

People who may see a record may see **what happened** in its run, without any workflow permission. The module that runs
processes knows neither who may see a record nor which run is the record's, so it asks the record's module.

**The record's module** serves, as the caller:

```http
GET /api/{prefix}/run-records/{type}/{id}/runs/{runId}
```

It answers **204** only when the caller may see the record exactly as the module's own pages decide it **and** the
record's stored run is `runId`. Anything else is **404**, whichever of the two failed. A module without the route shows
no runs. `{prefix}` must be the module's id.

The module that runs processes calls it with `IRunRecordAccess`. By default it goes to the address in
`Lookups:RemoteBaseUrl`; `Runs:RecordCheckBaseUrl` sets another. The Aspire app host sets it for the module pools.

For Elsa runs, the route is:

```http
GET /api/elsa/runs/{runId}/timeline?record=content:post:42
```

It returns the run's status and start and end times, the time the whole post is due, and for each step its **name, type,
kind, status, start and end**, with the due time of a step that waits for an answer. `diagram` says whether to offer the
caller Elsa's viewer. Nothing else: no definition, no workflow state or variables, no step inputs or outputs, no error
texts, no names of people and no choices. The shipped workflows' internal step names and the names Studio makes up are
left out; **any other name a workflow's author gives a step is read by everyone who may see the record**. Only modules
listed in `Elsa:Timeline:RecordModules` (default `content`) are asked.

Content serves its `run-records/post/{id}/runs/{runId}` route since step 3. A post has a run only after a run was bound
to it. ContentDesigner's [Workflow panel](/backend/workflow-changes/) shows the timeline (step 4c).

Elsa's own viewer, with the diagram and everything in it, stays for holders of a workflow permission, which today must
be held for the whole tenant. With the press filter off, opening a run in it takes `workflow.view`, `workflow.run` and
`workflow.design`: it reads the activity executions with a `POST` that counts as a change.

## Writing a module that uses decision tasks

- **Every command your module accepts from a workflow checks:** the run id stored on the record, the scope, your data
  rules and the deciding person's rights.
- **Serve the `run-records` route** if people who may see your records should see their runs.

The newsroom's decisions (approve, review, publish) are listed in
[Content-type workflows](/modules/newsroom/content-type-workflows/).
