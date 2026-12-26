---
title: Payments providers
description: The fake, Paymob and PayPal adapters, how a tenant connects a provider account (write-only secret), webhooks, and the status of each adapter.
sidebar:
  label: Providers
  order: 3
---

:::note[Source]
Read from `ModularBlazor.Module.Payments` `main`: `IPaymentProvider.cs`, `PaymobPaymentProvider.cs`,
`PayPalPaymentProvider.cs`, `FakePaymentProvider.cs`, `ProviderAccount` and the provider endpoints.
:::

Each adapter implements `IPaymentProvider`: create an attempt, verify a webhook (a pure check, unit tested with known
signatures), optionally confirm, refund, and optionally list transactions for reconciliation. Adapters never see card data.

| Provider key | Methods | Currencies | Status |
| --- | --- | --- | --- |
| `paymob` | `card`, `meeza` | any the module supports | Payment request checked against the Paymob sandbox 2026-12-23. Webhook and refund not run against a sandbox. |
| `paypal` | `paypal` | `USD`, `EUR` only | From public docs, not run against the PayPal sandbox |
| `fake` | `card`, `meeza`, `fawry`, `paypal`, `bank` | any | In-process, for development and tests |

## The fake provider

Registered only when `Payments:FakeProviderEnabled` is `true` (default off). It pays nothing, calls no network and uses no
real key; it can never be set live. `POST /intents/{id}/fake-report?succeed=` simulates the provider's report and answers
404 unless the setting is on.

## Paymob

Cards (Visa and Mastercard), Meeza and wallets through Paymob's hosted unified checkout (Egypt). The module creates a
payment intention on the server (`v1/intention/`) and redirects the payer to Paymob's page.

- The account secret is one JSON document with the secret key, the public key, the HMAC secret, an `Integrations` map from
  method to Paymob integration id, a notification URL and an optional `BaseUrl` (default `https://accept.paymob.com`, must
  be HTTPS on a Paymob host). It is protected as one value and never returned.
- The webhook carries its signature in the query parameter `hmac`; it is checked over Paymob's 20 transaction fields in
  Paymob's order. The same transaction reporting again after a state change is a different event.
- The intention uses a valid placeholder email (Paymob refuses a non-email) because the payer's details are collected on
  Paymob's page. When Paymob refuses a request, the reason it gives is shown (cut to 300 characters).
- **Refund:** `POST api/acceptance/void_refund/refund` with the secret key, the transaction id and the amount in cents
  (full or part). A 5xx or timeout leaves the outcome unknown and never marks it failed. Not run against a sandbox payment.

## PayPal

PayPal Orders v2: the module creates an order, sends the payer to PayPal, and captures it from the server when the payer
comes back (`POST /intents/{id}/confirm`) or when PayPal's webhook says so. Webhooks are checked through PayPal's own
verify-webhook-signature API. Offers `USD` and `EUR` only, as PayPal does not take EGP.

## Connecting an account

Staff with `payments.providers.manage` use the Payments page ("add or change a provider") or the API:

- `GET /providers/available`: the adapters this deployment has.
- `GET /providers`: the tenant's accounts, without secrets (the screen shows "has a value, ends with ...").
- `PUT /providers/{provider}` with `live`, `enabled`, `methods` and `secret` (write-only).

The webhook is `POST /api/payments/webhooks/{provider}`. It is public: the signature is the credential. The raw body is
limited to 64 KB (413 above that), a wrong signature or unknown provider answers 401 with no detail, a replayed event is
harmless (unique per provider and event id), and calls are limited to 120 a minute per caller address. How a provider's
call is tied to a tenant was not checked here.

Never commit a provider secret.
