---
title: Payments API
description: The Payments routes under /api/payments with the permission each one needs.
sidebar:
  label: API
  order: 7
---

:::note[Source]
Read from `ModularBlazor.Module.Payments` `main`: `PaymentsRoutes.cs` and the endpoint classes. The OpenAPI document is
`src/openapi/payments.json`. Every call needs a signed-in caller in a tenant, except the provider webhook.
:::

| Route (under `/api/payments`) | Permission | What it does |
| --- | --- | --- |
| `POST /intents` | `payments.request` | Ask for a payment |
| `GET /intents?page=&pageSize=&state=` | `payments.read` | The tenant's payments, newest first |
| `GET /intents/{id}` | signed in | One payment by its public id; an open payment past its time expires here |
| `GET /methods` | signed in | Methods the payer can choose now |
| `POST /intents/{id}/attempts` | signed in | Start paying: a redirect or a voucher reference |
| `POST /intents/{id}/confirm` | signed in or payer link | Finish or read the payment at the provider |
| `POST /intents/{id}/refunds` | `payments.refund.request` | Ask for a refund |
| `POST /intents/{id}/refunds/{refundId}/approve`, `.../reject` | `payments.refund.approve` | Decide a refund |
| `POST /intents/{id}/fake-report?succeed=` | signed in | Development only, 404 unless the fake provider is on |
| `GET /providers`, `GET /providers/available`, `PUT /providers/{provider}` | `payments.providers.manage` | Provider accounts |
| `POST /webhooks/{provider}` | anonymous | A provider's signed report |
| `POST /reconciliation/runs`, `GET /reconciliation/differences`, `POST /reconciliation/differences/{id}/resolve` | `payments.reconcile` | Reconciliation |
| `POST /housekeeping/expire` | `payments.maintain` | Close expired payments |
| `GET /privacy/export?payerRef=` | `payments.pii.export` | One payer's payments |
| `POST /privacy/erase` | `payments.pii.erase` | Clear one payer's reference |
| `POST /workflow/refunds/{id}/requested`, `approvers`, `approve`, `reject` | `payments.workflow.command` | The workflow engine's calls |

Domain rules and lost races answer as problem details (403, 404, 409). Server rule messages have Arabic texts.

Other modules ask for payments with `PaymentRequest` (in `Core/Contracts`) and listen to the `payments.*` events described
on the [overview](/modules/payments/).
