---
title: Archiving permissions, roles and scopes
description: The Archiving module's permissions, who needs them (archivists, the managing editor), and the routes that check them.
sidebar:
  label: Permissions, roles and scopes
---

:::note[Source]
Read from `ModularBlazor.Module.Archiving` `main` (`91c1b69`): the README's model and API.
:::

The permissions are checked at the endpoint, with no finer scope; grant them tenant-wide.

## The permissions

| Permission | Allows | Who needs it, and why | Checked when |
| --- | --- | --- | --- |
| `archiving.view` | Search the archive, read records, snapshots and their kept texts | **Archivists, editors and legal** who look up what was published and when | `GET /records`, `/records/{id}`, `/records/{id}/snapshots/{number}` |
| `archiving.manage` | Capture a missing text (later: policies) | **The archivist** in charge | `POST /records/{id}/snapshots/{number}/capture` |
| `archiving.restore`, `archiving.purge`, `archiving.legal-hold` | Declared for the next phases | Not checked yet | — |

## The service client's Storage rights

Archiving's service client (`Archiving:ServiceClientId`) holds `storage.lifecycle`, `storage.legal-holds` and
`storage.archive-read` in each tenant (the manifest asks for them). `storage.archive-read` lets a deposit rule read one
file by id and make its export ticket. In the archive tenant only, grant it `storage.archive-write` as well
([setting up the archive tenant](/modules/archiving/setup-central-tenant/#5-the-archive-tenants-storage)). It never needs
`storage.admin`.

## Roles and clients

Archiving seeds no roles. It reads Content's public API at `Archiving:ApiBaseUrl` with the tenant. The public version
needs no permission.
