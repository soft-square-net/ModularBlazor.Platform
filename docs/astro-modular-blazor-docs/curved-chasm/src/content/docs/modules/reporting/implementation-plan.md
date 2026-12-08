---
title: Reporting implementation plan
description: Phases, slices and assumptions for building the Reporting module, from the first QuestPDF invoice to tenant HTML templates and Excel reports.
sidebar:
  label: Implementation plan
---

The [Reporting module](/modules/reporting/) is built in four phases. Each phase is usable on its own, and a phase
starts when the gate of the one before it is met. Each slice is one pull request (or one per repository when it
touches the platform).

```mermaid
flowchart TB
    P1["Phase 1<br/>Invoices with QuestPDF"] -->|"one press issues real invoices"| P2["Phase 2<br/>Batches and delivery"]
    P2 -->|"a month-end run fits its window"| P3["Phase 3<br/>Tenant HTML templates"]
    P3 -->|"a tenant changes a layout alone"| P4["Phase 4<br/>Excel and analytics"]
```

## Assumptions

The design left five questions open. The plan goes ahead with these defaults; each can change without reworking a
finished slice.

| Question | Default taken | Changes what if different |
| --- | --- | --- |
| Who buys the QuestPDF licence | The company that sells the product buys **Professional** before the first production use. Development and tests use the evaluation terms | Only the licence key in settings |
| Egyptian e-invoicing (ETA) | Reporting **prints** the ETA UUID, the signature status and the QR code that the invoicing module supplies; submission to ETA belongs to that module (or a later Finance module) | Phase 2, slice R7 |
| Digits on Arabic documents | **Arabic-Indic** (٠١٢٣) by default for Arabic documents, Latin for English; a tenant setting | Default value only |
| Visual designer in the first SaaS release | **No.** Stored HTML templates with live preview cover layouts; a designer is an optional add-on | Phase 4, slice R13 |
| First module that owns invoices | None is built yet. Reporting ships a **sample invoice source** for tests and demos; the first real source is the ads booking or subscriptions module, whichever comes first | Only which module adds the first real source |

The repository starts **private** under soft-square-net; make it public like the other modules when it is ready.

## Phase 1: invoices with QuestPDF

| Slice | Delivers | Repository |
| --- | --- | --- |
| **R1 Scaffold** | Module generated from `platform-module-ca` (Platform 1.0.0-preview.26), the Notes example replaced. Packages `Reporting.Contracts` (`ReportFormat`, `ReportRequest`, `RenderedReport`, `ReportSourceDescription`, `BidiText.Ltr`, `Digits`) and `Reporting.Rendering` (`IReportRenderer`, `QuestPdfRenderer`, shipped fonts). A built-in sample invoice. Endpoints `GET /api/reporting/sources` and `POST /api/reporting/render` returning a PDF. Permissions `reporting.view`, `reporting.render` | Module.Reporting |
| **R2 Report sources** | A `ReportSource` provider contract (`IReportSource`: describe, render or return a model) in `WebApi.Contracts`, asked through a host service like `IPublishChecks`; Reporting lists the sources of every active module and renders through them as the caller | Platform + Module.Reporting |
| **R3 Issued documents** | `IssuedDocument` aggregate (source, key, format, template version, Storage file id, hash, issued by and at), migrations for the four providers, output saved in Storage, `GET /documents`, download, reprint returns the stored bytes | Module.Reporting |
| **R4 Branding and wording** | `ReportTheme` from the tenant's branding (logo, colours, fonts, digits, paper), wording rows per template and language, the **Reports** client module (sources, preview, issued documents) in Arabic and English | Module.Reporting |

Gate: one press issues its real invoices from the platform.

## Phase 2: batches and delivery

| Slice | Delivers |
| --- | --- |
| **R5 Jobs** | `ReportJob` aggregate, `report.requested` / `report.completed` events, batch runs (one job, many keys) in a worker pool, progress in the client module, retries |
| **R6 Delivery** | Email through the Mail core module (per-tenant wording), download links with tickets, print from the browser |
| **R7 Invoice extras** | Amount in words in Arabic and English (tafqit), the ETA UUID and QR code fields on the invoice template, Hijri date option |

Gate: a full month-end invoice run completes inside its window.

## Phase 3: tenant HTML templates

| Slice | Delivers |
| --- | --- |
| **R8 Chromium renderer** | `ChromiumPdfRenderer` in `Reporting.Rendering.Chromium`, the `reporting` worker pool (image with Chromium and fonts), one browser per replica, a context per document, JavaScript and network off. Gotenberg as the on-premise alternative |
| **R9 Template store** | `ReportTemplate` aggregate with drafts and published versions, Liquid (Fluid) in safe mode, assets in Storage inlined as `data:` URIs, `reporting.templates.manage` and `.publish` |
| **R10 Template editor** | Code editor with live preview on sample data, version history, roll back, plans: edition page plan, print run and distribution sheets |

Gate: a tenant changes a document's layout without a developer.

## Phase 4: Excel and analytics

| Slice | Delivers |
| --- | --- |
| **R11 Excel** | `ClosedXmlRenderer`, XLSX templates with named ranges, DOCX output through the Open XML SDK |
| **R12 Scheduled reports** | Schedules per tenant (editor and writer KPIs from NewsRoom, ad revenue, traffic), delivered by mail or kept in Storage |
| **R13 Designer add-on** | Optional, for on-premise customers that ask for it: a FastReport or Stimulsoft renderer behind `IReportRenderer` |

## Rules for every slice

- Unload safety: no static caches of module types, `ILoggerFactory` rather than `ILogger<T>` of a module type, the
  browser and font caches owned by the module's container and disposed on deactivate.
- Every endpoint checks the source's own read permission through the source, never a Reporting-wide shortcut.
- Arabic is tested in every slice: golden PDFs (text extracted and compared) for the sample invoice in both digit
  styles.
