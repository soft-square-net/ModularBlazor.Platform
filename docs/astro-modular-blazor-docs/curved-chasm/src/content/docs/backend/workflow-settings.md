---
title: How to change these choices
description: Every switch and configuration key of the content-type workflows. For each one, what to change, where, what it does and what to do when migrating. It also lists the choices that are code and not settings.
sidebar:
  order: 26
---

The reasons behind each choice are in [Workflow problems and decisions](/backend/workflow-decisions/).

## Where settings go

There are two kinds of key.

**Module settings** (`Elsa:*`, `Content:*`). A module does **not** read the host's configuration or an environment
variable such as `Elsa__PressFilter`. Set them in one of these two ways:

| Way | How | Scope |
| --- | --- | --- |
| The module's saved settings | `PUT /api/admin/modules/{id}/settings` (`id` is `elsa` or `content`), or the module admin page | Saved in the module catalog, for every replica. The request **replaces the whole set**, so send all the settings, not only the one you change |
| A host override | `Modules:Settings:{id}:{key}`, for example the environment variable `Modules__Settings__elsa__Elsa__PressFilter=true` | Only the host that sets it. It wins over the saved value and is never saved. Set it the same on every host of the pool |

- **After an upgrade**, a saved value is kept only for a key that the new version declares in its manifest.
  `Elsa:ShippedWorkflows` is not declared, so set it again, or use a host override.
- **Restart the pool that runs the module** after a change. Elsa reads its switches when the module starts, and it cannot
  be unloaded while running.
- **Set a switch the same way on every replica.**
- Elsa's database connection, its client secret and its two addresses are **host keys**. The module settings request
  refuses them. See [Secrets and settings](/modules/elsa/#secrets-and-settings).

**Platform, identity and Studio keys** (the [last tables](#platform-identity-and-studio-keys)) are ordinary host
configuration: use `__` for `:` in an environment variable.

Content's `commandsOnly` is neither: it is stored per tenant and has [its own route](#commandsonly).

## The order for switching things on

Nothing here has been run end to end. Before switching on:

1. Install step 4b (merged) in the order Content, Module.Elsa, NewsRoom, after the drain in NewsRoom's README. Check the
   converted entries before approvals resume. **Do not list a run workflow in a real tenant yet:** it waits while
   `commandsOnly` is off.
2. Check 4a in a browser in English and Arabic, against real Content, NewsRoom and Shifts.
3. Merge, release and install step 4c.
4. Give the engine its grants (the module's `src/README.md`), including `content.unit.assign` and `dynamicfields.read`.
5. Rehearse the drain if you will use per-tenant engines.
6. Turn on Content's `commandsOnly` **last**, tenant by tenant, and only when all of step 4 is installed.

## The Content switch

### `commandsOnly`

| | |
| --- | --- |
| Default | `false` |
| Where | Per tenant: `PUT /api/content/workflow-settings` with `{ "commandsOnly": true }`, by a tenant admin (`access.grants.manage`) |
| On | While a post's run is live, only the run's commands change its state, and its contents are locked while someone works on them |
| Off | Every post keeps the manual rules, run commands get 409 and there are no locks |
| Turning it off | Releases every lock and gives the posts of runs back to the manual rules |
| Migration | The step 3 migrations, `RunSchedules` among them. A schedule made by a killed run is never published on its own |

Manual take-down (`unpublish`) stays possible for those who may do it, in both positions.

## Elsa switches

All three are off by default.

### One engine per tenant

| | |
| --- | --- |
| Key | `Elsa:PerTenantDatabases` |
| On | Each tenant's workflows are in the `elsa` schema of its own database, with an engine of its own. `ConnectionStrings:elsa` is not used |
| Needs | PostgreSQL tenant databases. A tenant on another server answers 503 for every Elsa request; other tenants are not affected |
| Cost (trial) | About 4 MB private memory and 3 idle connections per tenant and replica |

**Moving to it. Nothing is moved for you.** These steps are not rehearsed.

1. Back up the central database and every tenant database.
2. Stop new work: approve no more proposals in NewsRoom until step 7.
3. Drain: in each tenant, let unfinished instances finish, or cancel them in Studio and complete their posts by hand in
   Content. Do not go on while one is left.
4. Export each tenant's own definitions. The default workflows and the ones written in code need no export.
5. Stop **all** replicas of the workflow pool. Do not roll the change out one replica at a time.
6. Set the switch on every replica and start them. Check the log for `Started the workflow engine of tenant …`.
7. Import and publish the definitions, check NewsRoom's bindings and approve again.

**Going back:** drain the same way, stop all replicas and set it to `false`. What was created after the switch stays in
the tenant databases and is not seen centrally. Keep the central database until the tenants are checked.

### The press filter

| | |
| --- | --- |
| Key | `Elsa:PressFilter` |
| Off | Elsa's API needs `workflow.view`, `design` or `run` **for the whole tenant**. A grant for one press opens nothing |
| On | Press holders get in, limited to their press, and read a [post's run](/backend/workflow-scopes/#a-press-and-a-posts-run) only if they may see the post. Unlisted routes are refused for everyone. **Web request activities are removed** |

Before switching it on:

- Find saved definitions that use web request activities. They stop running.
- List who holds a workflow grant for a single press. Those grants start working the moment the filter is on.
- Read [who gains and who loses](/backend/workflow-scopes/#who-gains-and-who-loses). Whole-tenant holders read more of
  runs, and that extra access has **no approval recorded yet**.
- Use a Module.Elsa build with #16 (merged 2026-11-29) if press users must not see the tenant's own `system` workflows.
- For the post check, use a Module.Elsa build that has it **and** a platform host that accepts the run viewer's token on
  Content's run check. Set `Runs:RecordCheckBaseUrl` on Elsa's pool to an address that reaches Content.

Switching it off again takes the press holders' access away. No data changes. Labels already stored stay.

**Allowing web requests (O2).** With the filter off, the web activities are available. With the filter on there is no
setting that brings them back: it is a code change, and it reverses a default.

### Test start

| | |
| --- | --- |
| Key | `Elsa:Newsroom:TestStart` |
| On | `POST /api/elsa/newsroom/test-start` starts a post run by hand; it needs `workflow.design` for the whole tenant |
| Off | The route answers 404 |

Do not leave it on in production. It was meant for trials before NewsRoom could start run workflows (step 4b).

## Elsa settings

| Key | Default | What it changes |
| --- | --- | --- |
| `Elsa:Schema` | `elsa` | The schema of the central Elsa database |
| `Elsa:RunMigrations` | `true` | Whether Elsa migrates its database at start |
| `Elsa:ShippedWorkflows` | empty | A folder to load the default workflow files from, instead of those built into the module |
| `Elsa:Timeline:RecordModules` | `content` | The modules asked who may see a run's record. Add a module only when it serves the `run-records` route |
| `Elsa:Decisions:SweepInterval` | `00:00:30` | How often stored answers and orphaned questions are swept |
| `Elsa:Decisions:RetryAfter` | `00:00:10` | When an answer that did not reach its run is tried again |
| `Elsa:Decisions:Grace` | `00:05:00` | How long an open question may have no run waiting for it before the sweeper treats that as final |
| `Elsa:Newsroom:ContentRole` | `writer` | The shift role that produces contents |
| `Elsa:Newsroom:ReviewerRole` | empty | The shift role that reviews. Set it **together** with Content's `WorkflowOwnsAssignment` |
| `Elsa:Newsroom:ManagerDelay`, `ReviewerDelay` | `00:05:00` | Time for a person to assign by hand first |
| `Elsa:Newsroom:RecheckInterval` | `00:05:00` | The longest a lost event delays a workflow |
| `Elsa:Newsroom:SettleDelay`, `RetryDelay` | 2 s, 30 s | The extra look after a wait begins, and the retry after a conflict or silence |
| `Elsa:Newsroom:TimerSweepInterval`, `TimerSweepGrace` | 1 min, 30 s | The sweep of overdue timers |

The `Elsa:Newsroom` role and delay settings come from the workflows written in code. A change of `Elsa:ShippedWorkflows`
must follow the rule of the files: **a released version never changes**. A changed file under an imported version is
refused; add a new version.

## Content settings

| Key | Default | What it changes |
| --- | --- | --- |
| `Content:Locks:Timeout` | 30 minutes (O3) | How long an unused lock lasts |
| `Content:Processing:Default` | 24 hours | The task time when neither the section nor the press sets one |
| `Content:OwnerEditWindow` | 24 hours | How long the owner may still edit a submitted post. While it is open, a run cannot take the post without the owner |
| `Content:Workflow:ServiceSubject` | `elsa-workflows` | The only client whose workflow commands are accepted. Change it only with the engine's client ID |
| `Content:Newsroom:WorkflowOwnsAssignment` | off | Whether the workflow, not the shift, assigns |
| `Content:Newsroom:ReviewHandoverGrace` | 10 minutes | How long before a review without a reviewer's right returns to the queue. It skips posts of live runs |

Raising a timeout makes people wait longer for a stuck lock. Shortening `OwnerEditWindow` lets a run take a submitted
post sooner, so treat it as an access change.

**Processing times** are data, not configuration: `PUT /api/content/presses/{pressId}/processing-time` (needs
`content.manage` on the press) and `PUT /api/content/presses/{pressId}/sections/{unitId}/processing-time` (the unit's
manager). The section's value wins over the press's.

## Platform, identity and Studio keys

| Key | What to set | Notes |
| --- | --- | --- |
| `Identity:ElsaStudioClient:RedirectUris` and `PostLogoutRedirectUris` | `<gateway>/studio/elsa/authentication/login-callback` and `logout-callback` | Without them the `elsa-studio` client is not registered. Removing them later does **not** delete a registered client |
| `Identity:ElsaViewerClient:*` | The same two | Registers `elsa-viewer` |
| `Studio:Elsa:Address` | Where the published Studio host is served | The app host then adds the `/studio/elsa/` route |
| `Studio:Elsa:FrameAncestor` | The one origin that may frame Studio | When publishing, unset means only the gateway's own origin |
| `Authentication:OpenIdConnect:Authority` | The identity service, in Studio's `appsettings.<Environment>.json` | |
| `Runs:RecordCheckBaseUrl` or `Lookups:RemoteBaseUrl` | An address that reaches every pool | Without it the timeline cannot ask the record's module |
| Studio's supported cultures | `en-US` and `ar` | A deployment that lists `ar-SA` in its own settings should change it to `ar` |
| Frame address | `?tenant=<tenant>&culture=ar` or `en`; add `&viewer=1` for the viewer | Whoever builds the address must add `culture`; Studio shows no language picker |

Studio is not in the solution or the module bundle. A deployment publishes it itself:

```powershell
dotnet publish studio/ElsaStudio.Host -c Release -o <folder>
```

## Which workflow a post runs

Since step 4b this is data in NewsRoom, not configuration. Open **Post workflows** (`/newsroom/admin/workflows`) or use
`/api/newsroom/post-workflows`.

| Who | May |
| --- | --- |
| `newsroom.manage` for the whole tenant | Everything, including the entries and default for every press |
| `newsroom.manage` on `press:{id}` | Add, change and remove that press's entries and default; read the system's |
| `newsroom.manage` on a unit only | Nothing here |

- Give the exact **published** version. NewsRoom does not check it: Elsa checks at the start and refuses an unpublished
  version or another press's definition, and the project stays **Approved**.
- A change to the list does not change projects already approved. To change a running project's workflow, kill it with a
  reason and propose the story again.
- After the upgrade, each converted entry is marked **Needs a check** and cannot be chosen until it is checked and saved.

## Choices you change in a workflow

The shipped defaults are read-only. **Copy one in Studio and change the copy**; running instances stay on the version they
started with.

| Choice | Where |
| --- | --- |
| When the shift lead and the manager are alerted about a late question | The question's `LeadAfter` (default 1 hour) and `ManagerAfter` (default 4 hours) |
| Order and routing of the steps | The flow |
| One task per content item, or more (O4) | The flow |

You **cannot** change a question's words, who is asked or what the answer does, and you cannot move rights: Content
checks the person who decided. With the press filter on, a press author may use only the listed activities.

## Choices that are code

These are not settings. Changing one needs a decision first, then a code change and tests. Those that widen access need
the user's explicit yes.

| Choice | Where it lives | Changing it would |
| --- | --- | --- |
| Manual rules return when a run is over ("Yes, manual again") | Content, the post's "run is over" rule | Lock finished posts to their run again |
| Replacing or removing a reviewer needs `content.assign` and `content.transfer` | Content, assigning a reviewer | Widen who can take a review away |
| No takeover of an editable draft without its owner | Content, `mark-processed` | Reopen the two-step takeover |
| The deciding person's right is checked (G2) | Content's command checks | Let workflow editors move rights |
| A run touches only its own post (G1) | Content and the engine's run record | Let the service account reach other posts |
| Ordinary viewers get the trimmed timeline | The timeline route in Module.Elsa | Show more of a run to more people |
| A press reads only shipped `system` workflows (Module.Elsa #16) | The press filter | Show the tenant's own workflows to press users |
| What a press author may use | The activity list in Module.Elsa; a new activity is refused until it is listed | Let press authors use more steps |
| Which routes the filter allows | The route table in Module.Elsa; an unlisted route is refused | Open more of Elsa's API |
| Whoever answers a task must be the assignee, or hold the role on a running shift | The platform's `DecisionAccess` | Let standing grants answer |
