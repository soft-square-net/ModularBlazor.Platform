---
title: Deposit rules
description: "How a publication gives files to the central archive: manual deposits, on-publish and folder rules, the send queue, and moving an existing archive."
sidebar:
  order: 50
---

A publication deposits in three ways. Every file version is one row in the **deposit queue**, with a state: `Pending` (waits, with
the reason and the number of attempts), `Sent`, `Stored` or `Refused` (the centre said no: no agreement, quota, licence).

| Rule | When it fires |
| --- | --- |
| **On publish** (default) | a post is published or updated: its pinned files, under the rule's limits |
| **Folder** | a file's first upload to the folder, or a new version of a file in it (the first upload needs a Storage that publishes `storage.file-created.v1`) |
| **Manual** | a user deposits chosen files (a folder expands to its files) |

Limits on a rule: post kinds, licences and the largest file. A deposit never fails the event that raised it.

## Sending

A deposit is sent with the caller's own sign-in (**Send now**) or, when the module's service client is accepted by the host, by the
background sweep. For the centre the service client asks the identity service for a token bound to the publication's tenant (the tenant must be in the client's
`Identity:ServiceClients:n:BoundTenants`, Platform preview.34 or newer, see [tenant-bound service tokens](../../../backend/tenancy-data/#a-background-job-as-a-tenant-tenant-bound-service-tokens)).
Without it background deposits wait for **Send now**.

A deposit may carry a licence, a credit, a visibility (`owner`, `publications` with `allowedTenants`, or `organization`) and
whether originals are open. The visibility asked is narrowed by the collection's default and the agreement, never widened.

## Moving an existing archive

**Deposits > Move the existing archive** (or `POST /api/archiving/connector/backfill`) walks the live posts in post-id order and
deposits the files each one pins, under the on-publish limits; with **Include the folder rules** it then walks the folder rules'
files. It can be paused, resumed and cancelled, survives a crash (it repeats at most one step), and sends nothing twice.
**Run** does steps with your own sign-in; with the service client configured the sweep runs steps too.

An old archive that lives outside the platform (a NAS, a DAM) can be registered by the archive staff with the **legacy manifest
import** (`POST /api/archiving/central/imports/legacy-manifest`, at most 500 items a call, `dryRun=true` to check): the bytes are
copied into the archive tenant's Storage first; the import creates one `Stored` asset for each item and is safe to repeat.
