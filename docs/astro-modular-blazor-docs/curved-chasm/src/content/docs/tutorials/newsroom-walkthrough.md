---
title: Walkthrough Step by step a live test for Newsroom
description: Start a newsroom with ready-made data on your own machine, then follow one story from a proposal to the public page, role by role, checking each result.
sidebar:
  order: 5
---

This walkthrough gives you a working newsroom in two steps: one script starts the platform and fills it with fictional
data (**Harbor City News**), then you follow a story from a proposal to the public page. Use it to try the newsroom, to
check it after a change, or to show it to others. The walkthrough takes about 15 minutes.

For the full team test, with shift handovers and the things that must **not** be possible, see
[Test the newsroom with a team](/tutorials/testing-team/). To build a newsroom by hand, see
[Set up a newsroom](/tutorials/newsroom-setup/).

:::caution[Local development only]
The demo runs on your machine with development accounts and settings that work around open bugs. Do not expose it to a
network, and do not reuse its accounts or settings anywhere else.
:::

## The demo scripts

The scripts are in the **Module.NewsRoom** repository, in `script/demo`.

| File | What it does |
| --- | --- |
| `demo.ps1` | The only script you run: `start`, `shift`, `stop` and `reset` |
| `newsroomdemo.csproj`, `AppHost.cs` | The Aspire app host: identity, API, workflow engine, gateway and client |
| `install.ps1` | Uploads, configures and activates the modules, then installs their client parts |
| `seed.ps1` | Creates the organisation, people, categories, content types, rights, shift and stories |
| `shift.ps1` | Plans a new shift and checks the team in, when the current one is about to end |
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

The first start builds the platform and the modules, installs them and seeds the data. It takes several minutes. When
it ends, it prints the **demo accounts** and writes `demo-links.html`, a page with every address you need.

| When | Command |
| --- | --- |
| First time, and every later start | `demo.ps1 start` |
| On the day you test or present (the platform must be running) | `demo.ps1 shift` |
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

## The people

Every account belongs to the tenant `acme` and ends in `@modular.local`.

| Account | Job in the walkthrough |
| --- | --- |
| `reporter` | Proposes stories |
| `moderator` | Approves or returns proposals, follows the project board |
| `writer` | Writes the text that the workflow assigns |
| `desk` | Reviews the text and publishes |
| `editor` | Editor of the newsroom |
| `manager` | Unit manager, plans shifts |
| `acme-admin` | Tenant administrator, not needed for the walkthrough |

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
