---
title: Roles and permissions
description: How a person gets a right in a tenant (membership, position, standing grant, shift role), the scopes a right is checked on, the newsroom jobs with the rights each needs, and every module's permissions.
---

A **permission** is a plain name a module declares (`content.publish`). Nobody holds a permission by being called
"Desk": a right is always a permission **on a scope**, held **now**. A module checks it on every request, against the
resource it touches. This page shows where rights come from, then the newsroom jobs, then the catalog.

## Where a right comes from

```mermaid
flowchart LR
    Acc["Account<br/>(identity service)"] --> Mem["Tenant membership<br/>member or tenant-admin"]
    Mem --> Pos["Position on a unit<br/>(Organization)"]
    Mem --> Std["Standing grant<br/>(grant store)"]
    Mem --> Rota["Shift role on a rota<br/>(Shifts)"]
    Pos -->|"unit:{id}, always"| Right["Permission on a scope, now"]
    Std -->|"tenant, press:, category:, unit:<br/>optional validFrom / validTo"| Right
    Rota -->|"unit:, category:, section:<br/>from check-in to check-out"| Right
```

| Source | Who sets it | Scope | How long |
| --- | --- | --- | --- |
| **Platform role** `platform-admin` | the identity service's configuration | every tenant, and none | while the account has the role |
| **Tenant membership** (`member`, `tenant-admin`) | identity admin (`/identity`) or an invitation | one tenant | until suspended or removed; a suspension revokes that tenant's refresh tokens |
| **Position** (`unit-admin`, `manager`, your own) | Organization, through a membership with a position | `unit:{id}` of that unit and every unit below | while the membership is current; the connector rewrites the grants when memberships or positions change |
| **Standing grant** | anyone with `access.grants.manage`: `POST /api/identity/grants { userId, permission, scope, validFrom?, validTo? }` | the tenant, `press:{id}`, `category:{id}` or `unit:{id}` | until revoked or `validTo` |
| **Shift role** | Shifts, from the rota's role definition (source `shift:{id}`) | the shift unit's `unit:` scopes and its categories | from **check-in** to check-out, or to the end plus the grace (15 minutes); never before check-in |

- **Checked at request time.** Grants are read on every request, so a new grant, a check-in or a check-out takes effect
  at once, with no new token. A long-lived token does not extend a shift.
- **Unit scopes cover what is below.** A grant on `unit:{Department}` covers its Sections, in checks and in lists.
- **Platform permissions cannot be granted** (400), except `access.grants.manage`, which tenant admins need.
- **Another user's right** counts only through a grant: a reviewer must hold `content.review` on the post through a
  grant (a shift or a standing one) to be assigned. A platform role is not seen for another user.
- A **tenant membership** alone gives no module right: it lets the person sign in to the tenant. Rights come from the
  three sources below it.

## The scopes

| Scope | Covers |
| --- | --- |
| tenant | everything in the tenant |
| `press:{id}` | the posts of a press and all its categories |
| `category:{id}` | the posts in a category (a post is in every one of its categories' scopes) |
| `unit:{id}` | a unit and every unit below it; a post's unit scopes are its unit and each ancestor |
| `section:{unit id}` | a content's section (the department rota's grant) |

A post is checked on all of its scopes: `press:`, every `category:`, and the `unit:` scopes of its unit. A post with
**no unit yet** (just approved, not filed) has only its press and category scopes, so unit-based shift rights do not
reach it: that is why writers hold `content.author` on categories, not on units.

## The newsroom jobs

These are the jobs [tutorial 1](/tutorials/newsroom-setup/) sets up. "Standing" is a position or a standing grant;
"on shift" is a shift role and lasts only while checked in.

| Job | Standing | On shift | What it lets them do |
| --- | --- | --- | --- |
| **Platform admin** | `platform-admin` role | | install modules, create tenants, everything in every tenant |
| **Tenant admin** | `tenant-admin` membership; `access.grants.manage` (an org seed's admins get it) | | invite and manage members, grant standing rights |
| **Managing editor** | org admin; `editor-in-chief` position on the Department; `content.editor`, `content.manage`, `dynamicfields.manage` | | presses and categories, post kinds and fields, follow every project, arrange and publish designs |
| **Section head** | `manager` position on the Section (`shifts.manage`, `org.units.manage`) | `manager` (lead) | plan and publish the Section's shifts; on shift: accept, assign, transfer and return posts |
| **Moderator** | `planning-desk` position, or nothing | `moderator` (`newsroom.moderate`) | the moderation queue and board; approve, return, cancel proposals; fix and kill projects. Also needs `content.author` in the categories (Content makes the draft as them) |
| **Writer** | `content.author` on their categories; `newsroom.propose`, `dynamicfields.read` | `writer` (`content.author`, `contentdesigner.read`, `contentdesigner.arrange`) | propose, write posts and contents, submit; open and arrange the studio while on shift |
| **Sub-editor** | `dynamicfields.read` | `editor` (`content.review`) | approve or return the post they are assigned |
| **Desk editor** | `dynamicfields.read`; `content.editor` on the categories if they also write or review | `desk` (`content.publish`, `content.return`) | review, accept and return contents; publish, schedule, unschedule and take down posts; return a post |
| **Workflow** (`elsa-workflows`) | tenant-wide: `content.unit.assign`, `content.publish`, `shifts.view`, `newsroom.workflow`, `org.read`, `dynamicfields.read` | | file posts and contents, assign, report project states. See [Elsa](/modules/elsa/#before-deploying) |
| **ContentDesigner's service client** (`contentdesigner-service`) | tenant-wide: `newsroom.projects`, `dynamicfields.read` | | tell whether a post has a project; JSON-LD on public pages |
| **Connector clients** (`organization-connector`, `shifts-organization`) | none | | Organization's connector and Shifts' unit cache sign in as their own clients, not as `elsa-workflows`. See [Service clients](/backend/auth-implementation/#service-clients) |
| **Impersonation admin** | `impersonation.use` (and `.audit.read` or `.manage` to read the audit) | | act as a member who holds no more than they do, for at most 60 minutes. See [Impersonation](/modules/impersonation/) |

:::caution[Two rules people trip on]
- **Contents' review steps need `content.publish`.** In the default pipeline, reviewing, accepting and returning a
  *content* needs `content.publish`, so on shift it is the Desk's. `content.review` (the sub-editor) lets a person see a
  content and approve the *post* they are assigned, but takes no content step.
- **With `Content:Newsroom:WorkflowOwnsAssignment` on**, accepting, assigning and transferring a NewsRoom post (and its
  contents) is the workflow's alone: the shift manager gets 403. Returning is still open to the assigned reviewer and to
  `content.return` holders.
:::

## Which screen needs what

The side menu leaves out a module of whose permissions a user holds none (platform and tenant admins excepted). A few
entries are for everyone, and Organization answers from its own data. See
[Who sees an entry](/guides/menus/#who-sees-an-entry).

| Screen | Needs |
| --- | --- |
| **My account** (`/account`) | signed in; read only while acting as another member. See [Account and profile](/guides/account-and-profile/) |
| **Members** (`/admin/members`) | `platform-admin`, or an active `tenant-admin` membership (own tenant only) |
| **My work** (`/my-work`) | signed in to the tenant; lists items assigned to you, to a shift you hold an active grant from, or to a unit you are a current member of |
| **My proposals** (`/newsroom/proposals`) | `newsroom.propose` (the menu entry is hidden without it) |
| **Moderation queue and board** | `newsroom.moderate` on the unit |
| **Project board**, project pages | any signed-in user who may see the project: its moderators, `newsroom.projects` holders on its Section or proposal unit, the workflow, the proposal's author; others get 404 |
| **NewsRoom admin** (bindings, routing, workload) | `newsroom.manage` (tenant-wide for routing and reconcile) |
| **Contents Management**, post page | signed in; each list and button follows your scopes. The post page shows only the `actions` the server says you may take now |
| **Content item page** | whoever may see the content; editing values needs `dynamicfields.read` too |
| **Studio** (`/contentdesigner/studio/{postId}`) | `contentdesigner.read` to open; `contentdesigner.arrange` on the post's unit to change the design; `contentdesigner.publish` there to publish. A post in no unit also needs one of `newsroom.moderate`, `content.accept`, `content.publish` |
| **Shifts** pages | `shifts.view` to read; `shifts.manage` on the unit to plan; any rota member for **My shifts** |
| **Organization** pages | `org.read`; `org.units.manage`, `org.members.manage`, `org.seeds.manage`, `org.links.manage` to change |
| **Fields** (`/dynamicfields`) | `dynamicfields.read`; `dynamicfields.manage` to build and publish |
| **Readers export and settings** | `readers.read`; `readers.admin` (tenant-wide) to export again, resync and edit settings; `readers.breaking.send` (tenant-wide) to send breaking news |
| **Decision task** (from My work) | being its assignee, or holding its role on a running shift of its unit now; never `workflow.run`. See [Decision tasks](/backend/decision-tasks/) |
| **Elsa Studio** and Elsa's API | `workflow.view`, `.design` or `.run` **tenant-wide**; a grant for one press or category reaches nothing unless the [press filter](/modules/newsroom/elsa-press-filter/) is on |
| **Act as…**, **Sessions**, **Audit log**, **Settings** (`/impersonation/...`) | `impersonation.use` or `platform.impersonate`; `impersonation.audit.read` or `.manage`; `impersonation.manage` or `platform.tenants.manage`. Blocked while acting |

## The catalog

| Module | Permission | Lets you |
| --- | --- | --- |
| Platform | `platform.modules.manage` | Host and client modules: install, activate, settings |
| | `platform.tenants.manage` | Create and change tenants; identity admin in any tenant |
| | `access.grants.manage` | Grant and revoke standing permissions in the tenant |
| | `platform.impersonate` | Act as a member of any tenant (a platform admin) |
| Branding, Menus (core) | `branding.manage`, `menus.manage` | Change the tenant's brand; change the tenant's menus |
| Identity admin | `identity.members.read` | See members, their accounts, access and sessions |
| | `identity.members.manage` | Invite, edit, suspend, re-activate and remove members; end sessions |
| Organization | `org.read` | Read units, members and positions |
| | `org.units.manage` | Add, change and move units |
| | `org.members.manage` | Persons and memberships |
| | `org.seeds.manage` | Tenant seeds |
| | `org.links.manage` | Tenant links of a unit |
| Shifts | `shifts.view` | Read shifts, rotas, roles and templates |
| | `shifts.manage` | Plan, publish, check out and delete a unit's shifts; roles and templates; attendance thresholds |
| Content | `content.author` | Create posts and contents, edit and submit your own |
| | `content.editor` | Standing editor; lets someone who wrote or reviewed a post still publish it |
| | `content.accept` | Accept a submitted post into the shift's queue |
| | `content.assign` | Assign a post or a content |
| | `content.review` | Review and approve the post assigned to you |
| | `content.return` | Return a post with a reason |
| | `content.transfer` | Hand an unfinished post over by hand |
| | `content.publish` | Publish, schedule, unschedule, take down; the content pipeline's review steps |
| | `content.publish-override` | Publish or schedule although the publish checks (SEO) block it, with a reason; the default `desk` shift role carries it |
| | `content.events`, `content.pipeline` | Read the tenant's change feed; publish the content pipeline (workflow services) |
| | `content.unit.assign` | Put a post or a content in a unit; the workflow's assignment. For the workflow's service identity only |
| | `content.manage` | Presses and categories |
| NewsRoom | `newsroom.propose` | Write and submit proposals |
| | `newsroom.moderate` | Approve, return, cancel; fix and kill projects |
| | `newsroom.projects` | Follow post projects |
| | `newsroom.workflow` | The workflow service: read projects, report states, bindings, routing, workload |
| | `newsroom.manage` | Bindings on its units; tenant-wide, routing rules and workload reconcile |
| DynamicFields | `dynamicfields.read` | Read fields and versions; needed by anyone whose action Content or NewsRoom checks against DynamicFields |
| | `dynamicfields.manage` | Build, publish and delete fields; install the starter library |
| | `dynamicfields.displays` | Edit, publish and delete displays; resolve draft displays |
| ContentDesigner | `contentdesigner.read` | Open designs and the studio, run checks and previews |
| | `contentdesigner.arrange` | Change a post's design |
| | `contentdesigner.templates` | Document and block templates |
| | `contentdesigner.publish` | Publish and unpublish a design |
| Elsa | `workflow.view`, `workflow.design`, `workflow.run` | Elsa's API: read, author (and the dry run), run and resume. Tenant-wide only, unless the press filter is on |
| Impersonation | `impersonation.use` | Act as another member, within the "never higher" rule |
| | `impersonation.audit.read` | Read the sessions and the audit of writes made while acting; export it |
| | `impersonation.manage` | End any session or all of them; change the lengths. Every `impersonation.*` permission is blocked while acting, and a member who holds one cannot be acted as |
| Storage | `storage.access` | Use Storage: your home folder and what the access lists open to you |
| | `storage.admin` | Bypass the access lists, manage groups and the whole recycle bin |
| | `storage.archive-read` | Read one file by its id and get a download link or export ticket, with no access-list entry (Archiving's service client) |
| | `storage.archive-write` | The central archive's intake, inside collections only (grant in the `archive` tenant only) |
| | `storage.events` | Read Storage's event feed (workflow services) |
| | `storage.lifecycle`, `storage.legal-holds` | Place and release holds and move files between tiers (other modules' services); release a legal hold |
| Media | `media.access` | Describe and search files; each file's Storage access list decides read and change |
| Archiving | `archiving.view`, `archiving.manage` | Search the archive and read snapshots; capture a missing text (`archiving.restore`, `.purge`, `.legal-hold` declared for later) |
| Keywords | `keywords.read`, `keywords.manage` | Read and match concepts; create, edit, retire |
| Taxonomies | `taxonomies.read`, `taxonomies.manage` | Read and change taxonomy schemes and terms |
| Module.Ai | `ai.use`, `ai.configure` | Ask the assistant; configure providers, keys and budget |
| | `ai.escalate`, `ai.behavior.read` | Send to an external provider on purpose; see behaviour statistics (declared, not checked yet) |
| SEO | `seo.policy`, `seo.cornerstones`, `seo.reports` | Change the SEO policy and publication profile; mark cornerstones; read the orphan report |
| Readers | `readers.read`, `readers.admin`, `readers.breaking.send` | See the export; export again, resync, settings; send breaking news (the last two tenant-wide) |

Each module's section has a **Permissions, roles and scopes** page with who needs each permission, why, and the routes
that check it; the platform's rules, OAuth scopes and service clients are on
[Platform permissions, roles and scopes](/modules/platform/permissions/).

To check what a person holds now, open their member page in identity admin (`/identity/members/{userId}`): it lists
their standing and shift grants and the permissions they have now.
