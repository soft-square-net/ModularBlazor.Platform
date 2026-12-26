---
title: Payments reconciliation and upkeep
description: Comparing a provider's report with our payments, closing expired payments on a schedule or by hand, and exporting or erasing a payer's reference.
sidebar:
  label: Reconciliation and upkeep
  order: 5
---

:::note[Source]
Read from `ModularBlazor.Module.Payments` `main`: `ReconciliationUseCases.cs`, `HousekeepingUseCases.cs`,
`PaymentsExpirySweeper.cs` and the endpoint classes.
:::

## Reconciliation (`payments.reconcile`)

Page `/payments/reconciliation`. It records differences and **changes nothing**.

- `POST /reconciliation/runs` with `provider`, `from`, `to` (a window of at most 31 days) and optionally `lines`: an imported
  report (`providerRef`, `paid`, `amountMinor`, `currency`). Without `lines` the module asks the provider, which only an
  adapter that can list transactions supports.
- `GET /reconciliation/differences?state=` lists what runs found: paid only at the provider, paid only here, unknown at the
  provider, or a different amount.
- `POST /reconciliation/differences/{id}/resolve` with a `note` closes one (audited).

## Closing expired payments

- A background service closes expired payments for every active tenant, a minute after the module loads and then every
  `Payments:SweepIntervalMinutes` (default 5; `0` turns it off, the route still works). Up to 20 batches per tenant per
  pass. Each closed payment publishes `payments.intent-expired.v1` and is audited as "system". Safe on every replica.
- `POST /housekeeping/expire` (`payments.maintain`) does the same by hand, 100 at a time (`more` true means call again).

## Payer privacy

Page `/payments/housekeeping` ("Upkeep" in the menu).

- `GET /privacy/export?payerRef=` (`payments.pii.export`): the payments held for one payer reference, at most 500, audited
  by fingerprint.
- `POST /privacy/erase` (`payments.pii.erase`): clears that reference from their payments. Amounts, receipts, attempts and
  refunds stay. Audited by fingerprint.

Retention periods (how long payments and the audit trail are kept) are the owner's decision: nothing deletes by age.

## Rate limits

Public routes are limited per caller address and payment, in each instance's memory: webhooks 120 a minute, starting or
confirming a payment 30 a minute. Over the limit answers 429 with `Retry-After`. Behind a proxy the host must set the
forwarded address.
