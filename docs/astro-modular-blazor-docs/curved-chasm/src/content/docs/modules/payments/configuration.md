---
title: Payments settings
description: The three Payments settings, with defaults, and where provider secrets and workflow identity settings live instead.
sidebar:
  label: Settings
  order: 6
---

:::note[Source]
Read from `ModularBlazor.Module.Payments` `main`: `PaymentsModule.cs` (manifest defaults) and `PaymentsOptions.cs`.
:::

Changed on the Host Modules page, section `Payments`.

| Key | Default | Meaning |
| --- | --- | --- |
| `Payments:MaxPageSize` | `100` | Largest page the payment list returns |
| `Payments:FakeProviderEnabled` | `false` | Registers the in-process fake provider and its simulate route. Development and tests only. |
| `Payments:SweepIntervalMinutes` | `5` | How often expired payments are closed for every active tenant. `0` turns the schedule off. |

Provider credentials are **not** settings: they are stored per tenant as a protected, write-only secret through
`PUT /providers/{provider}` ([Providers](/modules/payments/providers/)). The workflow client settings
(`Workflows:Domains:payments:ClientId` and `:ClientSecret`, `Elsa:Providers:payments`) are described on
[Refunds](/modules/payments/refunds/).
