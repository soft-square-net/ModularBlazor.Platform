---
title: Quotas
description: How the archive limits what each publication may keep, where the quota comes from, and what a publication sees when it is used up.
sidebar:
  order: 40
---

Each depositing publication has a **collection** in the archive. Its **quota** is the `collectionQuotaBytes` of the publication's
[tenant link](/modules/archiving/setup-central-tenant/); empty means no limit.

- **What counts:** every stored version of every file in the collection, until a [purge](/modules/archiving/takedowns/) frees it.
  A withdrawn file still counts.
- **When it is checked:** at each deposit. A file that does not fit is **refused**, with the reason ("The collection's quota is used
  up: 0 bytes left, the file is 35904"), and shows as `Refused` on the publication's **Deposits** page. Nothing is half-stored.
- **When a change takes effect:** the collection's quota follows the link when the archive **syncs** (the archive staff's *Sync*
  button on **Collections**, or `POST /api/archiving/central/sync`), so a changed link applies from the next sync.
- **Where to look:** the archive staff's **Collections** page shows used and quota for each depositing tenant, with the number of
  files stored, importing and failed. A publication sees its refusals on **Deposits**.

The archive counts its quota itself; it is not yet bridged to Storage's own quota tree (Storage keeps its per-tenant and per-folder
quotas for everything else).
