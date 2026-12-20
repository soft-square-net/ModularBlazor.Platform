---
title: Contents permissions, roles and scopes
description: Every permission the Content module declares, who holds it (writer, shift manager, desk, sub-editor, standing editor, admin, the workflow service), why, and which endpoints and jobs check it; the shift roles that carry them, its service client and what it needs from other modules.
sidebar:
  label: Permissions, roles and scopes
---

:::note[Source]
Read from `ModularBlazor.Module.Content` `main` (`3cf030b`): `ContentPermissions.cs`, `ContentModule.cs` (manifest),
`PostAccess.cs`, `PublishGate.cs`, `ContentLocks.cs`, the endpoint classes, and Shifts' `DefaultShiftRoles.cs`.
:::

Content has no "read a post" permission. Every endpoint first checks that the caller holds the permission **somewhere**;
the use case then checks it on **the post's scopes**: its `press:`, each of its `category:` scopes and the `unit:`
scopes of its unit and every unit above it. A post with no unit yet has only press and category scopes. Shift grants
count only between check-in and check-out, so access ends on the clock.

## The permissions

| Permission | Allows | Who holds it, and why | Checked when |
| --- | --- | --- | --- |
| `content.author` | Create posts and contents, edit and submit your own | **Writers / reporters**, standing on their categories (a post with no unit is reached only through press and category scopes); the shift `writer` role in the newsroom setup. Also the **moderator**, because NewsRoom makes the draft as them | `POST /posts`, `POST /contents`; editing and submitting your own post; the post page and studio live topic (`content:post`) |
| `content.editor` | Standing editor of a category: may publish a post they wrote or reviewed themselves | **Managing editors / section editors**, standing on categories: a post normally needs a second pair of eyes | Publishing (`RequirePublisherAsync`): the owner or reviewer also needs `content.editor` on a category of the post; counts as a "seeing" permission for lists |
| `content.accept` | Accept a submitted post into the shift's queue | Shift **manager** (lead) | `POST /posts/{id}/accept` |
| `content.assign` | Assign a queued post or a content to an editor on shift | Shift **manager** | `POST /posts/{id}/assign`, `POST /contents/{id}/assign` |
| `content.transfer` | Hand unfinished review work to the next shift | Shift **manager** | `POST /posts/{id}/transfer` |
| `content.return` | Send a post back to its author with a reason | Shift **manager** and **desk** | `POST /posts/{id}/return`; the default content pipeline's "return" action |
| `content.review` | Edit and approve the post assigned to you | Shift **editor** (sub-editor). The assignee must hold it on the post through a grant (another user's right counts only through grants) | `POST /posts/{id}/approve`, `POST /posts/{id}/return` by the reviewer; who may be assigned; the clock hands a review back when the reviewer loses it (`ReviewHandover`) |
| `content.publish` | Publish, schedule, unschedule and take down approved posts; the default pipeline's review steps for contents | Shift **desk**; the **workflow service** (`elsa-workflows`) tenant-wide | `POST /posts/{id}/publish`, `/schedule`, `/unschedule`, `/unpublish`, `/publish-anyway`, `/publish-due`; publishing translations; reviewing, accepting and returning a content in the default pipeline |
| `content.publish-override` | Publish or schedule although the publish checks (SEO, …) block it, with a reason kept in the post's history | The **desk** (the default `desk` shift role carries it); nobody else by default | `PublishGate` on publish, schedule and translation publish when a check blocks; with a workflow, the run's decider must hold it through a grant (Elsa asks such a person) |
| `content.manage` | Presses, categories, post-kind URL patterns, processing times, body migration | **Content admins** (managing editor), tenant-wide | `POST /presses`, `POST /categories`, `PUT /kinds/{kind}/url-pattern`, `PUT /presses/{id}/processing-time`, `/body-migration`; tenant-wide also `PUT /kinds/{kind}/settings` and the `/authors` routes |
| `content.events` | Read the whole tenant's change feed | **Workflow services** (Elsa); the **Readers exporter** for resync | `GET /events` |
| `content.pipeline` | Publish the content pipeline (stages and actions) | **Workflow services** (Elsa) or an admin, tenant-wide | `PUT /pipeline` |
| `content.unit.assign` | Put a post or a content in an Organization unit; while the workflow owns assignment, also accept, assign, transfer and return | The workflow's **service client only** (`elsa-workflows`), tenant-wide. A moderator's choice of unit reaches Content through the workflow | `PUT /posts/{id}/unit`, `PUT /contents/{id}/unit`, `POST /posts/{id}/workflow/commands`, and as an alternative on accept, assign, transfer and return |

**Seeing posts** you neither own nor review takes one of `content.accept`, `.assign`, `.return`, `.publish`,
`.editor`, `.manage` or `.unit.assign` on the post's scopes (`PostAccess.SeeingPermissions`). The live topic
`content:post:{id}` admits `content.author` plus those.

**Workflow readers.** `GET /workflow-settings`, `GET /presses/{id}/processing-times` and
`GET /processing-times/resolve` need one of the seeing permissions, `content.author` or `content.review`.

### Rights from other modules that Content checks

| Permission | Whose | Why Content checks it |
| --- | --- | --- |
| `access.grants.manage` | Platform (tenant admin) | Turning the tenant's workflow commands on or off (`PUT /workflow-settings`); forcing a content's lock when you do not manage its unit |
| `org.units.manage` | Organization (a unit's manager) | Forcing a content's lock on the unit or below it; setting a section's own processing time (`PUT /presses/{id}/sections/{unitId}/processing-time`) |

## Roles that carry these permissions

Content seeds no roles. Its rights arrive through:

| Role | Defined by | Content permissions |
| --- | --- | --- |
| `manager` (shift lead) | Shifts' default roles, seeded per tenant | `content.accept`, `content.assign`, `content.transfer`, `content.return` |
| `desk` | Shifts' default roles | `content.publish`, `content.publish-override`, `content.return` |
| `editor` | Shifts' default roles | `content.review` |
| Standing writer / editor | a standing grant or an Organization position | `content.author`, `content.editor` on categories |
| `elsa-workflows` | grants an admin writes | `content.unit.assign`, `content.publish` (see [Elsa](/modules/elsa/permissions/)) |

Shift roles are data: an admin may change them after seeding. See [Shifts](/modules/shifts/permissions/).

## Service client and settings

| Setting | Purpose | Rights |
| --- | --- | --- |
| `Content:Render:ServiceClientId` (+ `ServiceAuthority`, `ServiceClientSecret`) | Public renders for anonymous readers read DynamicFields' fields and displays | **Granted on activation:** `dynamicfields.read`, tenant-wide, in every active tenant (manifest `ServiceClient`) |
| `Content:Workflow:ServiceSubject` (default `elsa-workflows`) | The only subject whose workflow commands Content accepts | whatever the admin grants it |
| `Content:Newsroom:WorkflowOwnsAssignment` | When on, accept, assign and transfer need `content.unit.assign` | |

Anonymous routes: `GET /public`, `/public/{publicId}`, `/public/{publicId}/render`, `/public/resolve`, `/public/kinds`,
`/public/authors/{language}[/{slug}]` and `/public/lists/{language}[...]` (the tenant comes from the host or
`X-Tenant`).

## What Content needs from other modules

| Who | Needs | Why |
| --- | --- | --- |
| Any user whose post action validates content | `dynamicfields.read` | Content checks posts and contents against DynamicFields **as the caller**; without it, 503. Writers, sub-editors and desk need it |
| Content's render client | `dynamicfields.read` | granted on activation (above) |
| `elsa-workflows` | `dynamicfields.read` | the publish checks run as the caller |
| Content's service client | `storage.read` | [file rules](/modules/contents/posts/#files-alt-text-and-file-rules) when the person publishing cannot read a file, or there is no caller |
| The desk on shift | `content.publish-override` from Shifts' `desk` role | publishing when [SEO](/modules/seo/permissions/) blocks |

## To confirm

- Edit, submit, translate, contents ordering and slugs endpoints declare no endpoint permission; their use cases decide
  (owner, assignee, stage). The exact rule per stage is in the pipeline definition.
