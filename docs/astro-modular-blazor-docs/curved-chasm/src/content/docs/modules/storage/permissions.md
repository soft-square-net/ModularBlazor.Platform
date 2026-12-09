---
title: Storage permissions, roles and scopes
description: Storage's three platform permissions (access, admin, events), how they open the door while each folder's and file's access list decides the rest, the anonymous routes, and who needs storage rights.
sidebar:
  label: Permissions, roles and scopes
---

:::note[Source]
Read from `ModularBlazor.Module.Storage` `main` (`88da722`): `StoragePermissions.cs`, `StorageModule.cs`,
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
