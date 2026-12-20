---
title: The central archive
description: What the Archiving Central Department is, how a publication's files reach it, who may see them, and which settings and rights make it work.
sidebar:
  order: 10
---

A group of publications can share **one central archive**. It is a tenant of its own (the *archive tenant*), owned by a department
of the organization (for example **Central Services > Central Archive**). Each publication keeps its own archive of posts; the
central one adds shared files with provenance.

```text
publication A ──deposit──►  archive tenant  ◄──browse / request── publication B
 (connector mode)           (central mode)                         (connector mode)
        └── Organization tenant link (archive.deposit, archive.read) decides both ──┘
```

## The pieces

| Piece | Where | What it does |
| --- | --- | --- |
| Tenant link | [Organization](/modules/organization/) | the **agreement**: capabilities `archive.deposit` and `archive.read`, a default visibility, an optional quota for the publication's collection |
| Cross-tenant grants | host setting `Tenancy:CrossTenant:Grants` | the host lets one tenant call another for a capability (empty by default: nothing crosses) |
| Central routes | Archiving, archive tenant | collections, assets, agreements, curation, requests, retention |
| Connector routes | Archiving, each publication | deposit rules, the deposit queue, browse and request, copies |
| Bytes | [Storage](/modules/storage/) of the archive tenant | a bucket the archive tenant owns ([connect a bucket](/modules/archiving/connect-a-bucket/)) |

One host can run the archive tenant and the publications side by side: a tenant is the central archive when its id is the one
`Archiving:CentralTenant` names, so the same settings serve every tenant.

## What a deposit does

1. A publication's user deposits files (or a rule does). Each file version is one row in the deposit queue.
2. The archive checks the **agreement** (an active link with `archive.deposit`), the collection's **quota** and the licence.
3. Storage copies the bytes into the archive's bucket from a one-time export ticket; the asset becomes `Stored`.
4. The file's **visibility** decides who sees it: `owner`, `publications` (only the tenants the deposit names) or `organization`
   (every linked publication). It can be narrowed later, never widened.
5. Originals follow the licence: the owner's own and open ones download at once; anything else is [requested](/modules/archiving/requests/).

In Files, the **Central archive** place offers Open, Download and Use in a post for every file this publication may
download: its own deposits, files with open originals, and those it has a running grant for. Others show a lock and
**Request access…**.

## Rights

| Right | Who |
| --- | --- |
| `archiving.deposit` | a publication's users who may deposit |
| `archiving.browse`, `archiving.download` | a publication's users who may browse and download from the archive |
| `archiving.collection.manage` | a publication's managers: rules, owner decisions, takedown notices |
| `archiving.central.browse`, `.curate`, `.manage`, `.approve`, `.restore` | the archive's staff |

See [permissions](/modules/archiving/permissions/) for the full list.
