---
title: Running Real Estate locally
description: "Building, testing and installing the Real Estate module, and the Aspire playground with watch reload."
sidebar:
  label: Running locally
  order: 10
---

## Build and test

```bash
dotnet build
dotnet test
```

The platform packages come from the soft-square-net GitHub Packages feed, which needs a token even though the packages are public:
create a personal access token (classic) with `read:packages` and put it in the environment as `GITHUB_PACKAGES_TOKEN`. The
platform version is pinned once, in `global.json` (Module SDK `1.0.0-preview.46`).

| Test project | What |
| --- | --- |
| `WebApi.Modules.RealEstate.UnitTests` | Core rules and use-case handlers, with NSubstitute |
| `WebApi.Modules.RealEstate.IntegrationTests` | the DbContext, mappings and specifications on SQLite |
| `Module.RealEstate.Tests` | the client module with bUnit, in English and Arabic, with golden HTML files |
| `WebApi.Modules.RealEstate.WorkflowTests` | the platform's contract kit over the real review routes on a test server |

Golden files are rewritten with `UPDATE_GOLDEN=1` and the diff reviewed. After a model change, add a migration for every
database provider (`Add-Migration.ps1` from a Platform checkout). After an endpoint change, export the OpenAPI document again
(`Export-ModuleOpenApi.ps1`); CI's `OpenAPI` drift check fails when the committed `src/openapi/realestate.json` is stale.

## Install on a host

Zip the build output of `WebApi.Modules.RealEstate.Web` (`bin/<Configuration>/net10.0`) and upload it on Host Modules
(`/host-modules`, as a platform admin), then activate it: tenant migrations run per tenant and the routes appear under
`/api/realestate`. Upload the client parts on Client Modules (`/client-modules`), the API client first
(`soft.square.net.WebApi.Modules.RealEstate.Client.dll`, then `soft.square.net.Module.RealEstate.dll`). Upgrade the host before
the module when you use review (see [Listings](/modules/real-estate/listings/)).

## Playground

`playground/` is an Aspire AppHost (PostgreSQL, identity service, one WebApi and the Blazor client) that builds the platform
from a [ModularBlazor.Platform](https://github.com/soft-square-net/ModularBlazor.Platform) checkout next to the repository.
It uses the lab's ports (identity 5090, API 5080, client 5070), so stop the lab first.

```bash
dotnet run --project playground --launch-profile dev
```

| Profile | What it does |
| --- | --- |
| `dev` (default) | loads the module straight from its build output, Development only, installed and active on start; saving a file rebuilds and reloads it (about 5 to 8 seconds) |
| `install` | starts the platform without the module as in production; upload `playground/out/realestate.zip` and the two dlls in `playground/out/client/` |

Watch reload needs Module SDK `1.0.0-preview.43` or later and a Platform checkout with the dev reload; start without it using
`-- --Playground:Watch=false`. In Development the platform seeds the tenants `acme` and `globex`; `acme-admin@modular.local` gets
`realestate.*`, `editor@modular.local` gets `realestate.read`. Sign in on `http://localhost:5070` and open **RealEstate**.
Data stays in the Docker volume `realestate-playground-data` and in `playground/.data`; delete both to start over.
