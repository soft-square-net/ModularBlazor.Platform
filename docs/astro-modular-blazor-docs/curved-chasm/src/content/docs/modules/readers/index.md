---
title: Readers
description: The Readers exporter module and the cloud Readers service. Published posts leave the on-prem newsroom one way, through a broker, to a public read API with its own database, cache and CDN tags; drafts and user ids never leave.
---

> **Status: phase R1 implemented** in two repositories:
> [`ModularBlazor.Module.Readers`](https://github.com/soft-square-net/ModularBlazor.Module.Readers), the on-prem
> exporter (PR #1, Platform 1.0.0-preview.9), and
> [`ModularBlazor.Readers`](https://github.com/soft-square-net/ModularBlazor.Readers), the cloud service (PR #1). They
> have **not been run together** yet: the service was tested with a sample publisher, the exporter with a queue. There
> is no CDN purger, Dockerfile or deployment manifest yet.

The newsroom stays on-premises and takes no requests from the public. Readers puts the public side in the cloud:

```mermaid
flowchart LR
    C["Content, ContentDesigner,<br/>names (on-prem)"] --> E["Module.Readers<br/>(exporter)"]
    E --> O["outbox"] --> B1["on-prem broker<br/>readers-bridge queue"]
    B1 -->|shovel| B2["cloud broker"]
    B2 --> R["Readers.Api"]
    R --> DB[("Postgres + Redis")]
    R --> CDN["CDN"] --> Site["Site / browsers"]
```

:::note[Since R1]
- **Per-view designs:** for a design with a page per view, the export asks ContentDesigner for the `mobile` view; a
  responsive design is asked once, and AMP never names a view. A `contentdesigner.design-published.v1` event queues a public
  post for export again.
- **Publishing dashboard:** `/readers/export` shows cards for public, removed, waiting and failing posts, a sent-by-day
  chart (counted from the posts listed), site settings and resync, quick links from your own menu, and the post list with its warnings folded.
- **Not public posts in other languages:** the exporter asks Content for English messages (`ui-culture=en`), so an
  unpublished post on an Arabic site is recognised as not public instead of staying queued.
- **Reader formats** (Personalized Formatter F3): the exporter's Site settings page has a **Reader formats** section
  (consent mode, exploration share, allowed formats), sent in `readers.site-settings-changed.v1` as `formats`. See
  [Page formats](/modules/content-designer/formats/#reader-formats-on-the-public-site-modulesite-and-modulereaders-f3).
- **For apps (M0):** the export carries the body as blocks, image sizes, reading time, the archive state and the
  post's concepts, for the readers' mobile app.
:::

## The exporter (`Module.Readers`)

**Only what an anonymous reader can already get from Content leaves.** An event only puts a post in the export queue.
At export time the module reads the post from Content's anonymous `GET /public/{publicId}?culture=` (if Content does
not serve it, nothing is sent, and a post sent before is removed), reads names, files and views, reads `/public` again,
and saves the messages and the export state in one transaction. So a draft cannot leave, however late an event arrives.

Also never sent: **user ids and email addresses** (authors are the names the post itself shows), **private files**
(only files Storage serves anonymously), and secrets.

| Event | When |
| --- | --- |
| `readers.document-upserted.v1` | A published post is exported: one per culture of the site that has text |
| `readers.document-removed.v1` | The post left the public side (all cultures, or one translation); a takedown says `takedown` |
| `readers.taxonomy-changed.v1` | An Organization unit that is a section was renamed |
| `readers.site-settings-changed.v1` | The site settings were saved |
| `readers.breaking.v1` | Someone chose **Send as breaking** (never automatic) |

`data.version` only grows for a post, so the receiver applies a message only when it is newer.

**Pages** (English and Arabic):

| Page | Permission | What it does |
| --- | --- | --- |
| `/readers/export` | `readers.read` | Counts of published, waiting, failed and removed posts; each post's state, last error and warnings. With `readers.admin`: **Export again** and **Resync**. With `readers.breaking.send`: **Send as breaking** |
| `/readers/settings` | `readers.admin` | The site's name per language, its hosts, languages and other public settings |

`readers.admin` and `readers.breaking.send` need a **tenant-wide** grant; a scoped grant is not enough.

Limits: a taxonomy or keyword rename sends no usable event (use **Export again** or **Resync**), and export warnings show
in English on the Arabic page.

### Author pages

On `content.author-changed.v1`, and with each resync, the exporter reads the author's public record from Content's anonymous `GET /public/authors/{language}/{slug}` (an answer that is a list of one record) and sends `readers.author-changed.v1`, or a withdrawal. If Content does not answer, the event is retried and never taken as a withdrawal; a resync goes on without the authors. Existing records reach the service with the next resync. Deploy the Readers service first.

The service keeps the records in a table `authors` (migration `AuthorProfiles`; the newest event wins and a withdrawal leaves a tombstone) and answers `GET /v1/authors/{id}`: the name, biography, photo and links, or, without a record, the name live posts show; an unknown author is 404. `GET /v1/authors/{id}/posts` lists the posts of all of a record's names (Arabic and English, for example). In the mobile app (`Readers.Mobile`) each name in a byline opens the author's screen: photo, name, biography and links, then their posts newest first, page by page. The path from Content to the service was run end to end in the Arabic demo (a biography added, withdrawn and republished showed in the Readers API within 3 seconds); the app screen was tested in Arabic and English but **not on a device**.

## The cloud service (`Readers.Api`)

- **Ingest:** a `readers.#` consumer with inbox dedupe, version checks, removal tombstones, per-post locks across
  replicas, retry and dead-letter queues. Events wait while Postgres is away.
- **Read model:** Postgres with `tenant_id` on every row. Nothing of a removed document is kept except its addresses.
- **Public API:** resolve (200, 301, 410, 404), a post as JSON, HTML or AMP, home, section, topic and author lists, the
  sitemap and the news sitemap. The tenant comes from `Host`, or `X-Tenant` with `X-Readers-Key`.
- **Caching:** ETag and 304, `Cache-Control`, `Surrogate-Key`, a Redis output cache evicted by tag, and a purge written
  in the change's transaction and retried until it works.
- **Protection:** token buckets per client address and per tenant (per replica), CORS only for the tenant's hosts,
  input checks, and no host takeover between tenants.

The shovel reads from a durable `readers-bridge` queue, not straight from the exchange, so events are kept while the
link is down.
