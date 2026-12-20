---
title: ERP Finance
description: A chart of accounts for each company, with starter charts, import from Excel or CSV, permissions, API and events.
sidebar:
  order: 4
  label: Finance
---

`ModularBlazor.Module.ERP.Finance` (module id and route prefix `erp-finance`, database schema `erp_finance`) holds each company's chart
of accounts. It does not post journal entries yet. It needs [MasterData](/erp/master-data/), which owns the companies.

## The chart

- Each company has its own chart.
- A **group** holds accounts and takes no entries. A **posting account** takes entries.
- The types are asset, liability, equity, revenue and expense. An account's code and type never change, and it sits under
  a group of its own type.
- A chart is at most 8 levels deep.
- An account that holds no accounts can be removed.

## The screen

The **Finance** menu entry opens `/erp-finance`. Choose a company, then browse its chart as a tree, expand or collapse it,
add, edit or remove accounts, or import a file. Add a company in MasterData first.

An empty chart can start from a **services company** or a **trading company** chart, in English and Arabic. The trading
chart adds inventory, goods received but not invoiced, sales and cost of sales. These are a starting point: have an
accountant review them.

## Import

An `.xlsx` file (first sheet) or a CSV file, up to 2 MB and 5000 rows. The first row names the columns:

```csv
Code,Name (English),Name (Arabic),Parent,Type,Group
6,Other costs,تكاليف أخرى,,Expense,yes
6101,Travel,السفر,6,,
```

- A code column and at least one name column are required. Common Arabic column names and type names work too.
- The type may be left out under a parent. An account that others name as their parent is a group.
- Accounts already in the chart are skipped.
- The screen checks the file first. A file with any problem imports nothing.

## API and permissions

All routes are under `/api/erp-finance`.

| Route | Permission |
| --- | --- |
| `GET /accounts/{company}` | `erp-finance.accounts.read` |
| `POST /accounts/{company}` | `erp-finance.accounts.write` |
| `PUT /accounts/{company}/{code}`, `DELETE /accounts/{company}/{code}?version=` | `erp-finance.accounts.write` |
| `POST /accounts/{company}/starter` with `{ "chart": "services" }` or `"trading"` | `erp-finance.accounts.write` |
| `POST /accounts/{company}/import` with `{ "content", "preview" }` | `erp-finance.accounts.write` |

The screen reads the company list from MasterData, so users also need `erp-masterdata.read`.

## Lookup and events

- The lookup `erp-finance.accounts` lists posting accounts (not groups), filtered by `CompanyCode`. It needs
  `erp-finance.accounts.read`.
- Each change publishes `erp-finance.account-changed.v1`.
- It handles `erp-masterdata.company-changed.v1` to update its copy of a company.

## Settings

Set `Finance:ApiBaseUrl` to the gateway's address. Finance asks MasterData, as the caller, about a company it has not
seen. If the setting is empty or MasterData is unreachable, creating or importing accounts for such a company fails with
"unavailable".

See [running the ERP modules](/erp/#run-them). Source:
[ModularBlazor.Module.ERP.Finance](https://github.com/soft-square-net/ModularBlazor.Module.ERP.Finance).
