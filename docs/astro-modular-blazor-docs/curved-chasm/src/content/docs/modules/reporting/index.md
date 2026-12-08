---
title: Reporting
description: The planned Reporting runtime module. It prints invoices, plans and reports for every module as PDF, Excel, Word or HTML, in Arabic and English, with tenant branding and templates, behind one IReportRenderer port with QuestPDF and Chromium engines.
---

> **Status: planned.** Design approved on 2026-12-08. The module lives in its own repository,
> `ModularBlazor.Module.Reporting`, generated from the [Clean Architecture module template](/backend/module-template-clean-architecture/).
> The [implementation plan](/modules/reporting/implementation-plan/) lists the phases and slices. The engine spike is in
> the Platform repo under `scratchpad/reportingspike`.

**Reporting** turns data that other modules own into documents: tax invoices, receipts and statements, edition and
print-run plans, and editorial and financial reports. Modules say *what* can be printed and supply the data; Reporting
chooses the engine, applies the tenant's branding and template, stores the output and delivers it.

The module's id is `reporting`. Its planned permissions are `reporting.view` (see and download documents),
`reporting.render` (ask for a document of a source the caller may read), `reporting.templates.manage` and
`reporting.templates.publish`.

## Architecture

```mermaid
flowchart TB
    subgraph Owners["Modules that own data"]
        S["Sales / Ads booking<br/>report source: sales.invoice"]
        N["NewsRoom<br/>report source: newsroom.kpi"]
        P["Printing<br/>report source: printing.run-plan"]
    end
    subgraph R["Reporting module"]
        Reg["Sources<br/>(provider contract)"]
        T["Templates<br/>built-in or tenant override"]
        J["Jobs and archive"]
    end
    S & N & P -- "ReportSource provider" --> Reg
    R --> Q["QuestPDF<br/>in process"]
    R --> C["Chromium<br/>reporting worker pool"]
    R --> X["ClosedXML / Open XML<br/>in process"]
    Q & C & X --> St["Storage module<br/>issued files"]
    St --> D["Mail, download, print"]
```

- **Sources are provider contracts.** A module that can print something declares a `ReportSource` provider in its
  manifest, like [publish checks and keyword suggesters](/backend/provider-contracts/). The host asks it in process or
  over HTTP, as the caller, so Reporting never loads another module's assembly and stays unload-safe.
- **Two kinds of template.**
  *Code templates* (a QuestPDF `IDocument` or a Razor component) are compiled into the owning module and rendered there
  with the shared `soft.square.net.Reporting.Rendering` package; the source returns the bytes.
  *Stored templates* (HTML + CSS with Liquid placeholders, or an XLSX workbook with named ranges) are data in the
  tenant's database; the source returns a JSON model and Reporting renders it.
- **Output always goes to [Storage](/modules/storage/).** Issued invoices are stored once and never re-rendered: a
  reprint returns the same bytes, with the template version recorded.

## Engines

| Format | Engine | Where it runs | Used for |
| --- | --- | --- | --- |
| PDF | [QuestPDF](https://www.questpdf.com/) | In process, any pool | Invoices, receipts, statements, batch runs |
| PDF, HTML | Chromium through Playwright | A `reporting` worker pool only | Stored HTML templates that designers or tenants edit |
| XLSX | ClosedXML (MIT) | In process | Analytical reports, stored XLSX templates |
| DOCX | Open XML SDK (MIT) | In process | Documents a person edits afterwards in [Office editing](/modules/storage/) |

Collabora Online is **not** a reporting engine: it edits documents and converts an edited DOCX to PDF.

## Arabic and right-to-left

The spike printed the same Arabic tax invoice with QuestPDF and with Chromium:

| | QuestPDF | HTML + Chromium |
| --- | --- | --- |
| 1-page invoice | 7.5 to 10.5 ms | 157 to 168 ms |
| 90-line invoice (6 to 7 pages) | 40 to 48 ms | 248 to 274 ms |
| Throughput, 4 in parallel | about 440 a second | about 11 a second |
| Memory beyond the process | none | about 560 MB |

Shaping, right-to-left tables, repeated headers and page numbers in Arabic-Indic digits were equally correct. Three
rules came out of it, and the `Reporting.Contracts` package carries helpers for them:

- **Isolate left-to-right runs.** Phone numbers, IBANs, product codes, `.NET`, `Co.` and URLs inside Arabic text are
  reordered by the bidi algorithm in both engines. Wrap them in Unicode isolates (U+2066 … U+2069) with `Ltr()`.
- **Digits are explicit.** .NET's `ar-EG` culture prints Latin digits; the tenant chooses Arabic-Indic (٠١٢) or Latin
  digits and the formatter maps them.
- **Fonts ship with the module** (Noto Naskh Arabic, Noto Sans, Amiri, Cairo; all OFL), and every template names an
  Arabic and a Latin font. Servers and containers rarely have Arabic fonts, and fallback is silent.

## Tenant customisation

| Level | The tenant changes | Stored as |
| --- | --- | --- |
| Branding | Logo, colours, fonts, legal footer, digits, paper size | Tenant settings, passed to every template |
| Wording | Titles, notes and terms per language | Rows per template and language |
| Layout | The whole page | A versioned HTML or XLSX template, previewed before it is published |

Tenants never upload code: stored templates use a logic-less template language. Published versions are immutable.

## Licences

QuestPDF needs a paid licence in production for this product (Professional, USD 1,999 a year, one company, unlimited
developers, SaaS and on-premise redistribution included): its free Community licence excludes public-sector and
state-owned organisations and companies above USD 1M revenue. Everything else in the default setup is open source
(MIT, Apache 2.0, BSD). EPPlus is avoided (noncommercial licence). A visual designer (FastReport or Stimulsoft, licensed
per developer) is an optional later add-on, not part of the core.
