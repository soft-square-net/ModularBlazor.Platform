---
title: Storage permissions, roles and scopes
description: Storage's platform permissions, including the narrow archive rights for service clients, how they open the door while each folder's and file's access list decides the rest, the anonymous routes, and who needs storage rights.
sidebar:
  label: Permissions, roles and scopes
---

:::note[Source]
Read from `ModularBlazor.Module.Storage` `main` (`32a006d`): `StoragePermissions.cs`, `StorageModule.cs`,
`StorageRoutes.cs`, `StorageCaller.cs`, `AccessUseCases.cs`, `StorageRights.cs` and the endpoint classes.
:::

The permissions only **open the door**. What someone may do with a folder or file is decided by its **access control
list** (NTFS-style rights, evaluated by `AccessEvaluator`). `storage.admin` bypasses the lists. Storage checks its
permissions tenant-wide.

## The permissions

| Permission | Allows | Who needs it, and why | Checked when |
| --- | --- | --- | --- |
| `storage.access` | Use Storage: your home folder and whatever the access lists open to you | **Every staff member who uploads or picks media**: writers (images for posts), designers in the studio | Every user route (or `storage.admin`): items, folders, uploads, versions, recycle bin, access lists and owner, sharing, images and focal points, office sessions, people search |
| `storage.admin` | Full control of every folder and file regardless of the lists; Storage groups; maintenance | **Storage administrators**, tenant admins | Everything `storage.access` opens, with `FullControl`; plus `POST/PUT/DELETE /groups`, `POST /maintenance/sweep`; also reads the event feed |
| `storage.events` | Read the event feed: what was created, changed, moved, deleted or scanned, with names but no content | **Workflow services** (Elsa) that react to files without opening them | `GET /events` (or `storage.admin`) |
| `storage.lifecycle` | Place and release holds; move files' bytes to another tier; read any file's holds | **Other modules' services** (Archiving) that keep files from going away | `POST /items/{id}/holds`, `DELETE /holds/{id}`, `POST /holds/release`, `POST /items/tier` (or `storage.admin`) |
| `storage.legal-holds` | Release a **legal** hold | **Legal** | `DELETE /holds/{id}`, `POST /holds/release` on a legal hold (or `storage.admin`) |
| `storage.archive-read` | Read one file by its id: properties and folder path, a download link, an export ticket. No access-list entry needed | **Archiving's service client** in a publication | `GET /items/{id}`, `GET /items/{id}/link`, `POST /items/{id}/export-ticket` (also open to `storage.access`) |
| `storage.archive-write` | The central archive's intake, **inside collections only** | **Archiving's service client** in the `archive` tenant; grant it there only | See below |
| `storage.withdraw` | Withdraw (take down) a file or a version, and reinstate it | **Those who handle takedowns** | the withdrawal routes |
| `storage.quota.manage` | Manage a unit's quotas; granted on a unit, covers the units below. Not while acting | **Unit quota managers** | the Storage quotas page |
| `storage.connections` | Manage the tenant's own storage connections. Not while acting | **The tenant's connection managers** | My storage connections |

### `storage.archive-read` and `storage.archive-write`

These replace `storage.admin` for Archiving's service client.

- `archive-read` does not list folders, write, delete, move, share or change access lists and settings, and works in the
  grant's tenant only. It is **not limited to the files a deposit rule names**: a stolen token can read any file whose id it
  knows, but cannot list, change or remove anything. `storage.lifecycle` alone cannot read.
- `archive-write` opens, besides `storage.access`: `POST /collections`, `GET /collections/by-name?name=`, `GET` and `PUT
  /collections/{id}/quota`, `POST /imports`, `GET /imports/{id}`, `POST /items/delete`, and `POST`, `GET`, `DELETE` on
  `/restores`. A collection is made at the top of the shared files or inside another; an import goes into a collection; only
  a **file** inside a collection can be deleted (a held file is kept) or restored. Everywhere else it is refused. A stolen
  token can still add, delete and restore files inside the archive's collections.

When Storage evaluates **another** user's access (sharing with people, effective access), it checks that user's
`storage.admin` and `storage.access` grants tenant-wide: without `storage.access` they get no rights at all.

### Access-list rights

Each entry gives a user or a Storage group NTFS rights: `ListFolder`/read, `CreateFiles`/write, `CreateFolders`,
`Traverse`, `DeleteChildren`, `Delete`, `ReadPermissions`, `ChangePermissions`, `TakeOwnership`, the attribute rights,
and Storage's own `Share` (create share links and share with people). The presets `Read`, `Write`, `ReadAndExecute`,
`Modify` and `FullControl` match the Windows Security dialog.

## Platform-admin routes

The bucket admin (`/admin/...`: connections, buckets, access, CORS, tenants' placements and **Move files**) needs the
platform permission `platform.modules.manage`, is tenant-optional, and is blocked while acting as someone else.
`GET /placement` (a tenant's own location) needs `storage.admin` or `platform.modules.manage`. See
[Storage administration](/modules/storage/#storage-administration-buckets-placement-and-moving-files).

## Anonymous routes

The signature, the link or the share is the authorization: `GET /links/{token}`, `/shares/{tenant}/{token}...`,
`/public/{tenant}/{fileId}/...` (public files and image sizes), `/images/{tenant}/{fileId}`, and the office editor's WOPI
calls (`/wopi/{tenant}/files/{id}`, with the session's access token).

## Roles and clients

Storage seeds no roles and has no service client. Its groups are Storage data, not platform roles. Playgrounds give
dev accounts `storage.access`.

## Who needs it from another module

| Who | Needs | Why |
| --- | --- | --- |
| ContentDesigner and Content users | `storage.access` | media pickers and uploads in the studio and the post page |
| A workflow that reacts to files | `storage.events` | the feed |
