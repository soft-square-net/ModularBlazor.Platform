---
title: Setting up the central tenant
description: Create the organization units, the three tenants, the tenant links and the host settings of a central archive, step by step.
sidebar:
  order: 20
---

You need the [Organization](/modules/organization/) module (central service and connector), [Storage](/modules/storage/) and
Archiving on the host. The repository `ModularBlazor.Samples` has a playground, `samples/ArchivingCentral`, that does all of this
on fresh ports; its `setup.ps1` is the working reference.

## 1. The organization

Create an org, then:

- a sector **Central Services** with a department **Central Archive**: this unit will own the archive tenant;
- one sector for each publication (it will own the publication's tenant).

## 2. The tenants

Create a **tenant seed** for each: the archive's seed is rooted at the department, each publication's at its sector, all for the
host's deployment id (`Platform:DeploymentId`). The host creates the tenants within a reconciler cycle.

## 3. The agreements

For each publication, request a **tenant link** from the publication's unit to the Central Archive unit with the capabilities
`archive.deposit` and `archive.read`, and accept it on the archive side. Settings: `defaultVisibility` (`owner`, `publications`
or `organization`) and an optional `collectionQuotaBytes`. Revoking the link stops what it allowed at once and erases nothing.

## 4. The host settings

Put these in the host's configuration (module settings `Modules:Settings:archiving:Archiving:<Key>`); secrets belong in the
secret store, never in the module catalog.

| Setting | Value |
| --- | --- |
| `Archiving:CentralTenant` | the archive tenant's id, for example `archive` |
| `Archiving:ApiBaseUrl` | the gateway the archive calls its sibling modules through |
| `Archiving:DeploymentId` | the host's `Platform:DeploymentId`: a link names seeds, an agreement tenants, so the archive asks Organization which tenant each seed made |
| `Archiving:ServiceAuthority`, `ServiceClientId`, `ServiceClientSecret` | the module's service client (client credentials); list it in the central Organization service's `Organization:ServiceClients` |
| `Tenancy:CrossTenant:Grants` | one entry per publication and capability: `{ Caller: "daily", Server: "archive", Capability: "archive.deposit" }`, and again for `archive.read` |
| `DataProtection:KeysPath` | a persisted key ring shared by every tenant of the host: Storage keeps connection secrets with it, and export tickets must open in the archive tenant |

## 5. The archive tenant's Storage

The archive's service client makes the collection folders in the archive tenant, so it needs rights there:
`storage.lifecycle` and `storage.archive-read` (Archiving's manifest asks for them) and **`storage.archive-write`**, which
you grant **in the archive tenant only** (it is deliberately not in the manifest, whose grants go to every tenant). With it
the client makes the collections, sets their quota, imports into them, asks for restores and purges files, inside
collections only (see [Storage permissions](/modules/storage/permissions/)). Never give it `storage.admin`. The
ArchivingCentral sample's `setup.ps1` grants it. Someone must also open Files once so the tenant's shared root exists. Then
[connect a bucket](/modules/archiving/connect-a-bucket/).

## Check it

- `GET /api/archiving/central/agreements` in the archive tenant lists each link as `Active`, with `deposits` and `reads`.
- A publication's `GET /api/archiving/connector/status` says `configured` and `serviceClientConfigured`.
- A first deposit that answers "No active agreement" means the link, the cross-tenant grant or `Archiving:DeploymentId` is missing.
