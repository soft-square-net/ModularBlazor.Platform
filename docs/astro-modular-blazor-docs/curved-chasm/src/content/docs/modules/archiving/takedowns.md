---
title: Takedowns, holds and purges
description: How a withdrawal in a publication reaches the central archive, what legal holds and retention do, and the two-step purge that is the only way bytes leave.
sidebar:
  order: 70
---

The central archive never deletes silently. A file leaves service by **withdrawal** (kept, never served again, with a reason and its
origin); its bytes leave only by a **two-step purge**.

## Withdrawal reaches the centre

When a publication withdraws a file in Storage (reason `legal`, `rights` or `editorial`), the archive's connector turns the event
into an **owner notice**. It is sent at once when the service client is accepted, otherwise kept `Pending` for the sweep or a
person's **Send now**; a takedown is never lost. The centre withdraws the matching assets: the file disappears from every
publication's catalogue, the collection counts it as withdrawn, and the copies "used in a post" are flagged for their owners.

The owner can reinstate only what the owner (or the rights) began; the central unit only its own.

## Legal holds and retention

- A **legal hold** (`archiving.legal-hold`) is placed in the archive and in Storage, so Storage also refuses to delete the bytes. A
  held file cannot be asked for a purge.
- **Retention** is per collection: keep forever (the default) or N years after the last publication. When the time is up the policy
  only raises a purge request.

## Purge, in two steps

A request (`archiving.purge`), then the **owner's** approval and the **central unit's** (another person than the requester), plus a
workflow's when `Archiving:PurgeNeedsWorkflow` is on. With every approval in, Storage deletes the bytes (refusing while a hold
keeps them), the asset becomes `Purged` (provenance and log stay) and its bytes leave the collection's quota.

The pages are **Retention** (the central unit's requests, holds and policies; a publication's own requests and notices).
