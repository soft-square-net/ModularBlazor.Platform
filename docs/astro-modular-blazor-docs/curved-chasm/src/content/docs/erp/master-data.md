---
title: ERP MasterData
description: Companies, currencies and exchange rates of a tenant, with their screens, API, permissions, lookups and events.
sidebar:
  order: 3
  label: MasterData
---

`ModularBlazor.Module.ERP.MasterData` (module id and route prefix `erp-masterdata`, database schema `erp_masterdata`) holds the ERP's
companies, currencies and exchange rates. It has tenant migrations for PostgreSQL, SQL Server, MySQL and Oracle.

## Records

| Record | Rules |
| --- | --- |
| Company | A legal entity inside the tenant: code, names in English and Arabic, base currency, two-letter country, tax registration number, commercial register, the month the fiscal year starts, and optionally an Organization unit. The code and base currency never change. The base currency must be an active currency |
| Currency | Three-letter code, names in English and Arabic, 0 to 4 decimals |
| Exchange rate | One rate per pair and day, with up to 6 decimals. Entering it again replaces it. Both currencies must be active |

Companies and currencies are made inactive, never deleted. Only a rate can be deleted. Edits send a `version`, and a
stale one gets a conflict.

## Screens

The **Master data** menu entry opens `/erp-masterdata`, with three tabs:

- **Companies**: a table and a form.
- **Currencies** (`/erp-masterdata/currencies`): **Add common currencies** adds those missing from EGP, USD, EUR, GBP,
  SAR, AED and KWD.
- **Exchange rates** (`/erp-masterdata/rates`): enter a rate, and page through the rates, newest first.

## API

All routes are under `/api/erp-masterdata`.

| Route | Permission |
| --- | --- |
| `GET /companies`, `GET /companies/{code}` | `erp-masterdata.read` |
| `POST /companies`, `PUT /companies/{code}` | `erp-masterdata.write` |
| `GET /currencies` | `erp-masterdata.read` |
| `POST /currencies`, `POST /currencies/standard`, `PUT /currencies/{code}` | `erp-masterdata.write` |
| `GET /rates?from=&to=&page=&pageSize=` | `erp-masterdata.read` |
| `GET /rates/resolve?from=&to=&on=` | `erp-masterdata.read` |
| `PUT /rates`, `DELETE /rates/{id}?version=` | `erp-masterdata.write` |

`resolve` gives the latest rate entered on or before the day, in either direction. A rate entered the other way round is
inverted, and the answer says so. It returns 404 when there is none.

## Lookups and events

- Lookups for pickers in other modules: `erp-masterdata.companies` and `erp-masterdata.currencies`, keyed by code. They
  need `erp-masterdata.read`.
- It publishes `erp-masterdata.company-changed.v1`, `erp-masterdata.currency-changed.v1` and
  `erp-masterdata.exchange-rate-changed.v1`, each with the whole record.
- It handles `org.unit-moved.v1` to keep the companies' unit paths.

## Organization units

To give a company a unit, install the [Organization module](/modules/organization/) and set `MasterData:ApiBaseUrl` to
the gateway's address. MasterData checks the unit with Organization as the caller. An unchanged unit is not checked
again, so the rest of a company can be edited while Organization is unavailable. The module's playground does not include
Organization.

See [running the ERP modules](/erp/#run-them). Source:
[ModularBlazor.Module.ERP.MasterData](https://github.com/soft-square-net/ModularBlazor.Module.ERP.MasterData).
