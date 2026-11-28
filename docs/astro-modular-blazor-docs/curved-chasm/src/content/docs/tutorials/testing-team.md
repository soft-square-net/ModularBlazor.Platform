---
title: 4. Test the newsroom with a team
description: Build a test team of real newsroom roles, then run four scripted tests step by step - a news item's whole life, a shift's life and handover, a user's day up to check-out, and when the Content Designer lets you arrange and publish.
sidebar:
  order: 4
---

The newsroom works only when the **right person** can do each step **at the right moment**, and nobody else can.
One administrator who holds every permission cannot test that. This page sets up a small team whose members each have
the rights of one job, and gives four scripts to run together. Every step names who acts, what they do and what must
happen. Many steps also say what must **not** be possible.

## The test team

The team has seven people. Each uses a separate browser profile (or a separate private window), and all of them are
signed in to the same tenant at the same time. A lead runs the scripts and writes down the results.

| Tester | Account | Standing rights | Shift role | Unit |
| --- | --- | --- | --- | --- |
| **Lead** (tenant admin) | `admin@` | `tenant-admin`, `access.grants.manage`, every manage permission, and `contentdesigner.read`, `.arrange`, `.publish` tenant-wide | | Department |
| **Managing editor** (ME) | `me@` | org admin, `editor-in-chief` position, `content.editor`, `content.manage`, `dynamicfields.manage` | | News Department |
| **Section head** (SH) | `head@` | `manager` position on Politics | `manager` (lead) | Politics |
| **Moderator** (MO) | `mod@` | `planning-desk` position on News, `content.author` on `daily-politics` | | News |
| **Writer A** (WA) | `wa@` | `content.author` on `daily-politics`, `newsroom.propose`, `dynamicfields.read` | `writer` | Politics |
| **Sub-editor** (SE) | `se@` | `dynamicfields.read` | `editor` | Politics |
| **Desk editor** (DK) | `desk@` | `dynamicfields.read` | `desk` | Politics |

To test routing, add a **Writer B** (`wb@`). Writer B has the same rights as WA and belongs to the Multimedia Section,
which has the tag `multimedia`. Set up the team with [tutorial 1](/tutorials/newsroom-setup/).
[Roles and permissions](/reference/roles-and-permissions/) explains each job and its rights.

:::caution[Use real roles, not admins]
Only the Lead may hold broad rights. A tester who holds more rights than their job needs hides the bugs this page looks
for. For example, a button shows when it should not, or a call answers 200 when it should answer 403.
:::

## The test environment

- **Stack.** Elsa's playground runs everything together:
  - identity, the gateway and the client;
  - a `core` pool with Organization, Shifts, DynamicFields, Content and NewsRoom;
  - the `workflow` pool with Elsa.

  Add ContentDesigner to the core pool. Add the [Site](/modules/site/) module if you test the public page.
- **Settings for testing.** These values keep you from waiting on the clocks:

  | Setting | Test value | Normal |
  | --- | --- | --- |
  | `Content:Newsroom:WorkflowOwnsAssignment` | `true` | `false` |
  | `Elsa:Newsroom:ReviewerRole` | `editor` | empty |
  | `Elsa:Newsroom:ReviewerDelay`, `ManagerDelay` | `00:00:30` | 5 minutes |
  | `Content:Newsroom:ReviewHandoverGrace` | `00:01:00` | 10 minutes |
  | Shifts `CheckoutGrace` (per unit, `PUT /api/shifts/units/{id}/attendance`) | 2 minutes | 15 minutes |
  | Shifts `AbsentAfter` (per unit, same call) | 20 minutes | 1 hour |

- **Two shifts for Politics.** Create both from a template:
  - **Shift 1** starts 10 minutes from now and lasts 40 minutes.
  - **Shift 2** starts when Shift 1 ends.
  - The rota of both is SH (`manager`, lead), WA (`writer`), SE (`editor`) and DK (`desk`).
  - Publish both shifts.
- **Record the results.** For each step, write Pass or Fail, the time and the tester. For a failure, also write the
  screen and the answer (the status code and the message). A wrong answer is as much a failure as a missing one.

## Test 1. A news item from proposal to takedown

**Goal:** one story goes through every state, and at each step only the right person can move it.

**Before you start:** Shift 1 is running, and SH, WA, SE and DK have checked in. Test 2 covers check-in itself.

:::note[Who owns the post]
In the NewsRoom flow, Content creates the draft post **as the moderator who approves the proposal**, so MO owns the
post. The owner adds contents, edits the post's own values and submits the post. Writers work on the **contents** that
the workflow assigns to them.

A writer who is not the owner, the assigned reviewer or the Desk cannot add a content to the post or edit its values.
Check this rule as part of the test. It is not a bug.
:::

| # | Who | Do | Expect |
| --- | --- | --- | --- |
| 1.1 | WA | Go to **NewsRoom → My proposals → New proposal**. Enter a title, an image and a body; choose unit Politics and category `daily-politics`. Select **Save draft** | The proposal is saved as Draft. MO's queue does not show it |
| 1.2 | WA | Empty the title, then select **Submit** | 422. The problem shows under the title, and the proposal is still Draft |
| 1.3 | WA | Fill in the title, then select **Submit** | Submitted. WA can no longer edit it |
| 1.4 | MO | Open the proposal from the **Moderation queue**. Check the **Moderation board** | The board shows it in Submitted. The queue lists it, oldest first |
| 1.5 | DK | Open `/newsroom/queue` | Nothing, or 403: DK does not moderate |
| 1.6 | MO | **Return** the proposal with a note | Returned. WA sees the note in My proposals |
| 1.7 | WA | Change the body, then select **Submit** again | Submitted |
| 1.8 | MO | **Approve** it with one line: kind `post.news`, Section Politics, category `daily-politics` | Approved. A **post project** appears on the **Project board** in Approved. It moves to **In production** within seconds, because the workflow filed it |
| 1.9 | Lead | Open the post in Contents Management | The post is Draft, its `headline` is the proposal's title, its unit is Politics, and its owner is MO |
| 1.10 | WA | On the post page, look for **New content** | Not offered: WA does not own the post |
| 1.11 | MO | On the post page, select **New content → Paragraph** | The content item page opens. After `ManagerDelay`, the workflow assigns the content to the checked-in `writer` with the least work, which is WA. The content shows in WA's **My work** |
| 1.12 | WA | Open the content from My work, write the paragraph, then select **Submit** | Submitted |
| 1.13 | SE | Open the content and look for **Accept** | No button: the review steps of a content need `content.publish` |
| 1.14 | DK | Open the content, then **Return** it with a note | Returned. WA sees the note |
| 1.15 | WA | Edit the content, then select **Submit** | Submitted |
| 1.16 | DK | **Accept** the content | Accepted. The accepted revision is pinned |
| 1.17 | MO | On the post, select **Edit values**. Leave a required value empty and save. Then select **Submit for review** | The values save. The submit is refused with 422, which names the empty value |
| 1.18 | MO | Fill in every required value (headline, image, author, date and so on), then select **Submit for review** | Submitted. The project goes to **Ready for desk**. WA has no **Edit values** or **Submit** button on this post |
| 1.19 | SH | Look for **Accept into shift** | Not offered, and 403 through the API: the workflow owns assignment, so it accepts and assigns |
| 1.20 | (wait) | Wait for `ReviewerDelay` | The post is Accepted, then In review, and assigned to **SE**. The workflow never assigns the owner |
| 1.21 | SE | **Return** the post with a reason | Returned. The project goes back to In production |
| 1.22 | MO | Fix the post, then select **Submit for review** again. Wait for the reviewer | In review, assigned to SE again |
| 1.23 | SE | **Approve** the post | Approved. **Nothing is published** (`newsroom-post` version 2) |
| 1.24 | DK | **Schedule** the post for 5 minutes from now | The post and the project are **Scheduled** |
| 1.25 | DK | **Unschedule** the post | The post is Approved again, and the project goes back to Ready for desk. Nothing publishes the post |
| 1.26 | DK | Select **Publish now** | Published. The project goes to **Published**, and the proposal's author is told |
| 1.27 | anyone | Open `/news/{slug}` on the site host, or call `GET /api/content/public/resolve?prefix=news&slug=...` | The published page (200, `found`) |
| 1.28 | DK | Select **Edit values** and change the summary | The post is **AwaitingDeskReapproval**. The public page still shows the old summary |
| 1.29 | DK | Select **Publish now** | **403** without `content.editor`: DK edited the post, so the self-publish rule applies. Grant DK `content.editor` on `category:daily-politics` and publish again. The new summary is public |
| 1.30 | DK | Select **Unpublish… → Takedown** and add a note | Every address answers **410** (`gone`), and `public/{publicId}` answers 404. The project **stays Published** |
| 1.31 | DK | Publish the post again | The addresses answer 200 again |

**Negative checks.** Run these at any point in Test 1:

- WA cannot approve, schedule or publish.
- SE cannot publish.
- Nobody but the workflow can set the post's unit: `PUT /posts/{id}/unit` answers 403.
- A writer who is not checked in to the shift sees the studio as read-only.

**Variants:**

- Approve one proposal as **two lines** (news now, video later). Check that this creates two posts and two projects.
- Approve with a category that Politics does not serve, and check that the project goes to **Needs moderation**. Then
  MO's **fix** moves it back to In production.
- **Kill** a scheduled project, and check that its post is no longer scheduled.

## Test 2. A shift's life and the handover

**Goal:** a shift is planned, staffed and closed by the rules, and unfinished work moves to the next shift.

| # | Who | Do | Expect |
| --- | --- | --- | --- |
| 2.1 | SH | In **Shifts → Templates**, create a template for Politics: a start time, 40 minutes, slots `manager` 1, `writer` 1, `editor` 1 and `desk` 1, and default members | Saved. A default member who is not a member of Politics, or of a unit above it, is refused |
| 2.2 | SH | **Clone** the template to today | A **Draft** shift, with a warning for each person left out |
| 2.3 | SH | Remove the lead, then select **Publish** | Refused: a published shift needs exactly one lead |
| 2.4 | SH | Put the lead back, then select **Publish** | Published |
| 2.5 | WA | Before the shift starts, open the studio of a Politics post | Read-only: WA has no shift rights before check-in |
| 2.6 | WA | In **My shifts**, select **Check in** more than 30 minutes before the start | Refused: too early |
| 2.7 | WA | Check in within 30 minutes of the start | Checked in with status **present**. The studio opens for editing |
| 2.8 | SE | Check in 15 minutes after the start | Status **late** |
| 2.9 | (clock) | DK does not check in during the first 20 minutes of the shift (`AbsentAfter`) | DK is marked **absent** |
| 2.10 | SH | Check DK in by hand. The lead or a manager may do this | DK is checked in, by SH |
| 2.11 | MO, WA | Give WA a content, as in steps 1.11 and 1.12, and leave it In progress | The content is WA's, in this shift |
| 2.12 | SH | Write the **handover** note | Saved and shown on the shift |
| 2.13 | SE | Take a review, as in step 1.20, and leave it In review | The review is SE's |
| 2.14 | (clock) | Wait for the shift to end, then for the grace | Everyone still checked in is **checked out automatically**. The shift is **ended**, and its grants end. The studio shows WA "Your shift ended" |
| 2.15 | (workflow) | Shift 2 is running, and WA has checked in to it | WA keeps the content, because they are working in a running shift. If WA has not checked in to Shift 2, the content goes to the `writer` with the least work who is checked in there |
| 2.16 | (clock) | SE is not on Shift 2. Wait for `ReviewHandoverGrace` | Content hands the post back to the queue, and the history says "handed over". The workflow assigns a reviewer from Shift 2 |
| 2.17 | SH | Check out of Shift 2 by hand, before it ends | Status **left-early**. SH's rights end at once |

**Also check:**

- The shift's times show in the unit's time zone.
- Changing a role's permissions changes the grants of every shift that has not ended.

## Test 3. A user's day, up to check-out

**Goal:** a new person's rights appear and disappear exactly when they should.

| # | Who | Do | Expect |
| --- | --- | --- | --- |
| 3.1 | Lead | In identity admin, open Members and invite `new@` as `member` | Status Invited. `new@` cannot sign in to the tenant yet |
| 3.2 | new@ | Accept the invitation and sign in | Signed in. **My work** is empty. The NewsRoom menu shows only what they may use |
| 3.3 | Lead | In Organization, add `new@` as a person and as a member of Politics, with no position | Member. Items assigned to Politics, such as its projects, now show in their My work |
| 3.4 | Lead | Grant `content.author` on `category:daily-politics`, and `dynamicfields.read` | At once, without signing in again, **New post** works for that category, and only for that category |
| 3.5 | SH | Add `new@` to the next shift's rota as `writer` | Saved. The rota accepts them because they are a member of Politics |
| 3.6 | new@ | Before check-in, open the studio of a Politics post | Read-only |
| 3.7 | new@ | Select **Check in** | The studio opens for arranging. A content assigned to them shows in My work |
| 3.8 | new@ | Start changing the design. Then SH checks them **out** | Within 15 seconds, the studio shows "Your shift ended" and editing stops. The browser keeps the unsaved work |
| 3.9 | new@ | Check in again, before the shift ends | The studio opens again and offers the kept copy ("Use my copy") |
| 3.10 | (clock) | Wait for the shift to end, plus the grace | They are checked out automatically at the end plus the grace, and their rights end then. A member who checks out by hand more than 15 minutes after the end gets the status **overtime** instead |
| 3.11 | Lead | End the Politics membership | The unit's items leave their My work. If the membership ended on its end date, this happens at the next load |
| 3.12 | Lead | **Suspend** the member | Their refresh tokens are revoked, and they cannot get a new token for the tenant |

## Test 4. When the Content Designer lets you work

**Goal:** opening, arranging, editing text and publishing in the studio follow the person's rights and the project's
state.

These are the rules ([ContentDesigner](/modules/content-designer/#when-publish-is-allowed) has the details):

| Action | Allowed when |
| --- | --- |
| Open the studio | You hold `contentdesigner.read` |
| Arrange, save, apply templates, add contents | You hold `contentdesigner.arrange` on the post's unit, on a unit above it or tenant-wide. A post with no unit also needs `newsroom.moderate`, `content.accept` or `content.publish` |
| Edit text in place | Content lets you edit that value, as on the post page or the content item page |
| Publish the design | You hold `contentdesigner.publish` on the post and the checks pass. Also, the project is InProduction, ReadyForDesk or Published, or there is no project, or NewsRoom is not installed |
| Unpublish | You hold `contentdesigner.publish`. The project's state never blocks it |

| # | Who | Do | Expect |
| --- | --- | --- | --- |
| 4.1 | WA | While checked in, open the studio of a post whose project is in **Needs moderation** (its unit was cleared) | Read-only, with the reason "no-unit": unit rights do not reach a post that has no unit |
| 4.2 | Lead | Open the same post | Editable: a tenant-wide grant reaches it. A scoped grant would also need `newsroom.moderate`, `content.accept` or `content.publish` on the post's categories |
| 4.3 | WA | On a filed Politics post, drag a content, change a token, then select **Save** | Saved. The Activity pane shows the change |
| 4.4 | WA | On the canvas, edit the text of the paragraph WA is writing (In progress) | Content saves it as a new revision. A second tab open on the same post shows the change live |
| 4.5 | WA | On the canvas, edit the post's headline | Content refuses it, with the reason: WA does not own the post |
| 4.6 | WA | Leave a required value empty, then select **Check** | An error. The part gets a dashed outline, and selecting it narrows Problems to that part |
| 4.7 | Lead | Open the post of a project in **Needs moderation** and select **Publish** | Disabled. The strip names the state, and the API answers 409 |
| 4.8 | ME | Open a project that is **In production** and whose checks pass, then select **Publish** | The design is published |
| 4.9 | ME | Open a project that is **Scheduled** (step 1.24), then select **Publish** | Refused, 409 |
| 4.10 | ME | Open a project that is **Published** (step 1.26). Change a token, then select **Publish** again | Allowed: the design fix is published again. The post and the project do not change state |
| 4.11 | ME | Open the post of a **killed** project, then select **Publish** | Refused, 409 |
| 4.12 | Lead | Make NewsRoom unreachable for the designer, for example by blocking `/api/newsroom` at the gateway. Then select **Publish** | 503 with "try again". The design is never published silently |
| 4.13 | ME | **Unpublish** the design while the project is Scheduled | Allowed |
| 4.14 | WA | In the AMP view, add a block with an AMP issue, then select **Check** | Selecting the issue selects the block |
| 4.15 | WA | Switch the app to Arabic | The studio runs right to left, and the server's messages are in Arabic |
| 4.16 | WA | Open a content with an image in a Storage folder that WA cannot read | A placeholder and a note instead of a broken image |

## When a test fails

- A **403** means the caller lacks a permission on the right scope. Compare the member's page in identity admin with
  [Roles and permissions](/reference/roles-and-permissions/).
- A **409** means a state or version rule refused the call: another person moved the item, or the project's state
  blocks the action.
- A **422** means DynamicFields refused the values. The problems name the paths.
- A **503** means a module did not answer (NewsRoom, DynamicFields or Organization), or `NewsRoom:ApiBaseUrl` or
  `Content:ApiBaseUrl` is not set.
- If the workflow should take a step and does not, open the project's **Workflow status** pane and check that a
  workflow is bound. Then run Elsa's **dry run** (`POST /api/elsa/newsroom/dry-run { postId }`) to see where it waits.
