---
title: "NewsRoom browser test, 30 November 2026"
description: A full browser pass over the newsroom workflows with decisions, with screenshots of every step, the result of each check, what was found and what was not run.
sidebar:
  order: 6
  label: Browser test (30 Nov 2026)
---

This is the record of one full test of the newsroom workflows in a real browser. It follows the steps of the
[newsroom walkthrough](/tutorials/newsroom-walkthrough/#workflows-with-decisions) and adds two checks: the post kinds that writers and desk
users get, and a project whose workflow never started.

It describes the code **as it was on 30 November 2026**. It is not a promise about later versions. All people, presses
and stories in the screenshots are fictional demo data.

## Result in short

| Check | Result |
| --- | --- |
| [1. Choose a workflow at approval](#1-choose-a-workflow-at-approval) | Passed |
| [2. Post workflows](#2-post-workflows) | Passed |
| [3. A decision](#3-a-decision) | Passed |
| [4. Ready to approve, then publish](#4-ready-to-approve-then-publish) | Passed. The desk user gets the Publish task |
| [5. Only the person asked may answer](#5-only-the-person-asked-may-answer) | Passed |
| [6. Overdue](#6-overdue) | Passed |
| [7. Locks](#7-locks) | Passed, but the lock holder is shown as an id |
| [8. Processing times](#8-processing-times) | Passed |
| [9. Elsa Studio](#9-elsa-studio) | Passed |
| [10. The press filter](#10-the-press-filter) | Works as the Elsa module documents it. The demo's own description is out of date |
| [11. Public site and classic flow](#11-public-site-and-classic-flow) | Public pages passed. The classic project pages were not opened one by one |
| [12. The Workflow panel](#12-the-workflow-panel) | Passed |
| [13. The workflow switch](#13-the-workflow-switch) | Lock release and waiting runs passed. The manual rules were not checked |
| [Post kinds](#post-kinds-for-writers-and-desk-users) | Passed |
| [A project whose workflow never started](#a-project-whose-workflow-never-started) | Passed |

Nothing was fixed during the test. The problems it found are listed under [Findings](#findings).

## What was tested

Every repository was taken from its default branch (`master` for DynamicFields, `main` for the others). All were still
at the head of that branch when the test ended.

| Repository | Commit | Repository | Commit |
| --- | --- | --- | --- |
| Platform | `f57125bc` | Module.Shifts | `00d7bb7` |
| Module.NewsRoom | `d8b08c0` | Module.DynamicFields | `efc96ff` |
| Module.Content | `6742dbf` | Module.Storage | `c6abe09` |
| Module.Elsa | `be667ff` | Module.ContentDesigner | `33be459` |
| Module.Organization | `c249d80` | Module.Site | `5e8b8ef` |

- **Start.** The demo script of Module.NewsRoom, `script/demo/demo.ps1 start`, ran unchanged, including the whole seed.
- **Addresses.** Identity on port 5090, the gateway on 5080 (core on 5081), the web client on 5070.
- **Database.** PostgreSQL only.
- **Browser.** One Chromium-based browser, the application in English.

Most results were seen in the browser. Where a result was checked by an HTTP call or on the message broker, the text
says so.

### How to repeat it

You need what the [walkthrough](/tutorials/newsroom-walkthrough/) lists: Windows, the .NET 10 SDK, Docker Desktop and a
`GITHUB_PACKAGES_TOKEN`. From `script/demo` in Module.NewsRoom:

```powershell
powershell -ExecutionPolicy Bypass -File .\demo.ps1 start
```

`start` prints the accounts and their passwords. They are for this local demo only and are not repeated here. Run
`demo.ps1 shift` first if the data is more than a few hours old.

| Account (`@modular.local`) | Role in the test |
| --- | --- |
| `reporter` | Proposes stories |
| `moderator` | Approves proposals, chooses the workflow, owns the draft posts |
| `writer` | Writes contents (shift role `writer`) |
| `reviewer` | Reviews in the workflows with decisions |
| `desk` | Publishes and sends back (shift role `desk`) |
| `sportlead` | Manages the Sport desk, with rights for the press Harbor Sport only |
| `member` | Has no rights: used for the "must not see" checks |
| `acme-admin` | Tenant administrator |

## 1. Choose a workflow at approval

**Do:** as `moderator`, open a proposal in the moderation queue (`/newsroom/queue`) and choose the post kind and the
categories.

![The moderation queue of the moderator with three waiting proposals](../../../assets/newsroom-browser-test/01-moderation-queue.jpg)

**Result:** passed.

- Post kind **Newsroom story** with the category Local lists the classic flow and *Newsroom post with decisions*. The
  second one is preselected.
- Post kind **News** shows no Workflow field.
- The Sport proposal lists the classic flow and *Sport post with decisions*, preselected.

![The approve form with Newsroom post with decisions preselected](../../../assets/newsroom-browser-test/02-approve-workflow-preselected.jpg)

## 2. Post workflows

**Do:** open `/newsroom/admin/workflows` as `acme-admin`, then as `sportlead`.

**Result:** passed. `acme-admin` can change and remove all three entries. `sportlead` can change the Harbor Sport entry,
sees the entry for every press as read-only, does not see the Harbor City News entry, and can add entries for Harbor
Sport only.

![The Post workflows page of the tenant administrator](../../../assets/newsroom-browser-test/03-post-workflows-admin.jpg)

## 3. A decision

**Do:** as `moderator`, open **My work** and answer the *Hand in* task of the tram story.

![My work of the moderator with two Hand in tasks, one of them overdue](../../../assets/newsroom-browser-test/04-moderator-my-work.jpg)

The dialog says what the answer will do before you give it.

![The Hand in dialog](../../../assets/newsroom-browser-test/05-hand-in-dialog.jpg)

**Result:** passed. After the answer, `reviewer` has a *Review* task for the post.

## 4. Ready to approve, then publish

**Do:** as `reviewer`, open the *Review* task of the clinic story and approve it.

![My work of the reviewer with two Review tasks](../../../assets/newsroom-browser-test/06-reviewer-my-work.jpg)

![The Review dialog with Approve and Send back](../../../assets/newsroom-browser-test/07-review-dialog.jpg)

**Result:** passed. `desk` gets the *Publish* task. This is the point that had not been tried in the demo before: the
task is addressed to **Your role on a shift**, and it reaches the desk user. A live message announces new tasks.

![My work of the desk user with a Publish task and a Take down task for their role on a shift](../../../assets/newsroom-browser-test/08-desk-my-work.jpg)

![The Publish dialog with Publish now, Schedule and Send back](../../../assets/newsroom-browser-test/09-publish-dialog.jpg)

Each way out of the dialog was tried:

| Path | What happened |
| --- | --- |
| **Publish now**, with *Ask about taking it down later* | The public page answered 200. A *Take down* task reached the desk. After **Take down** the public page answered 410 |
| **Send back** with a reason | The post became *Returned* and the project went back to *In production*. The content stayed *Accepted* and the writer got no new task. The moderator, who owns the post, got a new *Hand in* task. After hand-in and approval, the desk got *Publish* again |
| **Schedule** | The public page answered 404 before the chosen time and 200 at that time. The project became *Published* |

The public addresses were checked by HTTP request.

![The Take down dialog](../../../assets/newsroom-browser-test/11-take-down-dialog.jpg)

![The Publish dialog with a time filled in for Schedule](../../../assets/newsroom-browser-test/10-publish-schedule.jpg)

After a send back, the new *Hand in* dialog does not mention it or give the reason. The reason is in the post's history.

![The Hand in dialog after a send back, with no word about the reason](../../../assets/newsroom-browser-test/13-hand-in-after-send-back.jpg)

The live message about a task stayed on the screen after the task was answered:

![The Contents page with a message about a Take down task that was already answered](../../../assets/newsroom-browser-test/12-stale-toast.jpg)

## 5. Only the person asked may answer

**Do:** copy the address of another person's task and open it as `member`.

**Result:** passed. The dialog says only *This question is not waiting for you.* The request behind it answered 404.

![The refusal that a member sees for another person's task](../../../assets/newsroom-browser-test/14-member-refused.jpg)

`member` still saw six project titles in **My work**, listed for the member's unit. The test did not check whether that
is intended.

## 6. Overdue

**Result:** passed. The swim team's task shows **Overdue** in the moderator's **My work** (see the screenshot in
[step 3](#3-a-decision)). The test did not answer it.

## 7. Locks

**Do:** open the bakery story's content while the writer holds its lock. Then run `demo.ps1 unlock`.

**Result:** passed. The page shows a banner with the holder and the end of the lock, and the desk user cannot edit the
values. The holder is shown **as an internal id**, not as a name.

![A content page with the lock banner](../../../assets/newsroom-browser-test/15-lock-banner.jpg)

`unlock` answered 200. The open page had not changed after about five seconds. After **Refresh** the banner was gone,
and the history records the forced unlock with its reason.

![The same content page after the unlock and a refresh](../../../assets/newsroom-browser-test/16-lock-removed.jpg)

## 8. Processing times

**Result:** passed. A project's end time is its approval time plus the processing time of its Section, or else of its
press. The tram project, in the Section Local News, was due three days after approval. A project of the Sport desk was
due one minute after approval, as the demo sets it up to produce an overdue task.

## 9. Elsa Studio

**Do:** open Studio from the demo's links page as `acme-admin`, in English and in Arabic.

**Result:** passed. The definitions list shows the five demo workflows.

![The workflow definitions in Elsa Studio](../../../assets/newsroom-browser-test/17-studio-definitions.jpg)

A shipped workflow opens read-only.

![A shipped workflow open in read-only mode](../../../assets/newsroom-browser-test/18-studio-shipped-read-only.jpg)

In Arabic the runs list is laid out from right to left. Some texts stay in English.

![The list of workflow runs in Arabic](../../../assets/newsroom-browser-test/19-studio-runs-arabic.jpg)

## 10. The press filter

**Do:** open Studio as `sportlead`.

**Result:** `sportlead` sees three definitions (`newsroom-run-content`, `newsroom-run-post` and `sport-run-post`) and
nothing of Harbor City News. The **runs list is empty**.

![The empty list of runs of a user with rights for one press](../../../assets/newsroom-browser-test/20-studio-press-user-runs.jpg)

That matches the Elsa module's documentation: a user with rights for one press does not get runs in the list, and opens
a run from the post's **Workflow** panel (step 12). The demo's description of this step still says that the user sees
Harbor Sport's runs, so that sentence is out of date.

:::caution
The demo turns the press filter on to show it. The walkthrough says it is
[not approved for production](/tutorials/newsroom-walkthrough/#switches-this-demo-changes).
:::

## 11. Public site and classic flow

**Result:** the four published stories answered 200 in English and in Arabic, with the right language and text
direction, and their picture loaded. Of the five public addresses of the classic stories, the *published* one answered
200 and the other four 404, as expected. These were HTTP checks. The five classic **project** pages were not opened one
by one.

![A public story in Arabic](../../../assets/newsroom-browser-test/21-public-story-arabic.jpg)

On the Arabic pages, the browser tab's title (`<title>`) stays in English.

## 12. The Workflow panel

**Do:** open a run's post in the ContentDesigner studio and its **Workflow** pane.

**Result:** passed. `acme-admin` sees the project's facts and every step of the run, including the loop of the send
back.

![The Workflow panel as the tenant administrator sees it](../../../assets/newsroom-browser-test/22-workflow-panel-admin.jpg)

**Diagram** opens Elsa's viewer, read-only.

![The read-only diagram of a run](../../../assets/newsroom-browser-test/23-workflow-diagram.jpg)

`sportlead`, on the swim team's post, sees the steps and **Diagram**, but no project facts. The other panes of the
studio answer 403, because this account has no ContentDesigner right.

![The Workflow panel as a user with rights for one press sees it](../../../assets/newsroom-browser-test/24-workflow-panel-press-user.jpg)

## 13. The workflow switch

**Do:** run `demo.ps1 switch-off`, approve one more proposal, then run `demo.ps1 switch-on`.

**Result, switched off:** the writer's lock was released. The content's history gives the reason: *the workflow commands
were switched off*.

![A content page after the switch released its lock](../../../assets/newsroom-browser-test/32-switch-off-lock-released.jpg)

A proposal approved while the switch was off got a workflow run, which waited (checked with Elsa's API). The project
stayed *Approved*.

![A project that waits while the workflow switch is off](../../../assets/newsroom-browser-test/33-switch-off-run-waiting.jpg)

The page says that no workflow has reported yet and offers to ask again. It does not mention the switch, so a reader
may think the workflow service failed. The button was not pressed in this state.

**Result, switched on:** the same run went on by itself. The project became *In production*, the *Hand in* task arrived
as a live message, and there was still only one run.

![The same project after the switch was turned on again](../../../assets/newsroom-browser-test/34-switch-on-run-continues.jpg)

The walkthrough also says that, while the switch is off, the posts of the runs follow the manual rules again. This test
did not check that.

## Post kinds for writers and desk users

**Result:** passed.

- `desk`: the list of kinds loads, the Desk view shows *Newsroom story*, and **New post** offers *News* and *Newsroom
  story*. The desk user did not try to create the post.

![The New post form of the desk user](../../../assets/newsroom-browser-test/25-desk-new-post.jpg)

- `writer`: both kinds are offered. A *Newsroom story* draft was created.

![The writer's new draft](../../../assets/newsroom-browser-test/26-writer-draft.jpg)

- **Edit values** loads the form of that kind, with its *Headline* field.

![Editing the values of the writer's draft](../../../assets/newsroom-browser-test/27-writer-edit-values.jpg)

The draft page shows the owner and the press as internal ids.

## A project whose workflow never started

If the workflow service cannot start a run, it retries, then gives up. The project then stays *Approved*. NewsRoom's
project page can ask for the workflow again.

### How the test caused it

On the demo data only:

1. Unpublish the workflow `sport-run-post`. The test used Elsa's API,
   `POST /api/elsa/elsa/api/workflow-definitions/sport-run-post/retract`. The **Unpublish** item in Studio's menu did
   nothing on one try, which was not investigated.
2. As `moderator`, approve a Sport proposal and choose *Sport post with decisions*.

The project stayed *Approved*. One message arrived in the queue `integration.elsa.core.dead` of the demo's message
broker.

### What each person sees

`moderator` sees the explanation and no button.

![The stuck project as the moderator sees it](../../../assets/newsroom-browser-test/28-stuck-moderator.jpg)

`sportlead` is told that the project is not open to them. This account may manage the newsroom for Sport but has no
right to see the project, and asking again needs both. A reviewer who clicked a *Ready for desk* item in **My work** got
the same page.

![The page of a project that is not open to the user](../../../assets/newsroom-browser-test/29-project-not-open.jpg)

`acme-admin` sees the explanation and **Ask for the workflow again**.

![The stuck project with the button to ask for the workflow again](../../../assets/newsroom-browser-test/30-stuck-admin-button.jpg)

### What happened next

**Result:** passed.

1. The workflow was published again. After 30 seconds the project was still *Approved*: it does not recover by itself,
   as the page says.
2. `acme-admin` pressed the button. The page answered *Asked. The project changes when the workflow reports on it.*

![The message after asking for the workflow again](../../../assets/newsroom-browser-test/31-stuck-asked-again.jpg)

3. The project became *In production* with **exactly one run** (checked with Elsa's API).
4. Asking again by API answered 409, and there was still one run. The queue of dead messages still held only the first
   one.

## Findings

None of these was fixed during the test.

| # | Finding | Where |
| --- | --- | --- |
| 1 | People appear as internal ids instead of names: assignee, owner, creator, lock holder, history entries and the **Assign to** box. A post's page also shows its press as an id, while the list shows the name | Contents |
| 2 | After **Send back** at *Publish*, the new *Hand in* dialog says nothing about it or its reason. This may be how the shipped workflow is meant to work | Elsa, shipped workflow |
| 3 | The message *A decision is waiting for you* stays after the task is answered | My work and live messages |
| 4 | After **Take down**, NewsRoom's list of projects still says *Published*, while Contents says *Awaiting desk reapproval* and the public page answers 410 | NewsRoom |
| 5 | With the workflow switch off, a waiting project reads like a failed one and offers to ask again. The text does not mention the switch | NewsRoom project page |
| 6 | `member` sees six project titles of the member's unit in **My work**. Not checked whether this is intended | My work |
| 7 | Arabic public pages have an English `<title>` | Public site |
| 8 | In Studio's runs list, as `sportlead`, the labels of the filter buttons overlap their icons | Elsa Studio |
| 9 | Some 404 and 403 errors appear in the browser console on Contents pages. Not investigated | Contents |
| 10 | The demo's description of step 10 is out of date | Module.NewsRoom, demo |

## What was not tested

- The question that hands a review over to another person.
- Finishing the overdue Sport run.
- Creating a post as the desk user.
- Publishing or editing a workflow in Studio's screens.
- The application itself in Arabic. Arabic was checked in Studio and on the public site only.
- The five classic project pages, one by one.
- The manual rules while the workflow switch is off.
- A narrow or phone-sized window.
- Automated tests, and databases other than PostgreSQL.

## State of the demo afterwards

The demo data keeps the actions of the test: answered tasks, extra approved proposals and their runs, and the writer's
draft. `sport-run-post` is published again and the workflow switch is on. To start from clean data, use
`demo.ps1 reset -Force`, which **deletes** the demo data, then `demo.ps1 start`.
