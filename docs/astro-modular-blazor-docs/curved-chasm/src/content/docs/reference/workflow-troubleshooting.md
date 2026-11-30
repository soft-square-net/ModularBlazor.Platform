---
title: Workflow troubleshooting
description: Symptom, cause and fix for the Elsa module, Elsa Studio, decision tasks, run commands, content locks and NewsRoom projects.
sidebar:
  order: 3
---

Why things behave this way is in [Workflow problems and decisions](/backend/workflow-decisions/). The keys are in
[How to change these choices](/backend/workflow-settings/).

## Starting workflows

| Symptom | Cause | Fix |
| --- | --- | --- |
| A project stays **Approved** and no workflow runs | Elsa could not handle the approval event, often because its addresses or secret were missing. The event is retried five times and then dead-lettered | Fix the setup (see **Setup errors** on the Host modules page), restart the pool, then use **Ask for the workflow again** on the project (NewsRoom #9) |
| **Ask for the workflow again** answers 409 | No binding applies, the project has no draft, or it is not Approved | Add or fix the binding for the post kind and unit; check the project's state |
| A moderator is offered no workflow | No entry is listed for the post kind and press, or converted entries still **Need a check** | Add or check entries in [Post workflows](/backend/workflow-settings/#which-workflow-a-post-runs), then choose the workflow on the project |
| A project runs `newsroom-run-post` but stays **Approved**; no workflow has reported | Content's `commandsOnly` is off, so the first step keeps retrying | Do not list run workflows in a real tenant yet. In a test system, turn the switch on; the next retry goes on |
| The start is refused and the page gives no reason | The version is unpublished or unknown, or the definition belongs to another press. Only Elsa's log says which | Fix the entry. The failed event is retried and then dead-lettered |
| Approving answers 503 and nothing is approved | Content did not answer the processing-time request | Install a Content that serves it, and give the moderator a Content permission on posts or reviews |
| A unit manager gets 404 on Post workflows | A unit grant no longer manages post workflows | Use a grant for the press or the whole tenant |
| Test start answers 404 | `Elsa:Newsroom:TestStart` is off | Turn it on in a test system |
| Test start answers 409 | The reason is in the answer: the project already has a workflow, is not approved, is over or is about another post, or the workflow is not allowed for the press | Fix what it names |
| A start is refused: the workflow "belongs to press …" | A press's workflow runs only for its own press's posts | Choose a `system` workflow or one of the post's press |
| `bind-run` answers 409 right after approval | Content has not received the project's event yet | Retry. The engine does this itself |
| A run activity fails: no run record | The instance was not started as a post run, or the definition or tenant differs | Start it as a run. Run activities take no IDs as inputs |
| An older newsroom activity fails inside a run | They are refused in a run, because their inputs could name any post | Use the run activities |
| An activity keeps logging a warning and trying again | A module is down, or the engine lacks a grant | Check the module, then the grants in the module's `src/README.md` |

## Settings

| Symptom | Cause | Fix |
| --- | --- | --- |
| A switch set as `Elsa__PressFilter` in the environment does nothing | A module does not read the host's configuration | Save it as a [module setting](/backend/workflow-settings/#where-settings-go), or use `Modules__Settings__elsa__Elsa__PressFilter` |
| Other settings went back to their defaults after saving one | The settings request replaces the whole set | Send all the settings together |
| The switch is on for one replica and not another | A host override applies only to the host that sets it | Set it the same on every host of the pool, then restart the pool |

## Elsa's API and Studio

| Symptom | Cause | Fix |
| --- | --- | --- |
| 403 on Elsa's API with a grant for one press | With the press filter off, only whole-tenant grants count | Grant for the whole tenant, or turn the filter on after reading [what it changes](/backend/workflow-settings/#the-press-filter) |
| 403 "This workflow operation is not available." | The filter is on and the route is not on its list. It is refused for tenant admins too | Expected. A new route needs to be listed in code |
| A press user gets 404 on a workflow that exists | It belongs to another press, or is hidden from presses | Expected: what a caller may not read answers 404 |
| A press user cannot see a `system` workflow's diagram for their own run | With Module.Elsa #16, a press reads only the shipped `system` definitions | Expected: the Workflow panel shows the timeline and no diagram button. A tenant-wide holder can see it |
| 403 "A shipped workflow is read-only" | The defaults change only with a new module version | Copy it under a new name |
| A saved workflow is refused or no longer runs after the filter was switched on | It uses web request activities, or a press workflow uses an activity that is not listed | Remove those steps |
| Creating a definition answers 500 | In the central database, definition IDs are unique across tenants | Let Elsa generate IDs, or use unique ones |
| 503 "Workflows are not set up for this tenant" | One engine per tenant is on and the tenant's database is not PostgreSQL, or could not be set up | Read the log line for that tenant |
| Studio shows "nothing at this address" at `/studio/elsa/` | No dashboard module is included | Open `/studio/elsa/workflows/definitions` |
| Studio sign-in answers 400 | Wrong scopes or an unregistered redirect URI | Check the [identity keys](/backend/workflow-settings/#platform-identity-and-studio-keys) |
| Framed Studio shows 401 | Silent sign-in did not run, or the client, gateway and identity service are on different sites | Keep them on one site; check `framed-signin.js` after a .NET upgrade |
| Studio stays in English | The frame address has no `culture` | Add `culture=ar`. Some texts stay English in any case: see [Studio in Arabic](/backend/workflow-changes/#studio-in-arabic-moduleelsa-14) |
| Arabic shows Hijri dates | A deployment still lists `ar-SA` | Use `ar` |
| Studio's dialogs are cut off in a small panel | Seen in the trial's document tab | Maximize the panel |

## Decision tasks and the timeline

| Symptom | Cause | Fix |
| --- | --- | --- |
| 404 on a task, even for a tenant admin | Only the assignee, or a role holder on a running shift, may open it | Expected |
| Nobody sees a role question | Nobody on shift in that unit holds the role. A standing grant does not count | Check the rota and the shift role's permissions. The unit's manager is told when nobody is on shift |
| 409 when answering | Someone else answered first, or the run was cancelled | Nothing to do |
| The answer is refused later with a version conflict | The post changed after the person opened the question | The person is asked again |
| Publishing a workflow fails on Ask user | No assignee or two, no English title, bad choices or due time, or an unsupported field | Fix what it names |
| The My work title is English on an Arabic screen | One title per work item today | Open item; the dialog itself is Arabic |
| The timeline answers 404 | The caller may not see the record, the run does not belong to it, the module serves no `run-records` route or is not listed, or the record check address is not set | Check `Elsa:Timeline:RecordModules` and `Runs:RecordCheckBaseUrl` |

## Run commands and posts

| Symptom | Cause | Fix |
| --- | --- | --- |
| Every run command answers 409 | The tenant's `commandsOnly` switch is off | Turn it on only when all of step 4 is installed |
| 403 on a command | The run ID or press is not the post's, the content is not the post's, or the deciding person lacks the right | Check the run record and that person's grants |
| A manual step answers 409 | The post's run is live | Do it in the workflow. Taking a published post down stays manual |
| Commands answer 409 after the project finished | The run is over; only unschedule, unpublish and release-locks remain | Send other commands before the project reports Published |
| `mark-processed` answers 409 | A required content is not handed in, or the owner may still edit the post and did not decide | Let the owner hand it in |
| `assign` answers 409 | The post is a draft, or the change needs a person's decision | Submit first; ask a person with `content.assign` (and `content.transfer` for a post in review) |
| A review is not passed on when the reviewer's shift ends | It now needs a person's decision | Answer the hand-over question |
| 503 on publish | The engine lacks `dynamicfields.read`, or DynamicFields is down | Grant it, or restore the module |
| A post stays **Scheduled** past its time | The schedule was made by a run that was killed | Schedule again, publish or unschedule it. The pages do not mark it |
| A post stays with a run that failed | Content hears of a run's end only from NewsRoom | Kill or finish the project, or turn the switch off |
| Nothing moves while Elsa is down | By design for live runs | Restore Elsa. A published post can still be taken down by hand |
| No "take it down later" question | It is offered only after **Publish now** with the box ticked | Take the post down by hand |

## Locks

| Symptom | Cause | Fix |
| --- | --- | --- |
| "This content is locked by X until T." | X holds the lock | Wait; or the unit's manager or a tenant admin forces it with a reason |
| The holder shows as an ID | Organization is not installed (seen in a test system) | Install Organization to show names |
| A lock disappeared while working | 30 minutes without activity, the holder's check-out or shift end, the run released it, or the switch was turned off | Open the content again |

## NewsRoom pages

| Symptom | Cause | Fix |
| --- | --- | --- |
| A **Ready for desk** item opens a page that explains instead of the project | You may not open the project | Use the link to Contents on that page |

## For developers

| Symptom | Cause | Fix |
| --- | --- | --- |
| A module build cannot restore the new platform packages | The platform tag was not published | Check that the tag exists and its publish run passed |
| The tenant seed reconciler test fails in a full run only | Probably timing under load (not proven) | Rerun it alone |
| A new Elsa Studio version fails the language tests | The packages ask for new texts | Add them to `Localization/ar.json`, and remove unused ones |
| A minimal playground has an empty tenant store | The Tenancy module seeds into a PostgreSQL resource named `tenant-data`, and enabling only `elsa` on the only pool left it empty | Name the resource `tenant-data` and keep the core modules in a pool |
