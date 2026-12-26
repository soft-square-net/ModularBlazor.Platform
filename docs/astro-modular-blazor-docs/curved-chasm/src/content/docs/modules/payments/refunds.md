---
title: Payments refunds
description: How a refund is requested, approved on the page or through the Elsa workflow engine, sent to the provider, and what is not done.
sidebar:
  label: Refunds
  order: 4
---

:::note[Source]
Read from `ModularBlazor.Module.Payments` `main`: `README.md`, `PaymentsModule.cs`, `PaymentsWorkflowNames.cs`,
`WorkflowEndpoints.cs`, `refund-approval.v1.json` and the refund endpoints.
:::

## Request, approve, send

- `POST /intents/{id}/refunds` (`payments.refund.request`) with `amountMinor` and `reason`: a full or partial refund of a
  paid payment. It waits for an approver.
- `POST .../refunds/{refundId}/approve` (`payments.refund.approve`): never your own request. It sends the refund to the
  provider; approving again retries with the same key. The provider's transaction id is kept on the refund.
- `POST .../refunds/{refundId}/reject` with a reason: nothing is sent.
- A refund is `Requested`, `Completed` or `Failed`. If the provider does not answer (5xx, timeout), nothing is marked failed
  and the retry uses the same key.

## Approval through the workflow engine

A payment that carries a `UnitPath` (`/{root}/.../{unit}`, 32-digit ids; stored, shown on the payment and carried on every
`payments.*` event) has its refunds announced to the platform's workflow engine: domain `payments`, record `refund`, start
event `requested`. The engine's **Ask user** step asks whoever holds `payments.refund.approve` in the payment's unit or a
unit above it, nearest first, never the person who asked. The first valid answer wins; the module then does what the page
does (`approve` sends the refund, `reject` turns it down). A payment without a unit keeps page approval, and the page
approval stays available too. Once the engine has taken a refund up, the staff page shows "an approver is asked in My work"
in place of the Approve and Reject buttons.

- **Routes** `/api/payments/workflow/refunds/{id}/` `requested`, `approvers`, `approve`, `reject`: they need
  `payments.workflow.command`, which belongs to the domain's workflow client only. A command id is stored, so a retry gets
  the same answer.
- **Default workflow:** `Workflows/refund-approval.v1.json` (ask, then approve or reject).
- **Setting up** (as in the Leave sample): register the workflow client in the identity service, set
  `Workflows:Domains:payments:ClientId` and `:ClientSecret` on the hosts, grant the client `payments.workflow.command` in
  each tenant, have a platform operator set `Elsa:Providers:payments = payments` in the `elsa` module's settings, then
  restart the hosts that run `elsa`. Never commit a secret.

## Not done and not verified

- No withdraw signal (a refund cannot be withdrawn), no amount levels (one level; thresholds are a workflow edit).
- The contract kits ran over the real routes on a test server only. The engine has never run against this module end to end.
- Paymob refund not run against a sandbox payment (see [Providers](/modules/payments/providers/)).
