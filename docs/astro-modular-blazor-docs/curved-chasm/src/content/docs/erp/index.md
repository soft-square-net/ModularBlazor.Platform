---
title: ERP modules
description: The first ModularBlazor ERP modules (shared building blocks, master data and the chart of accounts), what they cover today, and how to run them.
sidebar:
  order: 1
  label: Overview
---

The ERP is a family of runtime modules, each in its own repository and named `ModularBlazor.Module.ERP.<Name>`. It is at
an early stage: you can keep companies, currencies, exchange rates and a chart of accounts. **Nothing posts journal
entries yet.**

| Part | What it is | Module id | Page |
| --- | --- | --- | --- |
| [BuildingBlocks](/erp/building-blocks/) | A NuGet library of shared types: money, document numbers, posting messages | none (not a module) | none |
| [MasterData](/erp/master-data/) | Companies, currencies and exchange rates | `erp-masterdata` | `/erp-masterdata` |
| [Finance](/erp/finance/) | Each company's chart of accounts | `erp-finance` | `/erp-finance` |

## How they fit together

```mermaid
flowchart LR
    B["BuildingBlocks<br/>library"] -.-> M["MasterData"]
    B -.-> F["Finance"]
    O["Organization<br/>(optional)"] -->|unit of a company| M
    M -->|company-changed event<br/>and a lookup of unknown companies| F
```

- Each module ships its own copy of BuildingBlocks.
- Install **MasterData before Finance**. Finance keeps a copy of each company it uses, updates it from
  `erp-masterdata.company-changed.v1`, and asks MasterData about a company it has not seen yet. It does not reference
  MasterData's code.
- A company can point to a unit of the [Organization module](/modules/organization/). Without Organization, companies
  work but cannot be given a unit.
- The [MudTail Journal Entry Grid](/guides/mudtail-journal-grid/) is a separate UI component. The Finance module does
  not use it today: its screen uses MudTail's tree view.

## Permissions

| Permission | Allows |
| --- | --- |
| `erp-masterdata.read` | Read companies, currencies and exchange rates |
| `erp-masterdata.write` | Create and change them |
| `erp-finance.accounts.read` | View the chart of accounts |
| `erp-finance.accounts.write` | Change the chart of accounts |

The menu entries are shown to every signed-in user; the API decides what each one may do. Someone who works on the
chart also needs `erp-masterdata.read`, because the Finance page lists companies from MasterData.

## Run them

Each module repository has its own Aspire playground. It builds the platform from source, so put a
[ModularBlazor.Platform](https://github.com/soft-square-net/ModularBlazor.Platform) checkout in a folder named
`Platform` next to the modules, have Docker running, and set `GITHUB_PACKAGES_TOKEN` (a token with `read:packages`):

```text
<workspace>/Platform
<workspace>/ModularBlazor.Module.ERP.MasterData
<workspace>/ModularBlazor.Module.ERP.Finance
```

```bash
# MasterData first: the Finance playground loads it too, from its build output
cd ModularBlazor.Module.ERP.MasterData
dotnet build
cd ../ModularBlazor.Module.ERP.Finance
dotnet run --project playground --launch-profile dev
```

Open `http://localhost:5070` and sign in to the tenant `acme` as `acme-admin@modular.local` (both modules' permissions)
or `editor@modular.local` (read only). The dev passwords are in the platform's
`WebApi.Identity.Server/appsettings.Development.json`. The playgrounds use the lab's ports (5070, 5080, 5090), so stop
the lab and other playgrounds first. To run MasterData alone, run the same command in its repository.

To install on a real platform, upload each module's server zip on **Host modules** and then its two client assemblies on
**Client modules**, the `.Client` one first. Then set the module settings:

| Setting | Module | Value |
| --- | --- | --- |
| `Finance:ApiBaseUrl` | Finance | The gateway's address. Needed to find companies |
| `MasterData:ApiBaseUrl` | MasterData | The gateway's address. Needed only to link a company to an Organization unit |
| `MasterData:MaxPageSize` | MasterData | Largest page of exchange rates, default 100 |

Both screens are in English and Arabic.

These steps come from the repositories' READMEs and source; they were not run while writing this page.

## Create another ERP module

Use `New-ErpModule.ps1` from the module template: see
[ERP modules from the template](/backend/module-template-clean-architecture/#erp-modules).

## Source

[BuildingBlocks](https://github.com/soft-square-net/ModularBlazor.Module.ERP.BuildingBlocks) ·
[MasterData](https://github.com/soft-square-net/ModularBlazor.Module.ERP.MasterData) ·
[Finance](https://github.com/soft-square-net/ModularBlazor.Module.ERP.Finance)
