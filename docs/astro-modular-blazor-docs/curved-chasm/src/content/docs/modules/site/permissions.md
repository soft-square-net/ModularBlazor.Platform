---
title: Site permissions, roles and scopes
description: The Site module declares no permissions and serves anonymous readers; what it reads from Content and ContentDesigner, and the one grant its pages depend on (ContentDesigner's client and dynamicfields.read).
sidebar:
  label: Permissions, roles and scopes
---

:::note[Source]
Read from `ModularBlazor.Module.Site` `main` (`4b9833e`): `SiteModule.cs`, `PublicPage.cs`, `ModulePagePost.cs` and the README.
:::

## Permissions

**None.** Site's manifest declares no permissions and no service client. Its one route,
`GET`/`HEAD /api/site/web/{**path}`, is anonymous: readers are not signed in. The tenant comes from the host name or the
`X-Tenant` header.

## What it reads, and with what rights

Site reads only published data, through anonymous routes, sending the tenant in `X-Tenant` and no token or cookie:

| Module | Route | Rights |
| --- | --- | --- |
| Content | `/api/content/public`, `/public/{publicId}`, `/public/resolve` | anonymous |
| Content | `/api/content/public/lists/...`, `/public/kinds` | anonymous |
| ContentDesigner | `/api/contentdesigner/render/{publicId}` (and `/amp`) | anonymous; JSON-LD needs ContentDesigner's **service client** to hold `dynamicfields.read` in the tenant |
| [Widgets](/modules/widgets/) | `/api/widgets/public/page` | anonymous |
| [SiteTemplates](/modules/site-templates/) | `/api/sitetemplates/public/page` | anonymous |
| Ads Server | `/api/ads/public/page`, `ads.txt`, and the forwarded `floors`, `currency.json`, `analytics`, `house`, `house-events`, `media/{id}`, `plan`, `video-events` | anonymous |
| Tournament module | `/api/tournament/public/tournaments...` and `/reports/{id}/match`, when `Site:Tournaments:Enabled` | anonymous |
| Any module with pages | The `Api` of each `Site:ModulePages` entry (`GET`, and `POST` with `AcceptForms`) | anonymous |

## What the public site accepts

The only `POST` routes are the forwarded ones: `/_ads/analytics`, `/_ads/house`, `/_ads/house-events`, `/_ads/video-events`,
the four `/_audience/` calls, and a form posted to a module's page (`AcceptForms`). A module-page post is a plain
form from the site's own pages (a browser's `Origin` or `Sec-Fetch-Site` naming another site is refused with 403), at most
16 KB, and forwards no cookie, header or address of the reader.

## Roles

None. Readers of the public site are anonymous; nobody needs a grant to use Site. Admins configure it through module
settings (`platform.modules.manage`).
