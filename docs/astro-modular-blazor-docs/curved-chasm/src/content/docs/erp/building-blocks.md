---
title: ERP BuildingBlocks
description: The library every ERP module shares (money and quantities, rounding, gap-free document numbers and the posting messages to Finance).
sidebar:
  order: 2
  label: BuildingBlocks
---

`ModularBlazor.Module.ERP.BuildingBlocks` is a NuGet library with no dependencies. It is **not** a runtime module: each
ERP module ships its own copy. MasterData and Finance reference version 0.1.0.

| Type | For |
| --- | --- |
| `Money`, `Quantity` | An amount with its currency, a quantity with its unit. Different currencies or units cannot be combined |
| `Amounts` | Database precision, currency decimals, rounding |
| `DocumentNumberKey`, `DocumentNumberFormat` | Document numbers per company, document type and year |
| `PostingRequested`, `EntryPosted`, `PostingRejected`, `PostingEvents` | Asking Finance to book a document, and its answer |

## Money and rounding

```csharp
var net = new Money(100m, "EGP");
var tax = (net * 0.14m).Round();                         // 14.00 EGP
var parts = new Money(100m, "EGP").Allocate([1, 1, 1]);  // 33.34, 33.33, 33.33
```

- Nothing is rounded unless you ask (`Round`, `Convert`, `Allocate`). Rounding is half away from zero.
- Decimals follow ISO 4217: 2 by default, 0 for currencies such as `JPY`, 3 for `KWD`, `BHD`, `JOD` and others.
- Every column is `decimal(19, scale)`: money 4, quantity 6, cost 6, rate 6.
- `Allocate` splits an amount by weights so that the parts add up to it exactly.

## Document numbers

```csharp
new DocumentNumberFormat("INV-{yyyy}-{n:6}").Format(42, new DateOnly(2026, 12, 14)); // INV-2026-000042
```

A pattern has exactly one `{n}` (`{n:6}` pads to six digits) and may use `{yyyy}`, `{yy}` and `{mm}`. Digits are always
0-9. The library only formats: the counter row, and locking it so that numbers have no gaps, belong to the module's own
database.

## Posting messages

The messages are a contract between a module with something to book and Finance. A module sends facts (document type,
role and amount), never accounts or debits and credits.

| Event | Sent by |
| --- | --- |
| `erp-<module>.posting-requested.v1` | The module with the document |
| `erp-finance.entry-posted.v1` | Finance |
| `erp-finance.posting-rejected.v1` | Finance, with a stable code and a reason |

:::note
These are types only. The current [Finance module](/erp/finance/) does not handle posting requests. The messages carry a
numeric `CompanyId`, while MasterData's API and events identify a company by its code.
:::

## Use it in a module

Packages are on the soft-square-net GitHub Packages feed. Add `ModularBlazor.Module.ERP.*` to the feed's source mapping
in `NuGet.Config`:

```xml
<packageSource key="soft-square-net">
  <package pattern="soft.square.net.*" />
  <package pattern="ModularBlazor.Module.ERP.*" />
</packageSource>
```

A `v*` tag publishes that version; a manual run of the repository's Build workflow publishes a preview
(`0.1.0-ci.<run>`). `New-ErpModule.ps1` adds the reference for you.

Source: [ModularBlazor.Module.ERP.BuildingBlocks](https://github.com/soft-square-net/ModularBlazor.Module.ERP.BuildingBlocks).
