---
title: SEO permissions, roles and scopes
description: The SEO module's four permissions (policy, cornerstones, reports, notify), the routes any signed-in member may use, how its publish check ties to Content's content.publish-override held by the desk, and the permissions planned for later phases.
sidebar:
  label: Permissions, roles and scopes
---

:::note[Source]
Read from `ModularBlazor.Module.Seo` `main` (`f97f28b`): `SeoPermissions.cs`, `SeoModule.cs`, `SeoRoutes.cs` and the
endpoint classes, the client `ModuleInfo.cs`; Content's `PublishGate.cs` and Shifts' `DefaultShiftRoles.cs`.
:::

## The permissions

| Permission | Allows | Who needs it, and why | Checked when |
| --- | --- | --- | --- |
| `seo.policy` | Change the SEO policy (which rules warn or block publishing, their limits) and the publication profile | **SEO lead / managing editor**, tenant-wide | `PUT /policy`; the **SEO policy** (`/seo/policy`) and **Publication profile** (`/seo/profile`) pages |
| `seo.cornerstones` | Mark and unmark cornerstone posts (the main post about its concepts) | **SEO editors** | `PUT /cornerstones/{postId}`, `DELETE /cornerstones/{postId}` |
| `seo.reports` | Read the SEO reports: posts nothing links to (orphans); later the dashboard, broken links, 404s | **SEO editors, managing editor** | `GET /reports/orphans` |
| `seo.notify` | Switch on and configure notices to search engines, read their log, send now | **SEO lead** | The **Search engines** page (`/seo/search-engines`) and its routes |

**Any signed-in member** of the tenant may read the policy and use the checks, because editors must see why a post is
held: `GET /policy`, `/policy/versions`, `/policy/versions/{v}`, `/policy/resolve`, `/policy/starter`, `GET /rules`,
`POST /check`, `GET /links/{postId}`, `/links/suggest`, `GET /cornerstones`, `GET`/`POST`/`DELETE /suggestions/{postId}...`
(including `/ai`). `GET /related` is anonymous (the public `seo.related` node).

The design also names `seo.redirects`, `seo.review` and `seo.migration`; they are **not declared yet** and come with
their phases.

## Blocking checks and who may override them

```mermaid
flowchart LR
    Desk["Desk on shift"] -->|publish| Content
    Content -->|"PublishCheck provider"| Seo["SEO publish check"]
    Seo -->|"blocks"| Content
    Content -->|"422 + findings"| Desk
    Desk -->|"publish anyway + reason<br/>needs content.publish-override"| Content
```

- Content asks every publish check before publishing or scheduling. A `blocks` finding, or a check that did not answer,
  refuses with 422.
- A holder of **`content.publish-override`** on the post may publish anyway with a reason, kept in the post's history.
  Shifts' default **`desk`** role carries it; nobody else does by default.
- With a workflow, Elsa asks a person who holds it (the decider); Content checks that person's grant.

## Roles and clients

SEO seeds no roles and has no service client. Its playground gives the dev admin `seo.policy`.
