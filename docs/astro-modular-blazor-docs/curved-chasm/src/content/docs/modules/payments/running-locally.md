---
title: Running Payments locally
description: Building the module, installing it on a host and the Aspire playground with the fake provider.
sidebar:
  label: Running it locally
  order: 8
---

:::note[Source]
Read from `ModularBlazor.Module.Payments` `main`: `README.md` and `playground/`.
:::

```bash
dotnet build
dotnet test
```

The platform packages need `GITHUB_PACKAGES_TOKEN` (a token with `read:packages`); the platform version is pinned in
`global.json`. After an endpoint change export the OpenAPI document again and commit it with the regenerated client.

**Install:** zip the build output of `WebApi.Modules.Payments.Web`, upload it on Host Modules (`/host-modules`) and activate
it. Then upload the client parts on Client Modules (`/client-modules`), the API client first:
`soft.square.net.WebApi.Modules.Payments.Client.dll`, then `soft.square.net.Module.Payments.dll`.

**Playground:** `dotnet run --project playground --launch-profile dev` starts PostgreSQL, the identity service, a WebApi and
the Blazor client from a Platform checkout next to the repo (ports 5090, 5080, 5070). Profile `install` starts the platform
without the module so you can upload `playground/out/payments.zip`. Tenants `acme` and `globex` are seeded;
`acme-admin@modular.local` has `payments.*` and `editor@modular.local` has `payments.read` in `acme`. Set
`Payments:FakeProviderEnabled` to try a payment without any real provider. The API is at `http://localhost:5080/scalar`.
Delete the Docker volume `payments-playground-data` and `playground/.data` to start over.

The README still says the playground's menu entry opens "the Notes page" (a template leftover): the entries are Payments,
Reconciliation and Upkeep.
