---
title: Payments permissions
description: The ten Payments permissions, what each allows, who needs none (the payer) and the workflow identity's permission.
sidebar:
  label: Permissions
  order: 2
---

:::note[Source]
Read from `ModularBlazor.Module.Payments` `main`: `PaymentsPermissions.cs` and the `RequirePermission` of each endpoint.
:::

| Permission | Allows |
| --- | --- |
| `payments.read` | See payments (`GET /intents`), receipts and the audit trail |
| `payments.request` | Ask for a payment on behalf of the tenant (modules and staff) |
| `payments.refund.request` | Ask for a refund of a paid payment |
| `payments.refund.approve` | Approve (and send to the provider) or reject a refund, never your own request |
| `payments.providers.manage` | Connect providers and set their secrets (admin grade, separate from settings) |
| `payments.reconcile` | Run reconciliation and resolve differences |
| `payments.maintain` | Close expired payments now |
| `payments.pii.export` | Export the payments held for one payer reference |
| `payments.pii.erase` | Erase one payer's reference from their payments (the money records stay) |
| `payments.workflow.command` | For the payments workflow identity only: confirm refund events and send workflow commands. Blocked while acting. |

**The payer needs no permission.** Reading one payment (`GET /intents/{id}`), listing methods, starting an attempt and
confirming need only a signed-in caller who holds the payment's link (or, for confirm, the payer link).

With the workflow engine, refund approvers are people holding `payments.refund.approve` **in the payment's unit or a unit
above it, nearest first**. A grant for the whole tenant and platform roles do not count there. See
[Refunds](/modules/payments/refunds/).
