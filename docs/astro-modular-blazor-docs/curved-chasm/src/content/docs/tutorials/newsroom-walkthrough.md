---
title: Walkthrough Step by step a live test for Newsroom
description: Start a newsroom with ready-made data on your own machine, then follow one story from a proposal to the public page, role by role, checking each result.
sidebar:
  order: 5
---

This walkthrough gives you a working newsroom in two steps: one script starts the platform and fills it with fictional
data (two presses, **Harbor City News** and **Harbor Sport**), then you follow a story from a proposal to the public
page. Use it to try the newsroom, to check it after a change, or to show it to others. The classic walkthrough takes
about 15 minutes. A second part, [Workflows with decisions](#workflows-with-decisions), tries the Elsa workflows that
ask people to decide, the locks, the processing times and Elsa Studio.

For the full team test, with shift handovers and the things that must **not** be possible, see
[Test the newsroom with a team](/tutorials/testing-team/). To build a newsroom by hand, see
[Set up a newsroom](/tutorials/newsroom-setup/).

:::caution[Local development only]
The demo runs on your machine with development accounts and settings that work around open bugs. It also turns on
switches that are off by default, one of them not approved for production (see
[Switches this demo changes](#switches-this-demo-changes)). Do not expose it to a network, and do not reuse its accounts
or settings anywhere else.
:::

## The demo scripts

The scripts are in the **Module.NewsRoom** repository, in `script/demo`.

| File | What it does |
| --- | --- |
| `demo.ps1` | The only script you run: `start`, `shift`, `unlock`, `switch-off`, `switch-on`, `stop` and `reset` |
| `newsroomdemo.csproj`, `AppHost.cs` | The Aspire app host: identity, API, workflow engine, gateway and client |
| `install.ps1` | Uploads, configures and activates the modules, then installs their client parts |
| `seed.ps1` | Creates the organisation, presses, people, categories, content types, rights, shift, stories and workflow runs |
| `service-grants.ps1` | Gives each service client its rights in tenant `acme` |
| `shift.ps1` | Plans a new shift and checks the team in, when the current one is about to end. The new shift ends where the desk's next planned one starts, and its own older shift is checked out just before. When someone else's shift or draft holds the desk's time, or starts in under 15 minutes, it says which one and stops without an error. It never changes shifts it did not make |
| `stories.json` | The text of the public stories (English and Arabic), the newsroom items and the proposals |
| `images.ps1` | Draws the story pictures on your machine |
| `lib.ps1`, `common.ps1` | Shared sign-in, API and module helpers |

The modules it installs are Organization, Shifts, DynamicFields, Content, NewsRoom, Storage, Content Designer, Site and
Elsa.

## What you need

- Windows with Windows PowerShell 5.1 or later.
- Docker Desktop, running.
- The .NET 10 SDK.
- These repositories **side by side in one folder**, all on their latest `main`: `Platform`, `Module.Organization`,
  `Module.Shifts`, `Module.DynamicFields`, `Module.Content`, `Module.NewsRoom`, `Module.Storage`,
  `Module.ContentDesigner`, `Module.Site` and `Module.Elsa`.
- If the packages are not on your machine yet, a GitHub token that can read them, in the `GITHUB_PACKAGES_TOKEN`
  environment variable.

You do not edit anything in `Platform`. The script reads the identity and API ports from the web client's
`wwwroot/appsettings.json`, and runs the client ten ports below the API. With the standard settings:

| Service | Address |
| --- | --- |
| Newsroom application | `http://localhost:5070/login` |
| API and public site | `http://localhost:5080`, `http://acme.localhost:5080` |
| Identity | `http://localhost:5090` |
| Aspire dashboard | `http://localhost:16690` |

The addresses on this page use these ports. If yours differ, `start` prints the right ones. The API also needs the
port above its own (`5081`).

## Commands

Open PowerShell in `Module.NewsRoom\script\demo`.

```powershell
powershell -ExecutionPolicy Bypass -File .\demo.ps1 start
```

The first start builds the platform and the modules, publishes Elsa Studio, installs the modules and seeds the data. It
takes several minutes. When it ends, it prints the **demo accounts** and writes `demo-links.html`, a page with every
address you need.

| When | Command |
| --- | --- |
| First time, and every later start | `demo.ps1 start` |
| On the day you test or present (the platform must be running). It also takes the demo lock again | `demo.ps1 shift` |
| To see handover and overlap scenarios: `demo.ps1 shift-scenarios`. The first shift is checked out before the second is planned, and the closing shift is on the Sport desk | `demo.ps1 shift-scenarios` |
| To release the seeded lock: the tenant admin force-unlocks it, with a reason | `demo.ps1 unlock` |
| To turn Content's workflow switch of tenant `acme` off or on | `demo.ps1 switch-off`, `demo.ps1 switch-on` |
| When you finish (the data is kept) | `demo.ps1 stop` |
| To go back to fresh data | `demo.ps1 reset -Force`, then `demo.ps1 start` |

If the repositories are somewhere else, name their folder once. The script remembers it.

```powershell
powershell -ExecutionPolicy Bypass -File .\demo.ps1 start -ReposRoot D:\work\newsroom-repos
```

- **Shifts.** Staff have their working rights only while they are on a shift, and a shift lasts at most 24 hours.
  `shift` plans a new one and checks the team in when the current one has less than 6 hours left. `start` does the same.
- **Passwords.** The repository holds none for the demo team. The first start makes one on your machine and keeps it in
  `.data\`, which Git ignores. The editor and administrator accounts use the platform's development seed. `start` prints
  them all.
- **Data.** It is kept in its own Docker volume, `newsroomdemo-data`. `reset -Force` deletes that volume only.
- **Code changes.** The modules are built and installed on the first start. To test newer module code, run
  `reset -Force` and then `start`.
- **Older demo data.** The script cannot upgrade data from an older demo: run `reset -Force` first.

## The people

Every account belongs to the tenant `acme` and ends in `@modular.local`.

| Account | Who | Job in the walkthrough |
| --- | --- | --- |
| `reporter` | Rami Saleh | Proposes stories |
| `moderator` | Mona Haddad | Approves or returns proposals and chooses the workflow; owns the draft posts |
| `writer` | Wafa Karim | Shift role `writer`: writes the text that the workflow assigns |
| `desk` | Dina Farouk | Shift role `desk`: reviews in the classic flow, publishes and returns |
| `editor` | Erin Edwards | Shift role `editor`: reviews in the classic flow |
| `reviewer` | Rana Aziz | Shift role `reviewer`: reviews in the workflows with decisions |
| `manager` | Magdi Nasser | Manages the Local News section and its processing time; plans shifts |
| `sportlead` | Samir Nabil | Manages the Sport desk; `workflow.*`, `newsroom.manage` and `content.return` **for Harbor Sport only** |
| `member` | Maged Adel | No rights: for the "must not see" checks |
| `acme-admin` | Acme Admin | Tenant administrator |

The platform administrator `admin@modular.local` is also a tenant administrator of `acme`, with the workflow and
ContentDesigner rights, so that one account can try the designers.

### Service clients

Each service signs in as its own [client](/backend/auth-implementation/#service-clients), with a secret that `demo.ps1`
makes on your machine (`.data\secrets.json`). The identity service registers the connector clients from
`Identity:ServiceClients`.

| Client | Used by | Rights in `acme` |
| --- | --- | --- |
| `elsa-workflows` | The workflow engine only | `content.unit.assign`, `content.publish`, `shifts.view`, `newsroom.workflow`, `org.read`, `dynamicfields.read` |
| `organization-connector` | Organization's connector | None |
| `shifts-organization` | Shifts, to fill its unit cache the first time | None |
| `contentdesigner-service` | Content Designer: public pages and the publish gate | `newsroom.projects`, `dynamicfields.read` |

On older demo data, `start` makes the missing secrets and adds the missing grants. It takes nothing away: there,
`elsa-workflows` keeps the `newsroom.projects` grant it was first seeded with, until you remove it or reset the demo.

## Before you start

1. Run `start`, then `shift`.
2. **Use a separate browser profile, or a different browser, for each role.** Tabs and private windows of one profile
   share the sign-in, so a second sign-in changes who the first tab is.
3. In each window, sign in at `http://localhost:5070/login` with the organisation `acme`. The first load takes a few
   seconds. After sign-in you land on the technical **Client modules** page: wait for it to appear, then move on.
4. Open each role's page.

| Window | Open |
| --- | --- |
| Moderator | **NewsRoom > Moderation queue**, then **Project board** |
| Writer | **My work** |
| Desk | **Contents Management** |
| Reporter (optional) | **NewsRoom > My proposals** |
| Signed-out reader | `demo-links.html` |

## What the seed creates

The newsroom has one story at each stage, so you can start the walkthrough at any step.

```mermaid
flowchart LR
    P["Proposal<br/>waiting"] -->|moderator approves| A["Project"]
    A -->|workflow assigns| W["Writing"]
    W -->|writer submits| R["Review"]
    R -->|desk accepts| D["Ready for desk"]
    D -->|desk publishes| Pub["Published"]
    D -->|desk schedules| S["Scheduled"]
```

| Story | Stage | Used in |
| --- | --- | --- |
| Four stories with pictures, in English and Arabic | Published | Step 1 |
| Volunteers restore the lighthouse garden; Fishing co-op opens a direct shop | Waiting for the moderator | Step 3 |
| Night market returns to the old quay | Text assigned to the writer | Step 4 |
| Water works to finish ahead of plan | Text submitted | Step 5 |
| School garden feeds the lunch line | Approved, waiting for the desk | Step 6 |
| Marathon route announced for spring | Scheduled in five days | Step 2 |
| New bike lanes open on the waterfront | Published | Step 2 |

The seed also makes the data for the [workflows with decisions](#workflows-with-decisions):

| Where | Data |
| --- | --- |
| Presses | **Harbor City News** (categories Local and Economy) and **Harbor Sport** (Sport) |
| Processing times | Harbor City News 2 days, its Local News section 3 days; Harbor Sport 12 hours, its Sport desk **1 minute** (to get an overdue task) |
| Post workflows | Every press: *Desk flow (classic)* (`newsroom-post` version 2). Harbor City News: *Newsroom post with decisions* (`newsroom-run-post` 1), its default. Harbor Sport: *Sport post with decisions* (`sport-run-post` 1, a copy labelled for that press), its default |
| Waiting for moderation | A Harbor Sport proposal, besides the two Harbor City News ones |

| Run | Story | Where it stands |
| --- | --- | --- |
| `locked` | Old bakery becomes a community kitchen | The writer is writing and **holds the content's lock** |
| `decision` | Tram line extension gets a start date | An **open task** for the moderator: *Hand in* |
| `approve` | Clinic opens a weekend vaccination desk | **Ready to approve**: an open *Review* task for the reviewer |
| `overdue` | Swim team heads to the regional finals | Harbor Sport. Its *Hand in* task is **past due** a minute after it is asked |

## The walkthrough

Each step says who acts, what to do and what you **should see**. If you see something else, write down the step, the
role and the message.

### Step 1. Read the public site

**Signed-out reader.**

1. In `demo-links.html`, open **Harbor festival returns this weekend**.
2. Open the Arabic link of **Electric ferries join the morning route**, and narrow the window to phone width.

**You should see** each story with its picture, without signing in. The Arabic page reads right to left.

### Step 2. See the newsroom at a glance

**Moderator.** Open **NewsRoom > Project board**.

**You should see** every story in the column of its stage, including the scheduled and the published ones.

### Step 3. Approve a proposal

**Moderator.** Keep the writer's **My work** visible beside this window.

1. Open **Moderation queue > Volunteers restore the lighthouse garden**, then **Approve**.
2. Choose the post kind **Newsroom story**, the section **Local News** and the category **Local**. Only Local News has
   staff on shift.
3. Open the new project on the board, then its post.
4. Choose **New content > Text > Create and open**.

**You should see** the project on the board and in the writer's **My work** without a reload. A few seconds after you
create the text, the workflow assigns it to the writer.

### Step 4. Write the text

**Writer.**

1. In **My work**, open the text you created in step 3, or the **Notes from the traders' meeting** item of the night
   market story.
2. Choose **Start work**, then **Edit values**. Change the text and **Save**.
3. Choose **Submit**.

**You should see** the item leave the writing stage and go to review.

### Step 5. Review the text

**Desk.**

1. Open **Contents Management > Content items**.
2. Set **Show** to **All I can see**, then open the submitted item. The water works item is already waiting, if you
   skipped step 4.
3. Choose **Start review**, then **Accept**.

**You should see** the item accepted. When a post has all the text it needs, it becomes **Ready for desk**.

### Step 6. Publish

**Desk.**

1. Open **Contents Management** and set **View** to **Desk**.
2. Open **School garden feeds the lunch line**. You can **Publish now**, **Schedule** or **Return to author**.
3. Choose **Publish now**.

**You should see** the story move to **Published** on the moderator's board. Its **public page** link in
`demo-links.html` now opens without signing in.

Newsroom stories use a plain public page without pictures. The four prepared stories show the designed layout.

### Optional. The newsroom in Arabic

In one window, choose **العربية** on the sign-in page. Boards, My work and Content Designer are translated. Some history
entries are still in English.

## Workflows with decisions

This part tries the [content-type workflows](/modules/newsroom/content-type-workflows/) that ask people to decide. Run
`demo.ps1 shift` first if the data is more than a few hours old. Steps 1 to 12 can be done in any order; do step 13
last.

1. **Choose a workflow at approval.** As `moderator`, open a proposal in the **Moderation queue** (`/newsroom/queue`)
   and pick the post kind **Newsroom story**. **You should see** the workflows for that kind only: for a Local story, the
   classic flow and the Harbor City News one, which is preselected; for the Sport proposal, the classic flow and the
   Harbor Sport one.
2. **Post workflows.** As `acme-admin`, open `/newsroom/admin/workflows`. Open it again as `sportlead`. **You should
   see** that `sportlead` can change Harbor Sport's entry only.
3. **A decision.** As `moderator`, open **My work** and the *Hand in* task of the tram story. Read what the answer will
   do, then answer. **You should see** the run give the post to the reviewer. See [Decision tasks](/backend/decision-tasks/).
4. **Ready to approve.** As `reviewer`, open **My work** and the *Review* task of the clinic story. *Approve* goes on to
   a *Publish* task for `desk`: publish now, schedule or send back. *Send back* asks for the content again.
5. **Only the person asked may answer.** Copy a task's address and open it as `member`. **You should see** nothing.
6. **Overdue.** As `moderator`, **My work** shows the swim team's task past its due time. Nothing is reassigned or
   published because a task is late.
7. **Locks.** As `desk`, try to change the bakery story's content. **You should see** who holds the lock and until when.
   There is no unlock button yet, so run `demo.ps1 unlock` (the tenant admin, with a reason; a unit's manager may do it
   too, through `POST /api/content/contents/{id}/lock/force`). `demo.ps1 shift` takes the lock again.
8. **Processing times.** A project's page shows its end time: the approval time plus the section's time, else the
   press's. There is no settings page yet; the routes are `/api/content/presses/{pressId}/processing-time` and
   `.../sections/{unitId}/processing-time`.
9. **Elsa Studio.** From `demo-links.html`, open the definitions and runs as `acme-admin`, in English and in Arabic
   (right to left; some texts stay English). **You should see** the shipped workflows read-only.
10. **The press filter.** Open Studio as `sportlead`. **You should see** Harbor Sport's workflow and runs, and the
    shipped system workflows, but nothing of Harbor City News. See [The press filter](/modules/newsroom/elsa-press-filter/).
11. **Public site and classic flow.** `demo-links.html` lists the published stories in both languages, and the five
    classic projects at each stage.
12. **The Workflow panel.** Open a run's post in the Content Designer studio and its **Workflow** pane (the tram story
    is `/contentdesigner/studio/{post number from My work}`). Whoever may see the post gets the run's steps and due
    times; the project facts show only to people NewsRoom shows the project to. As `acme-admin`, **Diagram** opens
    Elsa's read-only viewer. As `sportlead`, on the swim team's post, the pane shows the steps and **Diagram** but no
    project facts, and the studio's other panes answer 403: this account has no Content Designer right.
13. **The switch.** `demo.ps1 switch-off` releases every lock and gives the runs' posts back to the manual rules; run
    workflows then wait. `demo.ps1 switch-on` turns it on again.

## Known issues to avoid

These were found while testing the demo. Avoid them when you present it, and report anything that is not in this list.

| If you | What happens |
| --- | --- |
| Click a **Ready for desk** entry in **My work** as the desk or the reviewer | A permission error. Use **Contents Management**, view **Desk**. |
| Open the site's front page, `http://acme.localhost:5080/` | "Not found": there is no home page. Use the story links. |
| Look closely at the top of a post page, or at a shift's staff list | Some people and records show as long internal IDs. |
| Use a picture from a private folder in a public story | The picture is broken on the public page, with no warning. |
| Open a page that a role has no business with | A permission error. The menus show more than each role may use. |

## What the demo works around

The scripts hide one open bug and one gap in the rights. A newsroom that you set up without these steps does **not**
work out of the box.

1. Staff need the `shifts.view` right to see **My shifts** and check in. The seed grants it to the writer, the editor and
   the desk, and checks the team in for them.
2. A unit manager cannot plan shifts with that position alone. The seed gives the manager `org.read` on the whole tenant.

When a fix lands, remove its workaround from the scripts and its line from this list.

The app host also sets `Elsa__IdentityAuthority` and `Elsa__PlatformApiBaseUrl`. That is not a workaround: the workflow
engine's addresses are [host settings](/modules/elsa/#secrets-and-settings), and your own hosts need them too.

The site address says `acme`, the platform's built-in test tenant. The newsroom itself is Harbor City News.

## Switches this demo changes

| Switch | Default | In the demo | Note |
| --- | --- | --- | --- |
| `Elsa:PerTenantDatabases` | Off | On | Each tenant's workflows are in the `elsa` schema of its own database (PostgreSQL only) |
| `Elsa:PressFilter` | Off | **On** | To show press users. **Not approved for production:** whole-tenant holders also read more of the runs, web request activities are removed, and Elsa does not check that a press user may see the post itself |
| Content's workflow switch (per tenant) | Off | **On for `acme` only** | While it is off, run workflows wait at their first step |
| `Content:Locks:Timeout` | 30 minutes | 8 hours | So that the seeded lock lasts a demo |

## If something goes wrong

| Problem | What to do |
| --- | --- |
| "Port ... is in use" | Another playground is running. Stop it, then `start` again. |
| "Not found under ..." | A repository is missing or old. Pull it, or pass `-ReposRoot`. |
| A step says you lack a right, or a button is missing | Run `demo.ps1 shift`, then reload the page. |
| "An earlier setup stopped half way" | `demo.ps1 reset -Force`, then `start`. |
| The platform does not start | Read `apphost.log` and `apphost.err.log` in `script\demo`. |

See also [Troubleshooting](/reference/troubleshooting/) and
[Roles and permissions](/reference/roles-and-permissions/).

:::note
Since Shifts refuses overlapping shifts of one unit (409), a script that plans a shift over another of the same desk stops with that error. The demo's `shift.ps1` and `shift-scenarios` were changed for it (NewsRoom PR 27, Samples PR 36); a copy of an older script still fails. See [Shifts](/modules/shifts/#overlaps-parent-units-and-templates).
:::
