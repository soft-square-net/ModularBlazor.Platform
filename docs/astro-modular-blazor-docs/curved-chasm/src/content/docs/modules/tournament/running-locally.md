---
title: Running Tournament locally
description: "Building, testing and installing the Tournament module, and the Aspire playground with watch reload."
sidebar:
  label: Running locally
  order: 8
---

## Build and test

```bash
dotnet build
dotnet test
```

The platform packages come from the soft-square-net GitHub Packages feed, which needs a token even though the packages are public:
a personal access token (classic) with `read:packages` in the environment as `GITHUB_PACKAGES_TOKEN`. The platform version is pinned in
`global.json` (Module SDK `1.0.0-preview.26`).

| Test project | What |
| --- | --- |
| `WebApi.Modules.Tournament.UnitTests` | Core rules (fixtures, results, standings, line-ups) and use-case handlers |
| `WebApi.Modules.Tournament.IntegrationTests` | the DbContext, mappings and specifications on SQLite |
| `Module.Tournament.Tests` | the client module with bUnit, in English and Arabic, with golden HTML files |

Golden files are rewritten with `UPDATE_GOLDEN=1` and the diff reviewed. After a model change, add a migration for every database
provider (`Add-Migration.ps1` from a Platform checkout). After an endpoint change, export the OpenAPI document again
(`Export-ModuleOpenApi.ps1`); CI's `OpenAPI` drift check fails when `src/openapi/tournament.json` is stale.

## Install on a host

Zip the build output of `WebApi.Modules.Tournament.Web` and upload it on Host Modules (`/host-modules`, as a platform admin), then
activate it: tenant migrations run per tenant and the routes appear under `/api/tournament`. Upload the client parts on Client Modules
(`/client-modules`), the API client first (`soft.square.net.WebApi.Modules.Tournament.Client.dll`, then
`soft.square.net.Module.Tournament.dll`).

## Playground

`playground/` is an Aspire AppHost (PostgreSQL, identity service, one WebApi and the Blazor client) that builds the platform from a
[ModularBlazor.Platform](https://github.com/soft-square-net/ModularBlazor.Platform) checkout next to the repository, on the lab's ports
(identity 5090, API 5080, client 5070; stop the lab first).

```bash
dotnet run --project playground --launch-profile dev
```

The `dev` profile loads the module straight from its build output and reloads it when a file is saved (watch reload, Module SDK
`1.0.0-preview.26` or later; turn it off with `-- --Playground:Watch=false`). The `install` profile starts without the module so that you
can upload `playground/out/tournament.zip` and the two dlls in `playground/out/client/`. In Development the tenants `acme` and `globex`
are seeded; `acme-admin@modular.local` gets `tournament.*` and `editor@modular.local` gets `tournament.read`. Sign in on
`http://localhost:5070` and open **Tournaments**. Data stays in the Docker volume `tournament-playground-data` and in `playground/.data`.
