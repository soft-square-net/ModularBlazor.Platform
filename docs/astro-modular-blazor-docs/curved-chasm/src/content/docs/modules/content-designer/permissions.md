---
title: ContentDesigner permissions, roles and scopes
description: The ContentDesigner permissions, who needs them (writers on shift, desk, moderators, template designers), the scopes they are checked on, the rules for posts with no unit, and the service client ContentDesigner uses for public pages and the publish gate.
sidebar:
  label: Permissions, roles and scopes
---

:::note[Source]
Read from `ModularBlazor.Module.ContentDesigner` `main` (`364fdd5`): `ContentDesignerPermissions.cs`,
`ContentDesignerModule.cs`, `DesignRights.cs`, `ContentDesignerOptions.cs`, `Http/Gateway.cs`, `Http/NewsRoomApi.cs`,
`PublishGate.cs` and the endpoint classes.
:::

The endpoints check that the caller holds the permission somewhere. `DesignRights` then checks `arrange` and `publish`
on **this post's** scopes: its unit and every unit above it (`unit:{id}`), its press, or one of its categories. A
tenant-wide grant covers every post. Because shift grants start at check-in and end at check-out, the studio opens and
closes with the shift.

## The permissions

| Permission | Allows | Who needs it, and why | Checked when |
| --- | --- | --- | --- |
| `contentdesigner.read` | See designs and templates, run the checks, preview, open the studio; edit text and values through the studio | **Writers, sub-editors, desk, moderators**: anyone who opens a post in the studio. The `writer` shift role carries it in the newsroom setup | `GET /kinds`, `/units`, `/posts/{id}/rights`, `/designs`, `/posts/{id}/design`, `/workspace`, `/events`, `/library`, `/document-templates`, `/block-templates`; `POST /posts/{id}/design/check`, `/preview`; `PUT /posts/{id}/text`, `/contents/{cid}/values`, `POST /contents/{cid}/lock` (Content then checks its own rights) |
| `contentdesigner.arrange` | Open a post in the designer, arrange its views, apply templates, add and remove contents | **Writers on shift** (on the post's unit), desk | `POST`/`PUT`/`DELETE /posts/{id}/design`, `PUT /design/views/{view}`, `POST /design/apply-template`, `POST`/`DELETE /posts/{id}/contents...`; scope check in `DesignRights` |
| `contentdesigner.publish` | Publish and unpublish a post's design | **Desk** or managing editor on the post's unit, press or category | `POST /posts/{id}/design/publish`, `/unpublish`; scope check in `DesignRights`, then the publish gate |
| `contentdesigner.templates` | Create, change and delete document and block templates; set the default per kind; migrate block templates to displays | **Template designers / managing editor**, usually tenant-wide | `POST`/`PUT`/`DELETE /document-templates...`, `/block-templates...`, `PUT /document-templates/{id}/default`, `save-as-template`, `save-block-as-template`, `/block-templates/migrate-to-displays` (and `/revert`) |

Four permissions came with the new Studio:

| Permission | Allows | Checked when |
| --- | --- | --- |
| `contentdesigner.structure` | Add and remove regions and blocks in a post's design (the Blocks palette and the Structure pane's edits) | Every save or arrange; needs `arrange` on the post too |
| `contentdesigner.views` | Fork, link and re-sync a post's views | `POST /design/views/{view}/fork`, `/link`, `/resync`; needs `arrange` too |
| `contentdesigner.source` | See the generated output: HTML and AMP pages, JSON-LD and the formats | Preview and format routes |
| `contentdesigner.layouts.manage` | Set the tenant's default Studio layout for each role | `PUT`/`DELETE /studio-layouts/{workspace}`, `PUT /studio-settings` |

By default they are **implied**, so existing roles keep working: `arrange` gives `structure` and `views`, `read` gives
`source`, and `access.grants.manage` gives `layouts.manage`. Set `ContentDesigner:Studio:ImplyNewPermissions` to `false`
to grant them one by one. `structure` and `views` never apply to a post in no unit. A refusal is a 403 that names the
missing right.

Placing [ad slots](/modules/content-designer/ad-slots/) also needs `ads.place`, a permission of the Ads Server.

Public pages need nothing: `GET /render/{publicId}` and `/render/{publicId}/amp` are anonymous.

### Posts that are in no unit yet

A post that is not filed in a unit yet belongs to the moderator and the desk. Besides `arrange` or `publish`, the caller
needs one of `ContentDesigner:UnitlessEditorPermissions` on the post's press or categories. The default is
`newsroom.moderate,content.accept,content.publish`. Without it, the rights answer says `no-unit`.

## Roles

ContentDesigner seeds no roles. In the newsroom setup ([tutorial](/tutorials/newsroom-setup/)):

| Role | Gets |
| --- | --- |
| `writer` shift role | `contentdesigner.read`, `contentdesigner.arrange` (with `content.author`) |
| `desk` shift role or standing desk editor | `contentdesigner.read`, `contentdesigner.publish` (**to confirm**: the tutorial grants these by hand; the default Shifts roles do not include them) |
| Managing editor | `contentdesigner.templates`, standing |

## Service client

ContentDesigner's manifest declares **no** `ServiceClient`, so its client's rights are granted by hand in each tenant.

| Setting | Used for | Needs, tenant-wide in each tenant |
| --- | --- | --- |
| `ContentDesigner:ServiceClientId` (+ `ServiceAuthority`, `ServiceClientSecret`), e.g. `contentdesigner-service` | Calls made for an anonymous visitor (public renders) and the publish gate's question to NewsRoom | `dynamicfields.read`: JSON-LD and typed root values on public pages (without it, pages render silently without JSON-LD). `newsroom.projects`: whether a post has a NewsRoom project before publishing (with NewsRoom installed; the gate tells the admin to set the client and grant it) |

When the caller has their own project rights (`newsroom.moderate`, `newsroom.projects` or `newsroom.workflow`),
`NewsRoomApi` asks with the caller's token instead.

## What it needs from other modules

| Module | Permission | Who | Why |
| --- | --- | --- | --- |
| Content | the post's rights (`content.author`, `content.review`, …) | the studio user | ContentDesigner reads and edits posts and contents through Content's API with the caller's token |
| DynamicFields | `dynamicfields.read` | studio users, and the service client | field schemas, displays, validation |
| NewsRoom | `newsroom.projects` (or `.moderate`, `.workflow`) | the service client, or the caller | the publish gate and the studio's Workflow panel |
| Keywords, Taxonomies, Organization, Storage | `keywords.read`, `taxonomies.read`, `org.read`, `storage.access` | studio users | pickers in the studio (the playground grants these to its dev accounts) |
