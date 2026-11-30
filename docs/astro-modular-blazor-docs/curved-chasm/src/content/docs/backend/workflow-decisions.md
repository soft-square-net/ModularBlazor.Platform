---
title: Workflow problems and decisions
description: The gaps and problems found while building the content-type workflows, with the symptom, the cause, the options weighed, what the user chose and when, and whether each is resolved or still open.
sidebar:
  order: 25
---

This page records **why** the workflows behave as they do. Dates are the day of the choice. Quoted words are the
user's own. **Default** means a stricter choice that the plan proposed; it applies because the user approved the steps
with these defaults and has not said otherwise.

State on 2026-11-29. To change a choice, see [How to change these choices](/backend/workflow-settings/).

## The approvals

| Date | The user's words | What it approved |
| --- | --- | --- |
| 2026-11-29 | "approved" | The plan: Elsa decides the process, Content keeps the record |
| 2026-11-29 | "Yes, several" | One tenant can hold several presses, so a press filter inside the tenant is required |
| 2026-11-29 | "do the best recommended for our plan" | After the trial: fix the permission gap, and give ordinary viewers a trimmed timeline. The trial session read it as covering these two only |
| 2026-11-29 | "go to Steps 2–5" | Steps 2 to 5 with the trial's changes, and the defaults G1 to G4 and O2 to O5 (as the trial session read it). Step 5 still needs a design document first. Merging, tagging and releasing were not covered |
| 2026-11-29 | "Studio's Arabic and right-to-left support: approved" | Arabic Studio as its own work item, before step 4 ships Studio |

## Access and safety

### A grant for one press opened the whole workflow API

- **Symptom:** a `workflow.view`, `design` or `run` grant limited to one press or category worked across the tenant's
  whole Elsa API. Found by reading the code; whether anyone held such grants was not checked.
- **Cause:** the module asked "does the caller hold this permission?", which is true for a grant in any scope.
- **Options:** fix it at once on `main`; or wait for the press filter, which closes it only when switched on.
- **Chosen:** fix it at once (2026-11-29, "do the best recommended for our plan").
- **Resolved:** Module.Elsa #12. The API needs the right for the whole tenant. Press holders get in only while the press
  filter is on.

### Elsa's viewer shows everything about a run

- **Symptom:** the read-only viewer returns the whole run state and the whole definition: inputs, outputs, expressions
  and literal values.
- **Cause:** that is what the viewer's calls return. "Read only" does not mean "limited".
- **Options:** everyone who may see the post gets Elsa's viewer; or ordinary viewers get our own trimmed timeline.
- **Chosen:** the trimmed timeline; Elsa's diagram only for holders of a workflow right over that press (2026-11-29).
  This changes the plan's preview point for ordinary viewers.
- **Resolved** in step 2: [the timeline](/backend/decision-tasks/#showing-a-run-to-people-who-may-see-its-record) gives
  step names, kinds, statuses and times only. ContentDesigner's Workflow panel shows both views (step 4c).

### The viewer's token worked in other modules

- **Symptom:** the viewer's token had scope `api`, so other modules accepted it as that user.
- **Cause:** the viewer shared the general API scope.
- **Resolved** in step 2: its own scope `elsa.view` and audience `modular-elsa-viewer`, accepted on Elsa's API only, and
  there only on routes that read. The gate does not limit it to one run, and the same user can still sign in with
  another client.
- **Widened by one request** after step 4c, approved by the user ("Yes, only that check", 2026-11-30): the token is also
  accepted on `GET /api/content/run-records/{type}/{id}/runs/{runId}`, so that the press filter can ask Content with it.
  The answer is yes or no. Every other address outside Elsa's API still refuses the token. See
  [A press and a post's run](/backend/workflow-scopes/#a-press-and-a-posts-run).

### G1: a press check does not keep a run to its own post

- **Symptom:** the plan said checking the press limits the shared service account to its own post. It only limits it to
  posts of the same press.
- **Options:** check the press only; or also require the post's run ID.
- **Chosen:** default G1. **A command's run ID must equal the run ID stored on the post.** A content must belong to
  that post. The engine supplies run ID and press; they are never activity inputs. A run is bound to a post once, only
  for the draft of the NewsRoom project it was started for.
- **Resolved:** Content #23 checks it; Module.Elsa #15 supplies it from its own record of the run.

### G2: editable workflows must not move rights

- **Symptom:** a press admin who can edit a workflow could remove the review step or make themselves the approver, and
  the service account would carry it out.
- **Chosen:** default G2. A command that follows a person's decision is checked against **that person's** rights.
  Commands with no person behind them are a short list. A press can change order and routing, not who may approve or
  publish.
- **Resolved:** Content #23, then tightened after its review (the two problems below).

### A decision was not tied to what was decided

- **Symptom:** a publisher's "OK" to any question could be wired to `publish`, using their right. Found in the review of
  step 3.
- **Cause:** Content receives who decided and a task ID. It cannot know what the person was asked.
- **Options:** Content checks more; or the engine binds the question to the action where authors cannot edit it.
- **Resolved** in step 4a: ask-and-act is one activity. The module writes the question, stores what the answer allows,
  builds the command from the task and the answer, and uses the task's ID as the command ID. Content needed no change.
  A second refusal in Content of an already used task ID is an optional extra that was **not built**. Content still
  trusts the engine about who decided.

### The engine could assign a reviewer more freely than a person

- **Symptom:** a run's `assign` could replace or remove the reviewer of a post in review with less right than by hand,
  and with no person at all. It could also move a draft into review.
- **Options:** require what the manual rules require; or accept it as routing.
- **Chosen:** 2026-11-29, "Yes, fix it".
- **Resolved:** Content #23. A draft is never assigned. Replacing or removing a reviewer needs a person with
  `content.assign` **and** `content.transfer`. **Effect:** when a reviewer's shift ends, the workflow can no longer pass
  the review on by itself; it asks a person.

### The two-step draft takeover

- **Symptom:** with no person behind it, the engine could first mark a draft **Processed** (when no required content was
  open), which locks the owner out, and then assign it into review. The earlier fix had closed only the direct route.
- **Cause:** `mark-processed` and `assign` were each allowed without a person.
- **Options:** require the writer's own confirmation or close it another way; or accept it as routing.
- **Chosen:** first "Leave for step 4" during step 3, then 2026-11-29, "Yes, in step 4". **The per-tenant switch stays
  off** until step 4 is installed.
- **Resolved:** Content #24. Without a person, `mark-processed` is refused while the owner may still edit the post, and
  another person's decision gets 403.

### The press filter gave press users every "system" workflow

- **Symptom:** with the filter on, a press user with `workflow.view` could read and export every `system` definition. A
  definition **without a label counts as `system`**, so the tenant's own older workflows were included.
- **Cause:** `system` meant both "shipped with the module" and "belongs to the whole tenant".
- **Options:** keep all `system` definitions readable; or only the shipped ones, besides the press's own.
- **Chosen:** 2026-11-29, "Yes, only shipped".
- **Resolved:** Module.Elsa #16, merged on 2026-11-29.
- **Side effect:** when the tenant's own `system` workflow runs for a press's post, the press can read the run but not
  its definition, so Studio cannot draw the diagram for them. The Workflow panel (step 4c) then shows the timeline and no
  diagram button.

## State and process

### After a run ended, the post was stuck

- **Symptom:** a published post of a run could be unpublished but not published again after a correction, and a killed
  run's post was stuck. Found in the review of step 3.
- **Cause:** the manual steps were refused whenever the post had a run ID, ended or not. A post binds to one run only.
- **Options:** only workflow commands for ever; or manual rules again once the run is over.
- **Chosen:** 2026-11-29, "Yes, manual again". Only the workflow changes state **while the run is live**.
- **Resolved:** Content #23. A run is over when its NewsRoom project is killed or finished. Afterwards the run may only
  unschedule, unpublish and release locks. A schedule made by a **killed** run is not published on its own.

### Still open around the end of a run

| Problem | Cause | State |
| --- | --- | --- |
| A held schedule looks like any other | No page or API field marks it | Open |
| A run that faults or is cancelled while its project stays open keeps the post | Content learns of the end only from NewsRoom's events | Open |
| A finished run could still take down or unschedule something a person did later | The run keeps these two commands, with a publisher's decision and the current version | The default workflows take back only the publication they asked about |
| "Finished" relies on NewsRoom putting a post in one project only | The end is read from the run's own project | True in today's code |

### G3: what happens when Elsa is down

- **Chosen:** default G3. A live run's post does not change state without Elsa. Taking a published post down by hand
  stays possible for those who may do it today.

### G4: running workflows cannot move to per-tenant storage

- **Symptom:** "posts in progress finish on their current workflow" conflicts with per-tenant storage, because their
  instances are in the one central database.
- **Options:** drain first (stop approvals, finish or cancel what runs, then switch); or run the old central store beside
  the new ones until it is empty.
- **Chosen:** default G4, drain. Running both is built only if a live deployment cannot drain.
- **State:** the steps are written ([how to switch](/backend/workflow-settings/#one-engine-per-tenant)), **not
  rehearsed**.

### The plan's smaller questions

| # | Question | Default in use | Where it stands |
| --- | --- | --- | --- |
| O2 | May workflows call outside web addresses? | No | Enforced **only while the press filter is on**. With the filter off, Elsa's web activities are available |
| O3 | When does an unused lock expire? | 30 minutes without activity | A setting |
| O4 | Separate tasks for SEO and translation? | No: one task per content item | The default workflows |
| O5 | Is "Processed" a visible state? | Yes | Built |

### Choosing a workflow changed who manages what (step 4b)

- **Cause:** workflows are now listed per press, so the right to manage a list follows the press. Before, a unit's binding
  decided what ran.
- **Effect:** the gains and losses in [Step 4b](/backend/workflow-changes/#step-4b-choosing-the-workflow-newsroom-10-moduleelsa-17).
  NewsRoom #10 lists them, and the user merged it on 2026-11-29.

## Studio

| Symptom | Cause | Resolution |
| --- | --- | --- |
| Sign-in failed with 400 | Studio's default scopes include `offline_access`, and the settings were added to them | Studio sets exactly the configured scopes |
| Framed Studio never signed in and showed 401 | .NET's script skips the first silent sign-in inside any frame | `framed-signin.js`. Check it again on every .NET upgrade |
| A signed-out Studio went to a broken address | The fallback pointed at the site root | The fallback stays under `/studio/elsa/` (step 2) |
| Arabic showed English, left to right, with Hijri dates | The packages carry no translation or right-to-left setting; `ar-SA` is Hijri | Module.Elsa #14, merged on the user's "Yes, merge it" |

## Smaller problems

### Cancelling a run left its questions open

Elsa raises no "activity cancelled" when it cancels a suspended run. Tasks are now also withdrawn when the run is saved
as finished. **Resolved** in step 2.

### The `1.0.0-preview.11` tag was missing

- **Symptom:** the module's build could not pass, because the preview.11 packages did not exist.
- **Cause:** the tag had been reported as created but was not on GitHub. Why was not established.
- **Options:** wait for the tag; or build step 3 against packages made locally, with its pull requests left as drafts.
- **Chosen:** 2026-11-29, "Yes, tag main". When checked right after, the tag was already on the proposed commit, under
  the user's name, so nothing more was pushed.
- **Resolved:** the packages were published to GitHub Packages (not nuget.org), and the build passed on a rerun.

### Flaky tests

| Test | Cause | State |
| --- | --- | --- |
| ContentDesigner `StudioAssetLinksTests`, the picture link test (failed 10 of 40 runs) | It counted the notices before the notice was raised | **Fixed** in ContentDesigner #19; then 40 of 40 runs passed. No product code changed |
| Platform, the tenant seed reconciler event test (failed in some full runs, passed alone) | Probably timing under load: it waits about 5 s. Not proven | **Open** |

### An approved project whose workflow never started

- **Symptom:** a project stayed approved and no workflow ran, also after the configuration was fixed.
- **Cause:** the approval event is published once. Elsa lacked its addresses, the host retried five times and
  dead-lettered the event. NewsRoom sent nothing again while the binding resolved.
- **Chosen:** part of "Fix all four".
- **Resolved:** NewsRoom #9 adds **Ask for the workflow again**. From reading Elsa's code, a second ask starts no second
  workflow; this was not run.

### The "Ready for desk" link refused people

- **Symptom:** the desk or a reviewer opened the item from My work and was refused.
- **Cause:** My work builds one address per item type and lists unit items to all unit members, but not all of them may
  open the project.
- **Resolved** without adding rights: NewsRoom #9 explains where post work is and links to Contents. A direct link to the
  post needs a change in Content, and a different link per viewer needs one in the platform. Neither is approved.

## Open items

None of these is decided or approved.

| Item | Needed before |
| --- | --- |
| With the filter on, whole-tenant `workflow.view` and `workflow.run` read more of runs than before ([who gains](/backend/workflow-scopes/#who-gains-and-who-loses)). It was reported after 4a, with no approval recorded | Switching the filter on |
| With the [post check](/modules/newsroom/elsa-press-filter/#the-post-access-check), a press user still reads [more of a run](/modules/newsroom/elsa-press-filter/#what-a-passing-user-reads) than the Workflow panel shows, and reads a [run with no post](/modules/newsroom/elsa-press-filter/#runs-with-no-post) of its press's own definition on the press right alone | Switching the filter on |
| Scheduled unpublish is offered only after **Publish now**, not after **Schedule**. The plan listed scheduled unpublishing without this limit | A review of 4a's choice |
| A decided `accept` can take a draft, which nobody can do by hand | A decision |
| A content task's `assign` was not compared with the manual rules | A review |
| A "role" in a decision task is a permission granted by a **running shift**; a standing grant does not count. Built so in step 2 and marked "to confirm" | A confirmation |
| The system default processing time of 24 hours was chosen while building step 3 | A confirmation |
| The My work title of a decision task is English on Arabic screens | A contract change |
| The English left in Studio, and a native speaker's review of the Arabic | Shipping Studio |
| Browser checks of 4a in both languages, a run against real modules and a rehearsal of the drain | Switching anything on |
| A run workflow waits while `commandsOnly` is off, and the project page only says that no workflow has reported | Listing a run workflow in a real tenant |
| A one-press admin's menu also lists Workflow bindings, Routing rules and Workload. The pages were not opened as that user | A review |
| Neither 4b pull request had an independent review | Installing 4b |
| If a start fails after the run record is written and the binding then changes, the old record stays (from reading, not reproduced; the 4b hand-over does not mention it) | A review |
