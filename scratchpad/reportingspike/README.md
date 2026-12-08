# Reporting spike: Arabic (RTL) invoice, QuestPDF vs HTML-to-PDF

Renders the same Arabic tax invoice two ways and compares output and speed. It feeds the Reporting module design
(Claude Doc "Reporting module: design", linked from the PR). Not part of `ModularBlazor.slnx`.

| Engine | How |
| --- | --- |
| **QuestPDF** 2026.9.2 | `QuestPdf/QuestPdfInvoiceDocument.cs`: code-first layout, `page.ContentFromRightToLeft()` |
| **HTML + Chromium** | `Html/InvoiceView.razor` rendered to a string by Blazor's `HtmlRenderer` (no web server), printed by headless Chromium through Microsoft.Playwright 1.65.2 |

Both implement the `IReportRenderer` sketch in `Abstractions.cs` and print exactly the same strings (formatting lives in
`Invoice.cs`). Fonts are shipped with the app (`Fonts/`, Noto Naskh Arabic, SIL OFL 1.1): QuestPDF registers them and
turns system fonts off; the HTML inlines them as `data:` URIs, so neither depends on what the server has installed.

Two samples: `short` (6 lines, 1 page, Arabic-Indic digits ٠١٢٣) and `long` (90 lines, 6 to 7 pages, Latin digits).
They contain the hard cases for Arabic invoices: mixed Arabic/Latin text (`A4`, `PDF`, `728×90`, `.NET`, a company
name in English), a phone number, an IBAN, quotes, `٪`, `©`, Arabic thousand/decimal separators.

## Run

```bash
cd scratchpad/reportingspike/ReportingSpike
dotnet build -c Release
# Chromium: either install Playwright's (pwsh bin/Release/net10.0/playwright.ps1 install chromium)
# or point at an existing one:
SPIKE_CHROMIUM=/path/to/chrome dotnet bin/Release/net10.0/ReportingSpike.dll out 20
```

Output in `out/`: the PDFs, the generated HTML and `results.txt`. The committed `samples/` folder holds one run.

## Results (cloud container: 4 cores, Ubuntu 24.04, .NET 10.0.15, Chromium 1243)

| | QuestPDF | HTML + Chromium |
| --- | --- | --- |
| Cold start | 0.2 s (font registration + first doc) | 0.8 to 1.6 s (driver + browser launch + first doc) |
| 1-page invoice | **7.5 to 10.5 ms**, 66 KB | **157 to 168 ms** (Razor 1.3 ms + print), 79 KB |
| 90-line invoice | **40 to 48 ms**, 149 KB, 7 pages | **248 to 274 ms**, 354 KB, 6 pages |
| Throughput, 1-page, 1 thread | 153 to 166 docs/s | 6.2 to 6.4 docs/s |
| Throughput, 1-page, 4 parallel | 432 to 449 docs/s | 11.2 to 11.4 docs/s |
| Memory | in-process (≈250 MB for the whole test process with both engines) | + 555 to 576 MB of Chromium processes |

So QuestPDF is about **15 to 40 times faster** and needs no browser. The Chromium figures include parsing ~0.5 MB of
inlined fonts on every render; a warm page or a font route would shave some of that, but not the order of magnitude.

## Fidelity

See `samples/side-by-side-short.png` (QuestPDF left, Chromium right) and `samples/long-pages.png`.

- **Arabic shaping and RTL layout: both correct and almost identical.** Joining, the لا ligature, harakat-free text,
  right-aligned columns, table header repeated on every page, company header repeated on every page, totals block kept
  whole, "صفحة X من Y" footer. Both PDFs embed subset fonts with a Unicode map, so text is selectable and searchable.
- **Arabic-Indic digits:** .NET's `ar-EG` culture formats with Latin digits, so the model maps digits and separators
  itself (`Invoice.Digitize`). Page numbers: QuestPDF via `CurrentPageNumber().Format(...)`, Chromium via CSS
  `counter(page, arabic-indic)` in an `@page` margin box (works in current Chromium; Playwright's `footerTemplate`
  would not, it only gives Latin numbers and cannot use the page's web fonts).
- **Bidi is the real trap, and it is the same in both engines.** Without help, `(Example Trading Co.)` printed as
  `(Example Trading Co).`, `".NET"` as `"NET."`, and a phone number had its groups reordered. Fix: wrap left-to-right
  runs in Unicode isolates (LRI U+2066 ... PDI U+2069, `SampleInvoices.Ltr`). QuestPDF honours them; in HTML they work
  too, while `<bdi>` alone did not fix the phone number (no strong letter: it needs `dir="ltr"`). The Reporting module
  should offer this as a helper for codes, phones, IBANs, emails and URLs, and content entered by users should keep it.
- **Fallback fonts:** Noto Naskh Arabic has few Latin glyphs, so Latin text fell back to Lato (QuestPDF's bundled
  font) or Liberation Serif (the system's, in Chromium). A template must name a Latin companion font explicitly.
- **Line height:** QuestPDF's default line height is a little taller, hence 7 pages vs 6 for the long invoice. Both are
  tunable; designers should expect to tune per engine rather than port pixel-for-pixel.
- **Designer friendliness:** the HTML template is ordinary HTML/CSS that a web designer (or a tenant admin) can edit and
  preview in a browser; the QuestPDF one is C# and needs a developer and a build.

## Conclusion for the design

- Use **QuestPDF** for high-volume, developer-owned documents (invoices, receipts, statements, batch runs): fast,
  in-process, no browser to operate. Needs a paid licence for this company (see the design doc).
- Use **HTML + Chromium** for templates that tenants or designers edit, and for reports that reuse Blazor components;
  run it in a separate worker pool (or a Gotenberg sidecar), never inside every API replica.
- Both behind `IReportRenderer`, chosen per template.
