---
title: Readers permissions, roles and scopes
description: The Readers module's three permissions (read, admin, breaking.send), which must be tenant-wide, the screens and routes that check them, and the rights its background exporter client needs from Content, DynamicFields, Keywords, Taxonomies and Organization.
sidebar:
  label: Permissions, roles and scopes
---

:::note[Source]
Read from `ModularBlazor.Module.Readers` `main` (`08ba2c5`): `ReadersPermissions.cs`, `ReadersModule.cs`,
`ReadersOptions.cs`, `ExportEndpoints.cs`, `SiteEndpoints.cs`, `ExportCommands.cs`, `SendBreaking.cs`, the client
`ModuleInfo.cs`, the README and the playground. The cloud service (`Readers.Api`) is anonymous and public.
:::

## The permissions

| Permission | Allows | Who needs it, and why | Checked when |
| --- | --- | --- | --- |
| `readers.read` | See what was exported to the public side | **Editors and the desk** who check that a post reached readers | `GET /status`, `/posts`, `/posts/{id}`; the **Export** page (`/readers/export`) |
| `readers.admin` | Change the site settings, export a post again, resync the whole site | **Site admins**; must be **tenant-wide** (a scoped grant is refused) | `POST /posts/{id}/export`, `POST /resync`, `GET/PUT /settings`; the **Settings** page (`/readers/settings`) |
| `readers.breaking.send` | Send a published post to readers as breaking news | **The desk / editor-in-chief**; tenant-wide only; no other permission includes it | `POST /posts/{id}/breaking`; the **Send as breaking** button |

## The exporter's service client

The export runs in the background with no user's token. The module signs in with its own client (client credentials,
scope `api`; `Readers:ServiceClientId`, `ServiceClientSecret`, `ServiceAuthority`; the playground uses
`readers-exporter`). Its manifest declares **no** `ServiceClient`, so grant it, **in each tenant, tenant-wide**:

| Permission | Module | Used for | Without it |
| --- | --- | --- | --- |
| `content.events` | Content | Resync: Content's event feed | resync stops with "denied" |
| one Content permission that sees all posts, such as `content.editor` | Content | a post's other categories and its unit | only what the events said is used |
| `dynamicfields.read` | DynamicFields | which fields are pictures, keywords and authors | no pictures, keywords or authors |
| `keywords.read` | Keywords | keyword labels | no keywords |
| `taxonomies.read` | Taxonomies | section names from terms | no section from a term |
| `org.read` | Organization | section names from units | no section from a unit |

The README names the last one `organization.read`; Organization's permission is `org.read` (**to confirm** in a live
run, and fix the README). Content has no read-only "see every post" permission, so the one granted also allows its own
action; the exporter only sends `GET` requests. Published text, views and public files are read anonymously.

## Roles

Readers seeds no roles. The playground gives `acme-admin` `readers.*`, `content.*`, `dynamicfields.*` and
`access.grants.manage`, and `editor` `readers.read` (`Access:DevGrants`).
