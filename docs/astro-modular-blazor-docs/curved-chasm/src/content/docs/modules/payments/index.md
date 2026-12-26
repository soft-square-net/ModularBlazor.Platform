---
title: Payments
description: The Payments runtime module (payment requests from other modules, hosted checkout, Paymob, PayPal and a fake provider, refunds with approval, reconciliation, upkeep and payer privacy), and what was never run against a live provider.
sidebar:
  label: Overview
  order: 1
---

:::note[Source]
Read from `ModularBlazor.Module.Payments` `main` (PRs 1 to 19): `README.md`, `PaymentsPermissions.cs`,
`PaymentsOptions.cs`, `PaymentsModule.cs`, the provider adapters and the endpoint classes. The README's status banner
still says T1; the code is ahead of it.
:::

`ModularBlazor.Module.Payments` takes online payments for a tenant. Module id, route prefix and schema are `payments`; the
API is under `/api/payments`. One merchant per tenant. The platform never holds money, and checkout is always a provider's
**hosted page**, so card number, expiry and CVV never reach the module (a test fails the build if a model gets such a
property).

## How a payment goes

1. Another module or staff asks for a payment (`POST /intents`, `payments.request`) with a `PaymentRequest`: amount,
   currency, an idempotency key (the same key and request returns the same payment, a different request is 409) and an
   optional `UnitPath`, the organization unit the asking record belongs to.
2. The payer opens the link of the payment, `/payments/pay/{id}` (an unguessable id, signed in, no permission needed),
   chooses a method (`GET /methods`) and starts an attempt, which gives a redirect to the provider or a voucher reference.
3. The provider reports back by a signed webhook, or the payer returns and the page confirms
   (`POST /intents/{id}/confirm`, safe to repeat; PayPal captures the approved order there).
4. The module publishes events: `payments.intent-paid.v1`, `intent-failed`, `intent-expired`, `refund-requested`,
   `refund-completed`. The asking module must fulfil the order from `intent-paid`, never from the browser's return.

A payment is `Created`, `AwaitingPayer`, `Succeeded`, `Failed`, `Expired` or `Cancelled`. Methods are `card`, `meeza`,
`fawry`, `paypal` and `bank`; which ones a payer sees depends on the enabled provider accounts.

## Pages in the client

| Page | Route | Menu entry |
| --- | --- | --- |
| Staff: list, detail, refund, provider accounts | `/payments` | Payments |
| Reconciliation | `/payments/reconciliation` | Reconciliation |
| Upkeep | `/payments/housekeeping` | Upkeep |
| Payer's checkout | `/payments/pay/{id}` | none |

The pages are in Arabic and English (right to left). Wide tables scroll inside their card on a phone.

## Pages in this section

- [Permissions](/modules/payments/permissions/)
- [Providers](/modules/payments/providers/)
- [Refunds](/modules/payments/refunds/)
- [Reconciliation and upkeep](/modules/payments/upkeep/)
- [Settings](/modules/payments/configuration/)
- [API](/modules/payments/api/)
- [Running it locally](/modules/payments/running-locally/)

## Not verified

- **No real provider has been fully exercised.** The Paymob payment-request step was checked against the Paymob sandbox on
  2026-12-23 (per a comment in the code). Paymob's webhook, its refund and the PayPal adapter are written from public
  documentation and were never run against a sandbox.
- The refund workflow has never been run end to end with the real identity service, broker, `elsa` pool and gateway; only
  contract tests over the routes on a test server (fake provider, SQLite, no network).
- Open by design: no retention period (nothing is deleted by age), no fraud rules, no formal security review.
