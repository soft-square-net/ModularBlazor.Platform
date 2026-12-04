---
title: Page formats (Personalized Formatter)
description: A format is another arrangement of the same post, a full-* page display of its kind. DynamicFields ships the starter formats, ContentDesigner suggests and applies them, Module.Ai creates new ones, and the public site may choose one per reader.
---

> **Status: phases F1 to F3 implemented** across five repositories (2026-12-04): DynamicFields PR #29, ContentDesigner
> PR #38, Module.Ai PR #3, Module.Site PR #4 and Module.Readers PR #4. The trained ranker that learns what readers
> prefer (F4) is not built.

A **format** is another arrangement of the same post: a page display of the post's kind in
[DynamicFields](/modules/dynamic-fields/). `full` is the **Standard** format; every display keyed `full-…` is another
one.

Formats change emphasis and where the head and media go, **never the text's order**. Every page key (`full` and
`full-…`) must show the SEO roles in every tree: title, lead image, byline and date. So every format is the same page
for search engines, and the canonical page stays the editor's choice.

```mermaid
flowchart LR
    DF["DynamicFields<br/>full-* displays<br/>starter formats"] --> CD["ContentDesigner<br/>Formats panel:<br/>suggest, preview, apply"]
    AI["Module.Ai<br/>Create a format<br/>(display draft)"] --> DF
    CD --> C["Content render<br/>?display=full-visual"]
    R["Module.Readers<br/>Reader formats settings"] -->|"site-settings-changed"| S["Module.Site<br/>reader-side chooser"]
    S --> C
```

## The starter formats (DynamicFields)

The starter library adds four formats to every starter post kind:

| Key | Title (en / ar) | Arrangement |
| --- | --- | --- |
| `full` | Standard / قياسي | The head, the lead image, the body |
| `full-visual` | Visual / مرئي | The lead image first and edge to edge; the body through `block.body`'s `visual` display (galleries, videos, images first) |
| `full-skim` | Skim / تصفّح سريع | The summary large with the keywords beside it, a smaller lead image |
| `full-long-read` | Long read / قراءة مطوّلة | One reading column, a large title, more space between parts |
| `full-listen` | Listen / استماع | The body through `block.body`'s `listen` display (audio first), the lead image after it |

Rendering a post in a format needs nothing new: Content's `GET /posts/{id}/render?display=full-visual` and
`GET /public/{publicId}/render?display=…` (see [Rendering a post's page](/modules/contents/#rendering-a-posts-page)).

## Suggest and apply (ContentDesigner, F1)

- `GET /api/contentdesigner/posts/{postId}/formats?device=mobile|tablet|desktop` (`contentdesigner.read`) ranks the
  starter formats and the tenant's own `full-…` displays for the post. Each gets a score from 0 to 1 and the reasons.
- The scores come from explainable rules over the post's **features** and the device. The features are counts only:
  kind, categories, words, images, galleries, videos, audio, sections. No text is read.
- Standard is the baseline the others must beat. A tenant's own format scores just under it.
- The studio's **Formats** panel lists them for the current view's device, with **Preview** (Content's render) and
  **Apply**. Applying sets the draft's `format`: one undo step, saved with the draft, published with Publish. **Use my
  arrangement** clears it.
- A published design with a `format` is rendered by Content on the canonical and the AMP route alike, and cached like
  any page.

## Create a format with AI (Module.Ai, F2)

| Route (under `/api/ai`) | Permission | Does |
| --- | --- | --- |
| `POST /formats/create` `{ postKind, name?, postId?, culture, device? }` | `ai.use` | 202 with a job: a new page format of a post kind |
| `POST /formats/apply` `{ patchId, trees?, title? }` | `ai.use` | Saves the format as a DynamicFields display **draft**, as the caller (who needs `dynamicfields.displays`). 400 with the issues when it does not pass, 409 when the display exists |
| `POST /formats/{patchId}/reject` | `ai.use` | The editor dismissed it |
| `GET /formats/proposals?since=&postKind=` | `ai.configure` | Created formats and what became of them, in the training shape (no text, no user) |

The job:

1. Reads, as the caller, the kind's newest published field version, the post's features (when `postId` is given), and
   the kind's page displays as examples. A tenant with none gets the kind's starter page.
2. Asks the model for JSON constrained by a schema derived from the kind and DynamicFields' display model.
3. Fixes what is safe to fix, then checks the tree with DynamicFields' dry run
   (`POST /api/dynamicfields/fields/{key}/displays/{display}/check?publishing=true`). One repair round sends the model
   the issues.
4. Returns a suggestion with a new `full-…` key, titles in English and Arabic, the trees and the reasons. **Nothing is
   saved** until the editor applies it.

The module never publishes a format. A person with `dynamicfields.displays` reviews and publishes the draft in
DynamicFields. Each created format is kept for training (`format_proposals`), with its disposition: `proposed`,
`accepted`, `edited` or `rejected`.

## Reader formats on the public site (Module.Site and Module.Readers, F3)

**Every page is served as the post's own page.** Search engines, readers without JavaScript and any cache get the same
canonical HTML: no cookie, no new `Vary`, no user-agent sniffing. A small script (`/site-formats.js`, about 2.6 KB
gzipped) may then swap in another format after the page loaded. AMP pages are never personalized.

- **A variant** is the post's own address with `?format={key}`: Content's public render with that display, answered
  `noindex`, with its canonical link on the post's address. `format=full` redirects to the post. A key the site does not
  allow, or one the kind has no display for, is 404.
- **The modes** are set per tenant in Module.Readers (Site settings, **Reader formats**) and sent in
  `readers.site-settings-changed.v1` as `formats: { consent, exploration, allowed }`:

| Mode | What the page does |
| --- | --- |
| `off` | No script. Every reader gets the post's page |
| `contextual` (default) | Chooses from the device class, the language and the post's features baked into the page. Nothing is stored, sent or asked |
| `personalized` | Asks first, in Arabic or English. "No" means contextual. "Yes" also keeps a profile in the browser (`localStorage`), and an exploration share of views shows another allowed format. "Reading preferences" at the end of the page opens the choice again, with "Clear my preferences" |
| `measure` | As personalized; a consented browser also sends one anonymous beacon per view to Readers: `{ publicId, format, device, depthBucket, completed }`. Without consent nothing is sent |

- **Exploration** is the percent of consented readers shown another allowed format (0 to 50, default 10).
- **Allowed formats** are the starters and other `full-*` keys; `full` is always allowed (at most 20).
- Until Readers sends settings, the site uses `Site:Formats:Consent`, `Exploration`, `Allowed` and `BeaconUrl`. An
  empty `BeaconUrl` means nothing is ever sent.
